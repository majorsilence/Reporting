// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.RdlViewer.Shell;
using RdlReader.Resources;
using Ids = Majorsilence.Reporting.RdlReader.ReaderCommandIds;

namespace Majorsilence.Reporting.RdlReader
{
    // What the reader can do. The ribbon, the File menu, the tabs' menu and the keys all run these.
    public partial class RdlReader : IShellHost
    {
        private ReaderChrome _chrome;
        private bool _printing;

        /// <summary>The document row, the ribbon and the commands behind them.</summary>
        internal ReaderChrome Chrome => _chrome;

        ThemeScope IShellHost.PaintScope => ThemeScope;

        float IShellHost.DisplayScale => LogicalToDeviceUnits(1000) / 1000f;

        bool IShellHost.IsShowing => Visible;

        private RdlViewer.RdlViewer ActiveViewer => ActiveDocument?.Viewer;

        private bool HasDocument() => ActiveDocument != null;

        // Whether the active report shows its pages: what acts on pages waits for them.
        private bool HasPages() => ActiveViewer is { State: ViewerState.Report, PageCount: > 0 };

        private void RegisterCommands()
        {
            void Add(string id, Action execute, Func<bool> canExecute = null, Func<bool> isChecked = null) =>
                _chrome.Commands.Add(new ShellCommand(id, execute, canExecute, isChecked));
            void AddAsync(string id, Func<Task> execute, Func<bool> canExecute = null, Func<bool> isChecked = null) =>
                _chrome.Commands.Add(new ShellCommand(id, execute, canExecute, isChecked));

            AddAsync(Ids.FileOpen, OpenReportsAsync);
            Add(Ids.FileClose, () => CloseDocument(ActiveDocument), HasDocument);
            Add(Ids.WindowCloseAll, CloseAllDocuments, HasDocument);
            AddAsync(Ids.FileSaveAs, () => ExportAsync(null), CanExport);
            foreach (ViewerExport.Format format in ViewerExport.Formats())
                AddAsync(Ids.FileExportPrefix + format.Id, () => ExportAsync(format), CanExport);
            AddAsync(Ids.FilePrint, PrintAsync, CanExport);
            Add(Ids.FileExit, Close);

            Add(Ids.EditCopy, () => ActiveViewer.Copy(), () => HasPages() && ActiveViewer.CanCopy);
            AddAsync(Ids.EditFind, FindAsync, HasPages, () => ActiveViewer?.ShowFindPanel == true);
            Add(Ids.EditSelectTool, () => ActiveViewer.SelectTool = !ActiveViewer.SelectTool, HasPages, () => ActiveViewer?.SelectTool == true);

            Add(Ids.PageFirst, () => ActiveViewer.PageCurrent = 1, () => HasPages() && ActiveViewer.PageCurrent > 1);
            Add(Ids.PagePrevious, () => ActiveViewer.PageCurrent--, () => HasPages() && ActiveViewer.PageCurrent > 1);
            Add(Ids.PageNext, () => ActiveViewer.PageCurrent++, () => HasPages() && ActiveViewer.PageCurrent < ActiveViewer.PageCount);
            Add(Ids.PageLast, () => ActiveViewer.PageCurrent = ActiveViewer.PageCount, () => HasPages() && ActiveViewer.PageCurrent < ActiveViewer.PageCount);

            Add(Ids.ZoomFitPage, () => ActiveViewer.ZoomMode = ZoomEnum.FitPage, HasPages, () => HasPages() && ActiveViewer.ZoomMode == ZoomEnum.FitPage);
            Add(Ids.ZoomFitWidth, () => ActiveViewer.ZoomMode = ZoomEnum.FitWidth, HasPages, () => HasPages() && ActiveViewer.ZoomMode == ZoomEnum.FitWidth);
            Add(Ids.ZoomActualSize, () => ActiveViewer.Zoom = 1, HasPages,
                () => HasPages() && ActiveViewer is { ZoomMode: ZoomEnum.UseZoom, Zoom: 1 });
            Add(Ids.ZoomOut, () => ActiveViewer.ZoomStep(closer: false), HasPages);
            Add(Ids.ZoomIn, () => ActiveViewer.ZoomStep(closer: true), HasPages);
            Add(Ids.ZoomTo, ShowZoomTo, HasPages);

            void AddLayout(string id, ScrollModeEnum mode) =>
                Add(id, () => ActiveViewer.ScrollMode = mode, HasDocument, () => ActiveViewer?.ScrollMode == mode);
            AddLayout(Ids.LayoutSinglePage, ScrollModeEnum.SinglePage);
            AddLayout(Ids.LayoutContinuous, ScrollModeEnum.Continuous);
            AddLayout(Ids.LayoutFacing, ScrollModeEnum.Facing);
            AddLayout(Ids.LayoutContinuousFacing, ScrollModeEnum.ContinuousFacing);

            Add(Ids.ViewDocumentMap, () => ActiveViewer.ShowDocumentMap = !ActiveViewer.ShowDocumentMap,
                () => HasPages() && ActiveViewer.HasDocumentMap, () => ActiveViewer is { ShowDocumentMap: true, HasDocumentMap: true });
            Add(Ids.ViewThumbnails, () => ActiveViewer.ShowThumbnails = !ActiveViewer.ShowThumbnails, HasPages, () => ActiveViewer?.ShowThumbnails == true);
            Add(Ids.ViewParameters, () => ActiveViewer.ShowParameterPanel = !ActiveViewer.ShowParameterPanel, HasDocument, () => ActiveViewer?.ShowParameterPanel == true);
            AddAsync(Ids.ViewWarnings, () => ActiveViewer.ShowWarnings(), () => ActiveViewer?.Messages.Count > 0);
            Add(Ids.ViewToggleTheme, ToggleTheme);
            Add(Ids.HelpAbout, () =>
            {
                using var about = new DialogAbout();
                about.ShowDialog();
            });

            _chrome.AssignShortcuts();
        }

        // Saving and printing run a report that waits for its parameters as it is, as they always did;
        // while it runs they have to wait.
        private bool CanExport() => ActiveViewer is { } viewer && viewer.State is ViewerState.Report or ViewerState.ParametersRequired or ViewerState.Stopped;

        // Keys go to the commands from here only: the menus show them but carry none of their own.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_chrome.ProcessShortcut(keyData, TakesShortcut, out bool handled) && handled)
                return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // Ctrl+C in a text box (a parameter, the find bar) copies from the box.
        private bool TakesShortcut(ShellCommand command) => command.Id != Ids.EditCopy || !HasFocusedTextBox(Controls.OfType<Control>());

        // Looked for at every depth: Form.GetFocusedControl knows only the controls directly on the window.
        private static bool HasFocusedTextBox(IEnumerable<Control> controls) =>
            controls.Any(c => (c is TextBoxBase && c.Focused) || HasFocusedTextBox(c.Controls.OfType<Control>()));

        private async Task OpenReportsAsync()
        {
            using var ofd = new OpenFileDialog
            {
                Filter = Strings.RdlReader_menuFileOpen_Click_Filter,
                FilterIndex = 1,
                CheckFileExists = true,
                Multiselect = true,
            };
            if (await ofd.ShowDialogAsync(this) != DialogResult.OK)
                return;
            foreach (string file in ofd.FileNames)
                await OpenDocumentAsync(new Uri(file));
        }

        private async Task ExportAsync(ViewerExport.Format format) =>
            await ViewerExport.SaveAsync(ActiveViewer, this, format, AskTiffColors);

        // A TIF can be in colour or in black and white.
        private OutputPresentationType? AskTiffColors(OutputPresentationType type)
        {
            if (type != OutputPresentationType.TIF)
                return type;
            return MessageBox.Show(this, Strings.RdlReader_ShowF_WantSaveColorsInTIF, Strings.RdlReader_ShowF_Export, MessageBoxButtons.YesNoCancel) switch
            {
                DialogResult.Yes => OutputPresentationType.TIF,
                DialogResult.No => OutputPresentationType.TIFBW,
                _ => null,
            };
        }

        private async Task PrintAsync()
        {
            if (_printing)
            {
                MessageBox.Show(Strings.RdlReader_ShowC_PrintOneFile);
                return;
            }

            _printing = true;
            try
            {
                await ViewerExport.PrintAsync(ActiveViewer, this);
            }
            finally
            {
                _printing = false;
            }
        }

        // Shows the find bar, which finds what is in it; once it shows, finds the next.
        private async Task FindAsync()
        {
            RdlViewer.RdlViewer viewer = ActiveViewer;
            if (!viewer.ShowFindPanel)
                viewer.ShowFindPanel = true;
            else
                await viewer.FindNext();
        }

        private void ShowZoomTo()
        {
            var dlg = new ZoomTo(ActiveViewer) { StartPosition = FormStartPosition.CenterParent };
            dlg.ShowDialog();
        }

        /// <summary>Switches between the light and the dark theme, and keeps the choice for the next run.</summary>
        internal void ToggleTheme()
        {
            _state.Theme = _chrome.IsDarkTheme() ? ShellChrome.LightThemeName : ShellChrome.DarkThemeName;
            ThemeApplier.Apply(ThemeScope, _state.Theme, null);
            SaveState();
        }
    }
}
