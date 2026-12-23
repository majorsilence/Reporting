// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlDesign.Commands;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.RdlViewer.Shell;
using Ids = Majorsilence.Reporting.RdlDesign.Commands.DesignerCommandIds;

namespace Majorsilence.Reporting.RdlDesign
{
    // The designer window's commands. Those that act on the report being worked on are the ribbon
    // shell's own (DesignerChrome.RegisterEditingCommands), the same in the embeddable control; the
    // ones registered here are the window's: its files, its reports, its tools and its help. What
    // each of them does is in RdlDesigner.cs; where each one is shown is decided by DesignerChrome.
    public partial class RdlDesigner : IDesignerChromeHost
    {
        // The ribbon shell: the document row, the ribbon, the expression row, the status bar, and the
        // commands they are bound to.
        private DesignerChrome _chrome;

        /// <summary>Everything the designer can do, by id (see <see cref="DesignerCommandIds"/>).</summary>
        internal ShellCommandRegistry Commands => _chrome.Commands;

        /// <summary>The command a ribbon item, menu entry or button runs; null when it is not bound to one.</summary>
        internal ShellCommand CommandFor(object target) => _chrome.CommandFor(target);

        /// <summary>The command a key combination runs; null when the keys are no command's shortcut.</summary>
        internal ShellCommand CommandForKeys(Keys keys) => _chrome.CommandForKeys(keys);

        // ── What the ribbon shell asks of the window ─────────────────────────────

        IWin32Window IDesignerChromeHost.DialogOwner => this;

        Form IDesignerChromeHost.OwnerForm => this;

        ThemeScope IShellHost.PaintScope => ThemeScope;

        float IShellHost.DisplayScale => LogicalToDeviceUnits(1000) / 1000f;

        bool IShellHost.IsShowing => Visible;

        RdlEditPreview IDesignerChromeHost.ActiveEditor => ActiveDocument?.RdlEditor;

        IEnumerable<RdlEditPreview> IDesignerChromeHost.OpenEditors => Documents.Select(d => d.RdlEditor);

        IDesignerIconProvider IDesignerChromeHost.IconProvider => _IconProvider;

        PropertyCtl IDesignerChromeHost.PropertiesPanel => mainProperties;

        bool IDesignerChromeHost.PropertiesShown => _ShowProperties;

        void IDesignerChromeHost.ShowProperties(bool show) => ShowProperties(show);

        Task IDesignerChromeHost.ShowDataSourcesDialogAsync() => ShowDataSourcesDialogAsync();

        // the Data Sets drop-down's "New" entry is called what a data set the report has not got is
        Task IDesignerChromeHost.ShowDataSetDialogAsync(string name) =>
            ShowDataSetDialogAsync(name ?? Resources.Strings.RdlDesigner_menuData_Popup_New);

        void IDesignerChromeHost.MarkModified()
        {
            if (ActiveDocument != null)
                ActiveDocument.Modified = true;
        }

        private void CreateChrome()
        {
            _chrome = new DesignerChrome(this, new DesignerChromeOptions
            {
                DocumentTabs = mainTC,
                HasRecentFiles = () => _RecentFiles.Count > 0,
                DesktopServerText = () => _ServerProcess == null
                    ? Resources.Strings.RdlDesigner_menuTools_Popup_StartDesktop
                    : Resources.Strings.RdlDesigner_menuTools_Popup_StopDesktop,
                PersistUnits = true,
            }, components);
        }

        // ── When a command can run ───────────────────────────────────────────────

        private bool HasDocument() => ActiveDocument != null;

        private bool HasDocuments() => _documents.Count > 0;

        private bool InPreview() => _chrome.InPreview();

        // ── Registration ─────────────────────────────────────────────────────────

        private ShellCommand Add(string id, Action execute, Func<bool> canExecute = null, Func<bool> isChecked = null) =>
            _chrome.Add(id, execute, canExecute, isChecked);

        private ShellCommand AddAsync(string id, Func<Task> execute, Func<bool> canExecute = null) =>
            _chrome.AddAsync(id, execute, canExecute);

        private void AddExport(string id, OutputPresentationType type, bool reportProgress = true)
        {
            AddAsync(id, () => ExportActiveDocumentAsync(type, reportProgress), InPreview);
        }

        private void RegisterCommands()
        {
            // File
            AddAsync(Ids.FileNew, NewReportAsync);
            AddAsync(Ids.FileOpen, OpenReportsAsync);
            AddAsync(Ids.FileClose, CloseActiveDocumentAsync, HasDocument);
            AddAsync(Ids.FileSave, SaveActiveDocumentAsync, HasDocument);
            AddAsync(Ids.FileSaveAs, SaveActiveDocumentAsAsync, HasDocument);
            AddAsync(Ids.FilePrint, PrintActiveDocumentAsync, InPreview);
            AddExport(Ids.FileExportPdf, OutputPresentationType.PDF);
            AddExport(Ids.FileExportPdfOldStyle, OutputPresentationType.PDFOldStyle);
            AddExport(Ids.FileExportTif, OutputPresentationType.TIF);
            AddExport(Ids.FileExportSvg, OutputPresentationType.SVG);
            AddExport(Ids.FileExportCsv, OutputPresentationType.CSV);
            AddExport(Ids.FileExportExcel, OutputPresentationType.ExcelTableOnly);
            AddExport(Ids.FileExportExcel2007, OutputPresentationType.Excel2007);
            // the Word export has never reported its progress in the status bar
            AddExport(Ids.FileExportWord, OutputPresentationType.Word, reportProgress: false);
            AddExport(Ids.FileExportRtf, OutputPresentationType.RTF);
            AddExport(Ids.FileExportPptx, OutputPresentationType.PPTX);
            AddExport(Ids.FileExportXml, OutputPresentationType.XML);
            AddExport(Ids.FileExportHtml, OutputPresentationType.HTML);
            AddExport(Ids.FileExportMhtml, OutputPresentationType.MHTML);
            AddAsync(Ids.FileExit, ExitAsync);

            // Edit, the views, Insert, Format, Data: the same in both designers
            _chrome.RegisterEditingCommands();

            // View
            AddAsync(Ids.ViewShowReportInBrowser, ShowReportInBrowserAsync);
            Add(Ids.ViewToggleTheme, ToggleTheme);

            // Tools
            Add(Ids.ToolsValidateRdl, ShowValidateRdl, () => ActiveDocument?.DesignTab == DesignTabs.Edit);
            AddAsync(Ids.ToolsDesktopServer, ToggleDesktopServerAsync);
            AddAsync(Ids.ToolsOptions, ShowOptionsAsync);

            // Window
            AddAsync(Ids.WindowCloseAll, CloseAllDocumentsAsync, HasDocuments);
            AddAsync(Ids.WindowCloseAllButCurrent, CloseAllDocumentsButActiveAsync, HasDocuments);

            // Help
            AddAsync(Ids.HelpHelp, OpenHelpPageAsync);
            AddAsync(Ids.HelpSupport, OpenSupportPageAsync);
            AddAsync(Ids.HelpAbout, ShowAboutAsync, () => ReportingBranding.Current.ShowAboutBox);

            _chrome.AssignShortcuts();
        }

        // ── Keys ─────────────────────────────────────────────────────────────────

        /// <summary>
        /// Runs the command a shortcut belongs to (see <see cref="DesignerChrome.ProcessShortcut"/>).
        /// </summary>
        /// <remarks>
        /// Like a menu shortcut, the key is taken before the focused control sees it, so Ctrl+C with
        /// the caret in the expression box still goes through the Copy command (which hands it to
        /// that box). A command that cannot run right now leaves the key to the focused control, as
        /// a disabled menu item did.
        /// </remarks>
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (!_chrome.ProcessShortcut(keyData, null, out bool handled))
                return base.ProcessCmdKey(ref msg, keyData);
            return handled;
        }

        // ── Showing the commands' state ──────────────────────────────────────────

        private void SyncCommandChecks() => _chrome.SyncCommandChecks();
    }
}
