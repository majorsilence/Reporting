// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlViewer.Resources;
using Majorsilence.WinformUtils;

namespace Majorsilence.Reporting.RdlViewer
{
    // Loading and running the report: off the UI thread, with progress shown in the control and a Cancel
    // button.
    //
    // What Cancel does. The engine has no way to stop a parse, a query or a layout once it has begun, so
    // Cancel gives the run up rather than stopping it: the viewer is usable again at once, whatever the
    // run still produces is thrown away, and no further step of it is started. The step it was in (a slow
    // query, say) goes on in the background until it ends by itself. A report object has room for one run
    // at a time, so running the same one again waits for that; another report does not.
    public partial class RdlViewer
    {
        // How long a run may take before the viewer says it is running: most are over sooner, and a
        // message that flashes past is worse than none.
        private const int ProgressDelay = 150;

        // One go at loading or running the report, given up when it is cancelled or its source replaced.
        private sealed class Attempt
        {
            private readonly TaskCompletionSource<bool> _abandoned = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task Abandoned => _abandoned.Task;

            public bool IsAbandoned => _abandoned.Task.IsCompleted;

            public void Abandon() => _abandoned.TrySetResult(true);
        }

        // The work last started on a report object. A run that was given up is still using it.
        private static readonly ConditionalWeakTable<Report, Task> s_work = new ConditionalWeakTable<Report, Task>();

        private Attempt _attempt;               // the one in flight; null when nothing runs
        private bool _running;
        private bool _cancelRequested;
        private volatile string _phase = "";    // what the run is doing, for the progress line
        private DateTime _runStarted;
        private Timer _progressTimer;
        private bool _progressShown;            // the control shows that it is running
        private bool _waitShown;                // the wait dialog is up, and is ours to take down
        private bool _ShowProgress = true;
        // Nothing more to load until something changes: painting does not start the load again. Without
        // it a report that fails, or that waits for its parameters, would be run again by every paint.
        private bool _settled;
        private ViewerState _state = ViewerState.Empty;
        private IList _parseMsgs;               // what the parse had to say, kept from one run to the next

        /// <summary>What the viewer shows where the pages go.</summary>
        internal ViewerState State => _progressShown ? ViewerState.Running : _state;

        /// <summary>
        /// The page, the zoom, the pages, the panels shown or the <see cref="State"/> changed: what a
        /// toolbar shows of the viewer is to be read again.
        /// </summary>
        internal event EventHandler ViewStateChanged;

        private void OnViewStateChanged() => ViewStateChanged?.Invoke(this, EventArgs.Empty);

        /// <summary>The warnings (or, for a report that failed, the errors) of the report; empty for none.</summary>
        internal IReadOnlyList<string> Messages
        {
            get
            {
                var messages = new List<string>();
                if (_errorMsgs != null)
                {
                    foreach (object message in _errorMsgs)
                    {
                        if (message != null)
                            messages.Add(message.ToString());
                    }
                }
                return messages;
            }
        }

        /// <summary>
        /// True to show, in the control itself, that a report is being run, with a button to cancel it.
        /// It appears when a run takes longer than a moment, and not while <see cref="ShowWaitDialog"/>
        /// shows a dialog instead. Default true.
        /// </summary>
        /// <remarks>
        /// Cancel gives the run up; it cannot interrupt a query or a layout already begun, which ends by
        /// itself in the background and is then discarded.
        /// </remarks>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ShowProgress
        {
            get { return _ShowProgress; }
            set { _ShowProgress = value; }
        }

        private bool HasSource => _externalReport != null || _SourceRdl != null || _SourceFileName != null;

        // The report to show has changed (or gone): what is shown is of another one.
        private void SourceChanged()
        {
            _sourceVersion++;
            _pgs = null;
            SetViewedPages(null);
            _loadFailed = false;            // attempt to load the report
            _errorMsgs = null;
            _settled = false;
            _cancelRequested = false;
            _vScroll.Value = _hScroll.Value = 0;
            _attempt?.Abandon();            // the load in flight, if any, goes on with the new source
            if (!_running)
                SetState(HasSource ? ViewerState.Report : ViewerState.Empty);
        }

        private void SetState(ViewerState state)
        {
            _state = state;
            ShowState();
        }

        /// <summary>
        /// Loads the report when a routine needs it to fulfil a request.
        /// </summary>
        /// <param name="force">
        /// True when the pages are asked for (to save, print or search them): the report is run as it is.
        /// False when it is only to be shown: then a report that lacks a parameter value asks for it.
        /// </param>
        private async Task LoadPageIfNeeded(bool force = true)
        {
            // A load already running (e.g. the one the designer's Preview tab started) is joined,
            // not skipped: returning before it finishes left callers with no pages.
            while (_pgs == null && _loadTask != null && !_loadTask.IsCompleted)
            {
                await _loadTask;
                if (!force || _state == ViewerState.Stopped)
                    return;
            }
            if (_pgs != null || (!force && _settled))
                return;
            if (!force && !HasSource)
            {
                _Report = null;
                ClearParameterFields();
                Settle(ViewerState.Empty);      // nothing to run
                ShowState();
                return;
            }

            _loadTask = LoadPages(force, null);
            await _loadTask;
        }

        /// <summary>
        /// Loads the report to show it, unless that has been done already, whatever came of it. A window
        /// that brings a viewer on screen calls this rather than wait for the viewer to paint.
        /// </summary>
        internal async Task ShowReport()
        {
            await LoadPageIfNeeded(false);
            _DrawPanel.Invalidate();
        }

        // Runs the report that is already loaded once more, with the parameters as they are now.
        private async Task RunAgain()
        {
            while (_loadTask != null && !_loadTask.IsCompleted)
            {
                try
                {
                    await _loadTask;
                }
                catch (Exception)
                {
                    // whoever started that load is told
                }
            }
            if (_Report == null)
                return;
            _loadTask = LoadPages(true, _Report);
            await _loadTask;
        }

        // From the top: reads the report again, as after an error or a run that was given up.
        private async Task LoadAgain()
        {
            _pgs = null;
            SetViewedPages(null);
            _loadFailed = false;
            _settled = false;
            _cancelRequested = false;
            await LoadPageIfNeeded(false);
            _DrawPanel.Invalidate();
        }

        // rerun: the loaded report to run again; null to read the report first.
        private async Task LoadPages(bool force, Report rerun)
        {
            _cancelRequested = false;
            int startVersion = _sourceVersion;
            BeginRun();
            try
            {
                await Task.Yield();         // the caller gets its task before the work starts

                // The source can change meanwhile; what was read then belongs to the old report, so
                // load again until a load finishes on the current source.
                while (true)
                {
                    int version = _sourceVersion;
                    var attempt = _attempt = new Attempt();
                    ViewerState outcome;
                    try
                    {
                        outcome = rerun != null && version == startVersion
                            ? await RunPages(rerun, attempt)
                            : await LoadOnce(force, attempt);
                    }
                    catch (Exception ex) when (!attempt.IsAbandoned && !IsDisposed)
                    {
                        // the report could not be read at all (no such file): shown, and the caller told
                        _pgs = null;
                        _loadFailed = true;
                        _errorMsgs = new List<string> { ex.Message };
                        Settle(ViewerState.Error);
                        throw;
                    }
                    catch (Exception) when (attempt.IsAbandoned)
                    {
                        outcome = ViewerState.Stopped;
                    }

                    if (IsDisposed)
                        return;
                    if (_cancelRequested)
                    {
                        _pgs = null;
                        SetViewedPages(null);
                        Settle(ViewerState.Stopped);
                        return;
                    }
                    if (version != _sourceVersion)
                        continue;

                    SetViewedPages(_pgs);
                    CalcZoom();                         // this could affect zoom
                    Settle(outcome);
                    _DrawPanel.Invalidate();
                    return;
                }
            }
            finally
            {
                EndRun();
            }
        }

        private void Settle(ViewerState state)
        {
            _settled = true;
            _state = state;
        }

        // Reads the report and, unless it lacks a value, runs it. Leaves the pages in _pgs.
        private async Task<ViewerState> LoadOnce(bool force, Attempt attempt)
        {
            Report report;
            string failedMsg = null;
            _loadFailed = false;
            _parseMsgs = _errorMsgs = null;         // drop diagnostics of the previously shown report

            if (_externalReport != null)
            {
                report = _externalReport;
                await PendingWork(report, attempt);
                if (attempt.IsAbandoned)
                    return ViewerState.Stopped;
                (_parseMsgs, int severity) = TakeErrors(report);
                if (severity > 4)
                    report = null;                  // same rule as parsed sources
            }
            else if (!HasSource)
            {
                if (!force)
                {
                    _Report = null;
                    ClearParameterFields();
                    return ViewerState.Empty;
                }
                report = await Parse(GetReportEmptyMsg(), attempt);
            }
            else
            {
                _phase = Strings.Viewer_Running_Reading;
                report = await Parse(_SourceRdl ?? await GetRdlSource(), attempt);
            }
            if (attempt.IsAbandoned)
                return ViewerState.Stopped;

            if (report == null)
            {
                // The pages are then a report of the errors, for whoever saves or searches them; the
                // viewer itself shows the errors in its own way.
                _loadFailed = true;
                IList errors = _parseMsgs ?? new List<string>();
                _errorMsgs = errors;
                failedMsg = GetReportErrorMsg();
                _ReportDescription = _ReportAuthor = _ReportName = null;
                report = await Parse(failedMsg, attempt);
                if (attempt.IsAbandoned)
                    return ViewerState.Stopped;
                _parseMsgs = errors;
                if (report == null)
                {
                    _PageWidth = _PageHeight = 0;
                    _Report = null;
                    return ViewerState.Error;
                }
            }
            else if (_externalReport == null)
                NameReport(report);

            _errorMsgs = _parseMsgs;
            _Report = report;
            await UseReport(report);
            if (attempt.IsAbandoned)
                return ViewerState.Stopped;

            if (!force && !_loadFailed && _ShowParameters && await NeedsParameters(report))
                return ViewerState.ParametersRequired;

            ViewerState outcome = await RunPages(report, attempt);
            if (_loadFailed)
            {
                _errorMsgs = _parseMsgs;            // not what the report of the errors had to say of itself
                return outcome == ViewerState.Stopped ? outcome : ViewerState.Error;
            }
            return !HasSource && outcome == ViewerState.Report ? ViewerState.Empty : outcome;
        }

        // Compiles RDL, off the UI thread: a parse asks the database about the report's queries. Null when
        // it failed (or was given up), with why in _parseMsgs.
        private async Task<Report> Parse(string rdl, Attempt attempt)
        {
            NeedPassword password = OnUiThread(GetDataSourceReferencePassword);
            CrossDelegate.GetContent subreport = OnUiThread(dSubReportGetContent);
            string folder = _SourceFileName != null ? Path.GetDirectoryName(_SourceFileName.LocalPath) : this.Folder;

            Task<Report> work = Task.Run(() =>
            {
                var parser = new RDLParser(rdl) { DataSourceReferencePassword = password, Folder = folder };   // throws for what is not XML
                parser.OnSubReportGetContent.SubReportGetContent = subreport;
                return parser.Parse();
            });
            if (!await Finished(work, attempt))
                return null;

            try
            {
                Report report = await work;
                (_parseMsgs, int severity) = TakeErrors(report);
                return severity > 4 ? null : report;    // don't return when severe errors
            }
            catch (Exception ex)
            {
                _parseMsgs = new List<string> { ex.Message, ex.StackTrace };
                return null;
            }
        }

        // The errors a report has logged, which are then cleared from it; null when there are none.
        private static (IList Messages, int Severity) TakeErrors(Report report)
        {
            int severity = report.ErrorMaxSeverity;
            if (severity <= 0)
                return (null, severity);
            var messages = new List<string>();
            foreach (object message in report.ErrorItems ?? new List<string>())
                messages.Add(message?.ToString());
            report.ErrorReset();
            return (messages, severity);
        }

        // If we've loaded the report; we should tell it where it got loaded from
        private void NameReport(Report report)
        {
            try
            {
                if (_SourceFileName != null)
                {
                    report.Name = Path.GetFileNameWithoutExtension(_SourceFileName.LocalPath);
                    report.Folder = Path.GetDirectoryName(_SourceFileName.LocalPath);
                }
                else
                {
                    report.Folder = this.Folder;
                    report.Name = this.ReportName;
                }
            }
            catch
            {
                // Don't care much if this fails; and don't want to null out report if it does
            }
        }

        // Gets the data and lays out the pages, off the UI thread. Leaves the pages in _pgs, which is null
        // when the report could not be run; why is then in _errorMsgs.
        private async Task<ViewerState> RunPages(Report report, Attempt attempt)
        {
            IDictionary parameters = await GetParameters();     // split parms into dictionary
            s_work.TryGetValue(report, out Task previous);

            Task<Pages> work = Task.Run(async () =>
            {
                await Quietly(previous);
                if (attempt.IsAbandoned)
                    return null;

                _phase = Strings.Viewer_Running_Data;
                await report.RunGetData(parameters);
                if (attempt.IsAbandoned)
                    return null;

                // New data starts every drill-down toggle collapsed (or as the report says) again;
                // the viewer draws the +/- and lays out toggled groups.
                _phase = Strings.Viewer_Running_Pages;
                report.ClearToggles();
                report.InteractiveToggles = true;
                return await report.BuildPages();
            });
            s_work.AddOrUpdate(report, work);
            if (!await Finished(work, attempt))
                return ViewerState.Stopped;

            Pages pages = null;
            string failure = null;
            try
            {
                pages = await work;
            }
            catch (Exception ex)
            {
                failure = ex.Message;
            }

            (IList logged, _) = TakeErrors(report);
            var messages = new List<string>();
            foreach (IList source in new[] { _parseMsgs, logged })
            {
                if (source == null)
                    continue;
                foreach (object message in source)
                    messages.Add(message?.ToString());
            }
            if (failure != null && !messages.Exists(m => m != null && m.Contains(failure)))
                messages.Insert(0, failure);
            _errorMsgs = messages.Count > 0 ? messages : null;

            _pgs = pages;
            return pages == null ? ViewerState.Error : ViewerState.Report;
        }

        // True when the work is done; false when it was given up first. The work then goes on by itself.
        private static async Task<bool> Finished(Task work, Attempt attempt)
        {
            await Task.WhenAny(work, attempt.Abandoned);
            if (!attempt.IsAbandoned)
                return true;
            _ = Quietly(work);      // nobody else looks at how it ends
            return false;
        }

        private static async Task Quietly(Task work)
        {
            if (work == null)
                return;
            try
            {
                await work.ConfigureAwait(false);
            }
            catch (Exception)
            {
                // of a run nobody waits for any more
            }
        }

        // Waits for a run of the report that was given up but still uses it.
        private static async Task PendingWork(Report report, Attempt attempt = null)
        {
            if (report == null || !s_work.TryGetValue(report, out Task work) || work.IsCompleted)
                return;
            if (attempt == null)
                await Quietly(work);
            else
                await Task.WhenAny(work, attempt.Abandoned);
        }

        // Applications expect to be asked for a password or a subreport on the UI thread, where dialogs
        // are; the parse and the run are not on it. The UI thread is awaiting them, not blocked, so handing
        // it the call cannot deadlock.
        private NeedPassword OnUiThread(NeedPassword ask) =>
            ask == null ? null : () => InvokeRequired ? (string)Invoke(ask) : ask();

        private CrossDelegate.GetContent OnUiThread(CrossDelegate.GetContent get) =>
            get == null ? null : name => InvokeRequired ? (string)Invoke(get, name) : get(name);

        // ── Progress ─────────────────────────────────────────────────────────────

        private void BeginRun()
        {
            _running = true;
            _phase = "";
            _runStarted = DateTime.UtcNow;
            _RunButton.Enabled = false;
            if (_ShowWaitDialog)
            {
                _waitShown = true;
                showWait();
            }
            else if (FindForm() != null)
            {
                _progressTimer = new Timer { Interval = 60 };
                _progressTimer.Tick += ProgressTick;
                _progressTimer.Start();
            }
        }

        private void EndRun()
        {
            _running = false;
            _attempt = null;
            _progressTimer?.Dispose();
            _progressTimer = null;
            _progressShown = false;
            if (_waitShown)
            {
                _waitShown = false;
                this.HideWaiter();
            }
            if (IsDisposed)
                return;
            _RunButton.Enabled = true;
            ShowState();
        }

        private void ProgressTick(object sender, EventArgs e)
        {
            if (!_running || IsDisposed || !_ShowProgress)
                return;
            TimeSpan elapsed = DateTime.UtcNow - _runStarted;
            if (elapsed.TotalMilliseconds < ProgressDelay)
                return;

            string line = elapsed.TotalSeconds < 2 ? _phase
                : string.Format(Strings.Viewer_Running_Elapsed, _phase, (int)elapsed.TotalSeconds);
            if (_progressShown)
                _StatePanel.Advance(line);
            else
            {
                _progressShown = true;
                ShowState();
                _StatePanel.Advance(line);
            }
        }

        /// <summary>
        /// Gives up the run in progress, if there is one: nothing of it is shown, and the viewer can be
        /// used again at once. See the remarks of <see cref="ShowProgress"/> for what goes on after that.
        /// </summary>
        internal void CancelRun()
        {
            if (!_running)
                return;
            _cancelRequested = true;
            _attempt?.Abandon();
        }

        // For what cannot go on without the pages: the user gave up the run that would have made them.
        private void ThrowIfStopped()
        {
            if (_pgs == null && _state == ViewerState.Stopped)
                throw new OperationCanceledException(Strings.Viewer_Stopped_Title);
        }
    }
}
