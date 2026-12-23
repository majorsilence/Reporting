// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlDesign.Commands;
using Majorsilence.Reporting.RdlViewer.Shell;
using Ids = Majorsilence.Reporting.RdlDesign.Commands.DesignerCommandIds;

namespace Majorsilence.Reporting.RdlDesign
{
    // The control's chrome: the same ribbon shell as the designer window's (DesignerChrome), with
    // the commands a control of one report can run, inside a host application's form.
    public partial class RdlUserControl
    {
        // The row above the ribbon holds a few buttons and no tabs, so it is a little lower than the window's.
        private const int DocumentRowHeight = 30;

        private readonly DesignerChrome _chrome;

        private bool _showFileButton = true;
        private bool _showThemeSwitch;

        /// <summary>
        /// Whether the ribbon has its File button (New, Open, Save, Save As, Print, Export) and the
        /// row above it its Save button. True by default. A host that keeps its own file handling
        /// hides them; the control then leaves the File shortcuts (Ctrl+N, Ctrl+O, Ctrl+S, Ctrl+P)
        /// to the host's form.
        /// </summary>
        [DefaultValue(true)]
        [Category("Appearance")]
        public bool ShowFileButton
        {
            get { return _showFileButton; }
            set
            {
                _showFileButton = value;
                _chrome.Ribbon.ApplicationButton.Visible = value && _chrome.Ribbon.ApplicationButton.DropDownItems.Count > 0;
                if (_chrome.QuickSaveButton != null)
                    _chrome.QuickSaveButton.Visible = value;
                _chrome.LayoutDocumentRow();
            }
        }

        /// <summary>
        /// Whether the row above the ribbon has the light/dark switch. False by default: the theme is
        /// usually the host application's to choose (see <see cref="UseTheme"/>). The switch changes
        /// this control's theme only, and the choice is not saved.
        /// </summary>
        [DefaultValue(false)]
        [Category("Appearance")]
        public bool ShowThemeSwitch
        {
            get { return _showThemeSwitch; }
            set
            {
                _showThemeSwitch = value;
                if (_chrome.ThemeButton != null)
                    _chrome.ThemeButton.Visible = value;
                _chrome.LayoutDocumentRow();
            }
        }

        // ── Commands ─────────────────────────────────────────────────────────────

        private ShellCommand Add(string id, Action execute, Func<bool> canExecute = null) =>
            _chrome.Add(id, execute, canExecute);

        private ShellCommand AddAsync(string id, Func<Task> execute, Func<bool> canExecute = null) =>
            _chrome.AddAsync(id, execute, canExecute);

        private void AddExport(string id, OutputPresentationType type)
        {
            AddAsync(id, () => ExportAsync(type), _chrome.InPreview);
        }

        // What the control can do. Closing the report, the list of recent files, Options, the
        // desktop server, Validate RDL and Help are the designer window's, and are not here: the
        // ribbon shell leaves out what has no command.
        private void RegisterCommands()
        {
            // File
            AddAsync(Ids.FileNew, NewReportAsync);
            AddAsync(Ids.FileOpen, OpenReportWithDialogAsync);
            AddAsync(Ids.FileSave, SaveReportAsync);
            AddAsync(Ids.FileSaveAs, SaveReportAsAsync);
            AddAsync(Ids.FilePrint, PrintReportAsync, _chrome.InPreview);
            AddExport(Ids.FileExportPdf, OutputPresentationType.PDF);
            AddExport(Ids.FileExportPdfOldStyle, OutputPresentationType.PDFOldStyle);
            AddExport(Ids.FileExportTif, OutputPresentationType.TIF);
            AddExport(Ids.FileExportSvg, OutputPresentationType.SVG);
            AddExport(Ids.FileExportCsv, OutputPresentationType.CSV);
            AddExport(Ids.FileExportExcel, OutputPresentationType.ExcelTableOnly);
            AddExport(Ids.FileExportExcel2007, OutputPresentationType.Excel2007);
            AddExport(Ids.FileExportWord, OutputPresentationType.Word);
            AddExport(Ids.FileExportRtf, OutputPresentationType.RTF);
            AddExport(Ids.FileExportPptx, OutputPresentationType.PPTX);
            AddExport(Ids.FileExportXml, OutputPresentationType.XML);
            AddExport(Ids.FileExportHtml, OutputPresentationType.HTML);
            AddExport(Ids.FileExportMhtml, OutputPresentationType.MHTML);

            // Edit, the views, Insert, Format, Data: the same as the designer window's
            _chrome.RegisterEditingCommands();

            // the light/dark switch changes this control's theme, not the host application's
            Add(Ids.ViewToggleTheme, ToggleTheme);

            _chrome.AssignShortcuts();
        }

        private void ToggleTheme()
        {
            UseTheme(_chrome.IsDarkTheme() ? DesignerChrome.LightThemeName : DesignerChrome.DarkThemeName);
        }

        private void BuildShell()
        {
            _chrome.Build(null);

            // Docked controls are laid out from the last one added to the first: the report fills
            // what the rows leave, the status bar is at the bottom and the row added last is the top one.
            Controls.Add(_chrome.StatusBar);
            Controls.Add(_chrome.ExpressionRow);
            Controls.Add(_chrome.Ribbon);
            Controls.Add(_chrome.DocumentRow);

            ShowThemeSwitch = _showThemeSwitch;
        }

        // A report was loaded into the control: the ribbon and status bar show its state.
        private void ReportLoaded()
        {
            _chrome?.DesignTabChanged();
            _chrome?.SelectionChanged();
        }

        // ── Keys ─────────────────────────────────────────────────────────────────

        /// <summary>
        /// Runs the command a shortcut belongs to, while the keyboard is somewhere in the control.
        /// </summary>
        /// <remarks>
        /// Keys reach this only when the focus is inside the control, so a key pressed elsewhere on
        /// the host's form is the form's. A shortcut whose command cannot run right now, or one the
        /// control has given up (the File keys, with <see cref="ShowFileButton"/> off), goes on to
        /// the host's form and its menus, as any key the control does not use.
        /// </remarks>
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_chrome.ProcessShortcut(keyData, TakesShortcut, out bool handled) && handled)
                return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private bool TakesShortcut(ShellCommand command) =>
            _showFileButton || !command.Id.StartsWith("File.", StringComparison.Ordinal);

        // ── What the ribbon shell asks of the control ────────────────────────────

        // Kept apart from the control's own members, so none of them becomes part of its public surface.
        private sealed class ChromeHost : IDesignerChromeHost
        {
            private readonly RdlUserControl _control;

            public ChromeHost(RdlUserControl control)
            {
                _control = control;
            }

            public IWin32Window DialogOwner => _control;

            public Form OwnerForm => _control.FindForm();

            // the control's own theme (UseTheme), else the nearest ancestor's, else its form's
            public ThemeScope PaintScope
            {
                get
                {
                    for (Control c = _control; c != null; c = c.Parent)
                    {
                        if (c.ThemeScope != null)
                            return c.ThemeScope;
                    }
                    return _control.FindForm()?.ThemeScope;
                }
            }

            public float DisplayScale => _control.LogicalToDeviceUnits(1000) / 1000f;

            public bool IsShowing => _control.Visible;

            // Until a report is loaded the editor has no report to work on (no undo history, no
            // design surface): the ribbon then behaves as the window's does with no report open.
            public RdlEditPreview ActiveEditor =>
                _control.rdlEditPreview1.ReportDocument == null ? null : _control.rdlEditPreview1;

            public IEnumerable<RdlEditPreview> OpenEditors =>
                ActiveEditor == null ? Array.Empty<RdlEditPreview>() : new[] { _control.rdlEditPreview1 };

            public IDesignerIconProvider IconProvider => _control._IconProvider;

            public PropertyCtl PropertiesPanel => _control.mainProperties;

            public bool PropertiesShown => _control._ShowProperties;

            public void ShowProperties(bool show) => _control.ShowProperties(show);

            public Task ShowDataSourcesDialogAsync() => _control.ShowDataSourcesDialogAsync();

            public Task ShowDataSetDialogAsync(string name) => _control.ShowDataSetDialogAsync(name);

            public void MarkModified() => _control.Modified = true;
        }
    }
}
