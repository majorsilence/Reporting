using System;
using Majorsilence.Forms;
using System.IO;
using System.Linq;
using RdlReader.Resources;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.RdlViewer.Shell;
using System.Collections.Generic;

namespace Majorsilence.Reporting.RdlReader
{
    using System.Diagnostics;
    using System.Threading.Tasks;

    /// <summary>
    /// RdlReader is a application for displaying reports based on RDL.
    /// </summary>
    public partial class RdlReader : IMessageFilter
    {
        private readonly ReaderState _state;
        private readonly List<ReaderDocument> _documents = new List<ReaderDocument>();
        private readonly ViewerStatePanel _noReport = new ViewerStatePanel { Dock = DockStyle.Fill, Name = "noReport" };
        private readonly string _caption;
        private ReaderDocument _activeDocument;
        private bool _syncingTabs;      // the window itself moves the tab selection
        private bool _restored;         // the last session is open again: from now on what is open is what to save
        private Rdl.NeedPassword _GetPassword;
        private string _DataSourceReferencePassword = null;

        public RdlReader()
        {
            _state = ReaderState.Load();
            if (!string.IsNullOrEmpty(_state.Theme))
                ThemeApplier.Apply(null, _state.Theme, null);       // before anything is painted

            InitializeComponent();
            _chrome = new ReaderChrome(this, mainTC, () => ActiveViewer, () => _state.RecentFiles.Count > 0, components);
            RegisterCommands();
            _chrome.Build();
            BuildTabMenu();
            // docked controls are laid out from the last one added to the first: the document row is on top
            Controls.Add(_chrome.Ribbon);
            Controls.Add(_chrome.DocumentRow);

            var branding = ReportingBranding.Current;
            _caption = _chrome.ShellText("$this.Text");
            Text = _caption;
            if (branding.Icon != null)
                Icon = branding.Icon;
            _chrome.AboutMenuItem.Visible = branding.ShowAboutBox;

            documentPanel.Controls.Add(_noReport);
            _noReport.Show(ViewerState.Empty, null, canOpen: true);
            _noReport.OpenClicked += async (sender, e) => await OpenReportsAsync();
            RecentFilesMenu();

            // CustomReportItem load
            RdlEngineConfig.GetCustomReportTypes();


            this.Closing += this.RdlReader_Closing;
            _GetPassword = new Rdl.NeedPassword(this.GetPassword);

            this.Load += RdlReader_Load;
        }

        [Obsolete("This constructor was only for Mono compatibility, use RdlReader() instead.")]
        public RdlReader(bool mono) : this()
        {
        }

        /// <summary>Opens the reports named on the command line, or else those of the last session.</summary>
        public async void RdlReader_Load(object sender, EventArgs e)
        {
            await RestoreSessionAsync();
        }

        private async Task RestoreSessionAsync()
        {
            var files = _startUpFiles ?? _state.CurrentFiles.ToDictionary(file => new Uri(file), _ => string.Empty);
            foreach (KeyValuePair<Uri, string> file in files)
            {
                if (IsDisposed)
                    return;
                await AddDocumentAsync(file.Key, file.Value, activate: false);
            }
            _restored = true;
            // only the one on screen is run; the others are as their tabs are chosen
            if (_activeDocument == null)
                ActivateDocument(_documents.LastOrDefault());
        }

        // The pictures are drawn in the theme's text colour, at the display's scale.
        protected override void OnThemeChanged(EventArgs e)
        {
            _chrome?.ApplyThemeColors();
            base.OnThemeChanged(e);
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            _chrome.ApplyThemeColors();
            _chrome.PlaceNewReportButton();     // the tabs' text has another width in the display's pixels
        }

        // The window knows the scale of the display it is on once it is shown; it was built before.
        protected override void OnLoad(EventArgs e)
        {
            _chrome.ApplyThemeColors();
            base.OnLoad(e);
        }

        /// <summary>
        /// Handles mousewheel processing when window under mousewheel doesn't have focus
        /// </summary>
        /// <param name="m"></param>
        /// <returns></returns>
        // This was raw Win32 message-loop plumbing (user32.dll WindowFromPoint/SendMessage P/Invoke,
        // WM_MOUSEWHEEL constant matching) to route mousewheel scrolling to whatever MDI child is
        // under the cursor even without focus -- fundamentally Windows-only and would fail at
        // runtime on Linux/macOS even if it compiled. Not needed under Majorsilence.Forms, which routes
        // wheel events to the control under the pointer anyway, so the filter is not even registered:
        // Application would keep the window alive for it. Kept the IMessageFilter interface for API shape.
        public bool PreFilterMessage(ref Message m)
        {
            return false;
        }

        string GetPassword()
        {
            if (_DataSourceReferencePassword != null)
                return _DataSourceReferencePassword;

            DataSourcePassword dlg = new DataSourcePassword();
            if (dlg.ShowDialog() == DialogResult.OK)
                _DataSourceReferencePassword = dlg.PassPhrase;

            return _DataSourceReferencePassword;
        }

        /// <summary>
        /// Uri, Parameters
        /// </summary>
        private static Dictionary<Uri, String> _startUpFiles;

        private const string SET_DEFAULT_PRINTER = "Default";

        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            string[] args = Environment.GetCommandLineArgs();

            string reportFile = string.Empty;
            string parameters = string.Empty;
            string printerName = string.Empty;

            for (int i = 0; i < args.Length; i++)
            {
                string argValue = args[i];
                if (argValue == "-r")
                {
                    reportFile = args[i + 1];
                    if (System.IO.Path.GetDirectoryName(reportFile) == string.Empty)
                    {
                        // Try to find the file in the current working directory
                        reportFile = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), System.IO.Path.GetFileName(reportFile));
                    }
                }
                else if (argValue == "-p")
                {
                    parameters = args[i + 1];
                }
                // if we have nothing or key after -print then we have to set printer by default
                else if (argValue == "-print")
                {
                    if (args.Length > i + 1 && !args[i + 1].StartsWith("-"))
                    {
                        printerName = args[i + 1];
                    }
                    else
                    {
                        printerName = SET_DEFAULT_PRINTER;
                    }
                }
            }

            if (reportFile == string.Empty)
            {
                // keep backwards compatiablity from when it worked with only a filename being passed in

                if (args.Length > 1)
                {
                    if (args[1].Length >= 5)
                    {
                        reportFile = args[1];
                        if (System.IO.Path.GetDirectoryName(reportFile) == string.Empty)
                        {
                            // Try to find the file in the current working directory
                            reportFile = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), System.IO.Path.GetFileName(reportFile));
                        }
                    }
                }
            }

            if (reportFile != string.Empty)
            {
                if (File.Exists(reportFile))
                {
                    if (!string.IsNullOrWhiteSpace(printerName))
                    {
                        // Main is the process entry point: there is no UI loop or SynchronizationContext yet, so
                        // waiting here cannot deadlock, and the STA thread has to stay the one that runs Application.
                        SilentPrint(reportFile, parameters, printerName).GetAwaiter().GetResult();
                        return;
                    }

                    _startUpFiles = new Dictionary<Uri, string>();
                    _startUpFiles.Add(new Uri(reportFile), parameters);
                }
                else
                {
                    MessageBox.Show(string.Format(Strings.RdlReader_ShowD_ReportNotLoaded, reportFile), Strings.RdlReader_Show_MyFyiReporting, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            
            Application.EnableVisualStyles();
            Application.DoEvents();
            
            Application.Run(new RdlReader());
        }

        /// <summary>
        /// The `-print &lt;printername&gt;` command line: prints the report to the named printer (the
        /// system default when it is empty) without showing any window.
        /// </summary>
        public static async Task SilentPrint(string reportPath, string parameters, string printerName = null)
        {
            var rdlViewer = new Majorsilence.Reporting.RdlViewer.RdlViewer();
            rdlViewer.Visible = false;
            await rdlViewer.SetSourceFile(new Uri(reportPath));
            rdlViewer.Parameters = parameters;
            await rdlViewer.Rebuild();

            try
            {
                using var pd = await rdlViewer.CreatePrintDocument();
                if (!string.IsNullOrWhiteSpace(printerName))
                {
                    pd.PrinterSettings.PrinterName = printerName;
                }
                await rdlViewer.Print(pd);
            }
            catch (Exception ex)
            {
#if !DEBUG
                const string rdlreaderlog = "RdlReaderLog.txt";
                if (!File.Exists(rdlreaderlog))
                {
                    File.Create(rdlreaderlog).Dispose();
                }

                File.AppendAllLines(
                    rdlreaderlog,
                    new[] { string.Format("[{0}] {1}", DateTime.Now.ToString("dd.MM.yyyy H:mm:ss"), ex.Message) });
#endif
                Debug.WriteLine(Strings.RdlReader_ShowC_PrintError + ex.Message);
            }
        }

        // ── The open reports ─────────────────────────────────────────────────────

        /// <summary>The open reports, in the order they were opened.</summary>
        internal IReadOnlyList<ReaderDocument> Documents => _documents;

        /// <summary>The report on screen; null when none is open.</summary>
        internal ReaderDocument ActiveDocument => _activeDocument;

        /// <summary>Opens a report on a tab of its own and shows it; one that is open already is only shown.</summary>
        internal async Task OpenDocumentAsync(Uri file)
        {
            ReaderDocument open = _documents.FirstOrDefault(d => d.SourceFile == file);
            if (open != null)
            {
                ActivateDocument(open);
                return;
            }

            _state.NoteRecent(file.LocalPath);
            RecentFilesMenu();
            await AddDocumentAsync(file, string.Empty, activate: true);
        }

        private async Task AddDocumentAsync(Uri file, string parameters, bool activate)
        {
            var document = new ReaderDocument { Dock = DockStyle.Fill, Visible = false };
            document.Viewer.GetDataSourceReferencePassword = _GetPassword;
            document.Viewer.ViewStateChanged += (sender, e) =>
            {
                if (document == _activeDocument)
                    _chrome.SyncViewCommands();
            };
            if (!string.IsNullOrEmpty(parameters))
                document.Parameters = parameters;       // before the file, whose first run is with them

            await ShowErrorInViewer(document, () => document.SetSourceFile(file));     // not on screen: noted, not run

            document.Tab = new TabPage { Name = document.Title, Text = document.Title, Tag = document, ToolTipText = file.LocalPath };
            _documents.Add(document);
            documentPanel.Controls.Add(document);
            _syncingTabs = true;        // the first tab added selects itself; activation is ours to do
            try
            {
                mainTC.Controls.Add(document.Tab);
            }
            finally
            {
                _syncingTabs = false;
            }
            _chrome.PlaceNewReportButton();
            if (activate)
                await ShowDocumentAsync(document);
        }

        /// <summary>Shows an open report, which is run if it has not been yet.</summary>
        internal async void ActivateDocument(ReaderDocument document)
        {
            await ShowDocumentAsync(document);
        }

        private async Task ShowDocumentAsync(ReaderDocument document)
        {
            if (document != _activeDocument)
            {
                _activeDocument = document;
                // the new one is shown before the old one is hidden, so the area is never empty in between
                if (document != null)
                    document.Visible = true;
                foreach (ReaderDocument other in _documents)
                {
                    if (other != document)
                        other.Visible = false;
                }
                _noReport.Visible = document == null;

                if (document != null && mainTC.SelectedTab != document.Tab)
                    SelectTab(document.Tab);
                Text = document == null ? _caption : _caption + " - [" + document.Title + "]";
                _chrome.SyncViewCommands();
                document?.Viewer.Focus();
            }

            if (document != null)
                await ShowErrorInViewer(document, document.Viewer.ShowReport);
        }

        // A report that cannot be loaded says why where its pages would be.
        private static async Task ShowErrorInViewer(ReaderDocument document, Func<Task> load)
        {
            try
            {
                await load();
            }
            catch (Exception) when (document.IsDisposed || document.Viewer.State == ViewerState.Error)
            {
            }
        }

        private void SelectTab(TabPage tab)
        {
            _syncingTabs = true;
            try
            {
                mainTC.SelectTab(tab);
            }
            finally
            {
                _syncingTabs = false;
            }
        }

        /// <summary>Closes an open report; when it was on screen, the one before it takes its place.</summary>
        internal void CloseDocument(ReaderDocument document)
        {
            int index = _documents.IndexOf(document);
            if (index < 0)
                return;
            _documents.RemoveAt(index);
            ReaderDocument next = document != _activeDocument ? _activeDocument
                : _documents.Count == 0 ? null : _documents[Math.Max(index - 1, 0)];

            _syncingTabs = true;    // the selection moves about as the tab goes; activation is ours to do
            try
            {
                mainTC.Controls.Remove(document.Tab);
                if (next != null)
                    mainTC.SelectTab(next.Tab);
            }
            finally
            {
                _syncingTabs = false;
            }
            document.Tab.Tag = null;
            document.Tab.Dispose();
            _chrome.PlaceNewReportButton();

            ActivateDocument(next);
            documentPanel.Controls.Remove(document);
            document.Dispose();
        }

        private void CloseAllDocuments()
        {
            foreach (ReaderDocument document in _documents.Where(d => d != _activeDocument).ToArray())
                CloseDocument(document);        // the one on screen last, so that none of the others is run on the way
            CloseDocument(_activeDocument);
        }

        // The user chose a tab.
        private void mainTC_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (!_syncingTabs && mainTC.SelectedTab?.Tag is ReaderDocument document)
                ActivateDocument(document);
        }

        private void BuildTabMenu()
        {
            foreach (string id in new[] { ReaderCommandIds.FileClose, ReaderCommandIds.WindowCloseAll })
                tabMenu.Items.Add(_chrome.WithCommand(new ToolStripMenuItem(), id, ShellChrome.CommandRefresh.Never));
        }

        // The menu of the tab under the pointer, whose report is shown first: the menu acts on that one.
        private void mainTC_MouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right)
                return;
            for (int i = 0; i < mainTC.TabCount; i++)
            {
                if (!mainTC.GetTabRect(i).Contains(e.Location))
                    continue;
                ActivateDocument(mainTC.TabPages[i].Tag as ReaderDocument);
                tabMenu.Show(mainTC, e.Location);
                return;
            }
        }

        // ── What is kept ─────────────────────────────────────────────────────────

        private void RdlReader_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            SaveState();
        }

        private void SaveState()
        {
            if (_restored)
            {
                _state.CurrentFiles.Clear();
                _state.CurrentFiles.AddRange(_documents.Where(d => d.SourceFile != null).Select(d => d.SourceFile.LocalPath));
            }
            _state.Save();
        }

        // Lists the recent reports under File, Recent Files, the latest first.
        private void RecentFilesMenu()
        {
            ToolStripItemCollection entries = _chrome.RecentFilesMenu.DropDownItems;
            entries.Clear();
            for (int i = 0; i < _state.RecentFiles.Count; i++)
            {
                string file = _state.RecentFiles[i];
                var entry = new ToolStripMenuItem($"{i + 1} {file}");
                entry.Click += async (sender, e) => await OpenDocumentAsync(new Uri(file));
                entries.Add(entry);
            }
        }
    }
}
