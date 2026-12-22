// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Shell;
using RdlMapFile.Resources;
using Ids = Majorsilence.Reporting.RdlMapFile.MapCommandIds;
using ToolMode = Majorsilence.Reporting.RdlMapFile.DesignXmlDraw.ToolMode;

namespace Majorsilence.Reporting.RdlMapFile
{
    // What the map designer can do. The ribbon, the File menu and the keys all run these.
    public partial class MapFile : IShellHost
    {
        private const string HelpUrl = "https://github.com/majorsilence/Reporting/discussions";

        private readonly MapChrome _chrome;

        /// <summary>The document row, the ribbon, the status bar and the commands behind them.</summary>
        internal MapChrome Chrome => _chrome;

        /// <summary>The list of the map's shapes.</summary>
        internal ShapeList Shapes => _shapes;

        /// <summary>Opens a web page; a test puts its own in place of the browser.</summary>
        // .NET only opens an address through the shell when asked to
        internal static Action<string> OpenUrl { get; set; } = url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

        ThemeScope IShellHost.PaintScope => ThemeScope;

        float IShellHost.DisplayScale => LogicalToDeviceUnits(1000) / 1000f;

        bool IShellHost.IsShowing => Visible;

        private bool HasSelection() => map.SelectedItem != null;

        private void RegisterCommands()
        {
            void Add(string id, Action execute, Func<bool> canExecute = null, Func<bool> isChecked = null) =>
                _chrome.Commands.Add(new ShellCommand(id, execute, canExecute, isChecked));
            void AddAsync(string id, Func<Task> execute) => _chrome.Commands.Add(new ShellCommand(id, execute));

            AddAsync(Ids.FileNew, NewAsync);
            AddAsync(Ids.FileOpen, OpenAsync);
            AddAsync(Ids.FileSave, SaveAsync);
            AddAsync(Ids.FileSaveAs, SaveAsNewFileAsync);
            Add(Ids.FileImport, Import);
            Add(Ids.FileExit, Close);           // asks about changes as closing the window does

            Add(Ids.EditUndo, () => map.Undo(), () => map.CanUndo);
            Add(Ids.EditCut, () => { map.Copy(); map.DeleteSelected(); }, HasSelection);
            Add(Ids.EditCopy, () => map.Copy(), HasSelection);
            Add(Ids.EditPaste, () => map.Paste(new Point(0, 0)));
            Add(Ids.EditDelete, () => map.DeleteSelected(), HasSelection);
            Add(Ids.EditSelectAll, () => map.SelectAll(), () => !map.IsEmpty);

            void AddTool(string id, ToolMode tool) => Add(id, () => map.Tool = tool, null, () => map.Tool == tool);
            AddTool(Ids.ToolSelect, ToolMode.Selection);
            AddTool(Ids.ToolPolygon, ToolMode.InsertPolygon);
            AddTool(Ids.ToolLine, ToolMode.InsertLine);
            AddTool(Ids.ToolText, ToolMode.InsertText);

            Add(Ids.ShapesFindByKey, FindByKey);
            Add(Ids.ShapesReducePoints, ReducePoints, HasSelection);
            foreach (int percent in Ids.SizeSteps)
            {
                Add(Ids.ShapesShrinkPrefix + percent, () => map.SizeSelected((100f - percent) / 100f), HasSelection);
                Add(Ids.ShapesGrowPrefix + percent, () => map.SizeSelected((100f + percent) / 100f), HasSelection);
            }
            Add(Ids.BackgroundSetImage, ChooseBackgroundImage);

            Add(Ids.ZoomFitMap, () => map.FitMap(), () => !map.IsEmpty);
            Add(Ids.ZoomOut, () => _chrome.ZoomStep(closer: false));
            Add(Ids.ZoomIn, () => _chrome.ZoomStep(closer: true));
            Add(Ids.ZoomActualSize, () => map.Zoom = 1);

            Add(Ids.ViewShapesPanel, () => Toggle(_shapesPanel, _shapesSplitter), null, () => _shapesPanel.Visible);
            Add(Ids.ViewPropertiesPanel, () => Toggle(_propertiesPanel, _propertiesSplitter), null, () => _propertiesPanel.Visible);
            Add(Ids.ViewToggleTheme, ToggleTheme);

            Add(Ids.HelpHelp, () => OpenLink(HelpUrl, Strings.MapFile_helpHelpToolStripMenuItem_Click_Help_URL_Invalid));
            Add(Ids.HelpSupport, () => OpenLink(HelpUrl, Strings.MapFile_supportToolStripMenuItem_Click_Support_URL_Invalid));
            Add(Ids.HelpAbout, () =>
            {
                using var about = new DialogAbout();
                about.ShowDialog();
            });

            _chrome.AssignShortcuts();
        }

        private static void Toggle(Control panel, Control splitter) => splitter.Visible = panel.Visible = !panel.Visible;

        // Keys go to the commands from here only: the menu shows them but carries none of its own.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_chrome.ProcessShortcut(keyData, TakesShortcut, out bool handled) && handled)
                return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // In a text box (a property's, the zoom's) the editing keys edit its text.
        private bool TakesShortcut(ShellCommand command) =>
            command.Id is not (Ids.EditUndo or Ids.EditCut or Ids.EditCopy or Ids.EditPaste) || !IsTyping();

        // The box inside an editable combo is no child of it that can be seen; it is only the active control.
        private bool IsTyping() => ActiveControl is TextBoxBase || _chrome.ZoomBox.ComboBox.Focused || HasFocusedTextBox(Controls.OfType<Control>());

        // Looked for at every depth: Form.GetFocusedControl knows only the controls directly on the window.
        private static bool HasFocusedTextBox(IEnumerable<Control> controls) =>
            controls.Any(c => (c is TextBoxBase && c.Focused) || HasFocusedTextBox(c.Controls.OfType<Control>()));

        /// <summary>Switches between the light and the dark theme, and keeps the choice for the next run.</summary>
        internal void ToggleTheme()
        {
            _state.Theme = _chrome.IsDarkTheme() ? ShellChrome.LightThemeName : ShellChrome.DarkThemeName;
            ThemeApplier.Apply(ThemeScope, _state.Theme, null);
            _state.Save();
        }
    }
}
