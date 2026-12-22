// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Shell;
using RdlMapFile.Resources;
using Bitmap = Majorsilence.Forms.Drawing.Bitmap;
using Color = System.Drawing.Color;
using Ids = Majorsilence.Reporting.RdlMapFile.MapCommandIds;
using Size = System.Drawing.Size;

namespace Majorsilence.Reporting.RdlMapFile
{
    /// <summary>
    /// The map designer's chrome: the row with the map's tab, the ribbon with its File menu, and the
    /// status bar.
    /// </summary>
    internal sealed class MapChrome : ShellChrome
    {
        private const int DocumentRowHeight = 36;

        // what the zoom box offers, in percent, as it always has
        private static readonly int[] s_zoomLevels = { 800, 400, 200, 150, 125, 100, 80, 60, 40, 20 };

        private readonly TabControl _tabs;
        private readonly DesignXmlDraw _map;
        private readonly ShapeList _shapes;
        private Button undoButton;
        private Button saveButton;
        private ToolStripComboBox zoomBox;
        private ToolStripStatusLabel statusSelected;
        private ToolStripStatusLabel statusPlace;
        private ToolStripStatusLabel statusCounts;
        private ToolStripStatusLabel statusPointer;
        private ToolStripStatusLabel statusZoom;
        private bool _showingZoom;      // the zoom box is being given the canvas's zoom

        internal MapChrome(IShellHost host, TabControl tabs, DesignXmlDraw map, ShapeList shapes, IContainer components)
            : base(host, typeof(MapFile), components)
        {
            _tabs = tabs;
            _map = map;
            _shapes = shapes;
        }

        /// <summary>The bar at the bottom of the window.</summary>
        internal StatusStrip StatusBar { get; private set; }

        /// <summary>The box that names the zoom and takes another.</summary>
        internal ToolStripComboBox ZoomBox => zoomBox;

        /// <summary>What the status bar says, in its order.</summary>
        internal string[] StatusTexts => new[] { statusSelected, statusPlace, statusCounts, statusPointer, statusZoom }.Select(l => l.Text).ToArray();

        // ── Pictures and names ───────────────────────────────────────────────────

        private protected override Bitmap BuiltInIcon(string iconKey, int size, float scale, Color color) =>
            MapIcons.Render(iconKey, size, scale, color);

        private protected override string RowIconKey(Button button)
        {
            string key = base.RowIconKey(button);
            return key == Ids.ViewToggleTheme && IsDarkTheme() ? MapIcons.ThemeSwitchInDarkTheme : key;
        }

        private static readonly (string Command, Keys Keys)[] s_shortcuts =
        {
            (Ids.FileOpen, Keys.Control | Keys.O),
            (Ids.FileSave, Keys.Control | Keys.S),
            (Ids.EditUndo, Keys.Control | Keys.Z),
            (Ids.EditCut, Keys.Control | Keys.X),
            (Ids.EditCopy, Keys.Control | Keys.C),
            (Ids.EditPaste, Keys.Control | Keys.V),
        };

        private protected override IEnumerable<(string Command, Keys Keys)> Shortcuts => s_shortcuts;

        // ── Building ─────────────────────────────────────────────────────────────

        /// <summary>Builds the rows, which the window adds to its controls. The commands are registered first.</summary>
        internal void Build()
        {
            BuildDocumentRow();
            BuildRibbon();
            BuildStatusBar();
            ShowZoom();
            SyncViewCommands();
        }

        private void BuildDocumentRow()
        {
            documentRow = new Panel { Name = "documentRow", Dock = DockStyle.Top, Height = DocumentRowHeight };
            saveButton = QuickButton(Ids.FileSave);
            undoButton = QuickButton(Ids.EditUndo);
            newReportButton = QuickButton(Ids.FileNew, MapIcons.NewTab);
            themeButton = QuickButton(Ids.ViewToggleTheme);
            // the tip names what would be undone, which changes with every edit: looked up as the pointer arrives
            undoButton.MouseEnter += (sender, e) => _shellToolTip.SetToolTip(undoButton, UndoText() + " (" + ShortcutText(_commands[Ids.EditUndo]) + ")");
            foreach (Button button in new[] { newReportButton, saveButton, undoButton, themeButton })
                documentRow.Controls.Add(button);
            UseDocumentTabs(_tabs);
            documentRow.Controls.Add(_tabs);

            documentRow.SizeChanged += (sender, e) => LayoutDocumentRow();
            LayoutDocumentRow();
        }

        private protected override IEnumerable<Button> LeadingButtons => new[] { saveButton, undoButton };

        /// <summary>"Undo Move": what Undo would take back.</summary>
        internal string UndoText() => _map.CanUndo ? Caption(Ids.EditUndo) + " " + _map.UndoText : Caption(Ids.EditUndo);

        /// <summary>Shows the map's name on its tab, with a star while it has changes that are not saved.</summary>
        internal void ShowDocument(string name, string toolTip, bool modified)
        {
            string text = name + (modified ? "*" : "");
            if (_tabs.TabCount == 0)
                _tabs.TabPages.Add(new TabPage());
            TabPage tab = _tabs.TabPages[0];
            tab.ToolTipText = toolTip;
            if (tab.Text == text)
                return;
            tab.Text = text;
            PlaceNewReportButton();
        }

        private void BuildRibbon()
        {
            ribbon = new Ribbon { Name = "ribbon", Dock = DockStyle.Top, Height = RibbonHeight };

            BuildFileMenu();
            BuildTab("Ribbon.Tab.Home", BuildHomeTab);
            BuildTab("Ribbon.Tab.View", BuildViewTab);
            ribbon.SelectedTabPageIndexChanged += (sender, e) => SyncViewCommands();
        }

        private void BuildFileMenu()
        {
            ToolStripDropDownButton file = ribbon.ApplicationButton;
            file.Text = ShellText("Ribbon.File");
            file.Visible = true;        // a ribbon hides it until it is given something

            string[][] groups =
            {
                new[] { Ids.FileNew, Ids.FileOpen },
                new[] { Ids.FileSave, Ids.FileSaveAs },
                new[] { Ids.FileImport },
                new[] { Ids.HelpHelp, Ids.HelpSupport, Ids.HelpAbout },
                new[] { Ids.FileExit },
            };
            foreach (string[] group in groups)
            {
                if (file.DropDownItems.Count > 0)
                    file.DropDownItems.Add(new ToolStripSeparator());
                AddEntries(file, file, group);
            }
        }

        private void BuildHomeTab(RibbonTabPage page)
        {
            AddLarge(page.Groups.Add(ShellText("Ribbon.Group.File")),
                LargeButton(Ids.FileOpen), LargeButton(Ids.FileSave), LargeButton(Ids.FileImport));

            AddLarge(page.Groups.Add(ShellText("Ribbon.Group.Tools")),
                LargeButton(Ids.ToolSelect), LargeButton(Ids.ToolPolygon), LargeButton(Ids.ToolLine), LargeButton(Ids.ToolText));

            RibbonItemGroup edit = page.Groups.Add(ShellText("Ribbon.Group.Edit"));
            AddLarge(edit, LargeButton(Ids.EditPaste));
            RibbonItemStack editing = Stack(edit);
            AddRow(editing, SmallButton(Ids.EditCut), SmallButton(Ids.EditCopy));
            AddRow(editing, SmallButton(Ids.EditDelete), SmallButton(Ids.EditSelectAll));

            RibbonItemStack shapes = Stack(page.Groups.Add(ShellText("Ribbon.Group.Shapes")));
            AddRow(shapes, SmallButton(Ids.ShapesFindByKey), SizeMenu(MapIcons.ShrinkMenu, Ids.ShapesShrinkPrefix));
            AddRow(shapes, SmallButton(Ids.ShapesReducePoints), SizeMenu(MapIcons.GrowMenu, Ids.ShapesGrowPrefix));

            AddLarge(page.Groups.Add(ShellText("Ribbon.Group.Background")), LargeButton(Ids.BackgroundSetImage));

            RibbonItemGroup zoom = page.Groups.Add(ShellText("Ribbon.Group.Zoom"));
            AddLarge(zoom, LargeButton(Ids.ZoomFitMap));
            zoomBox = HostedCombo("zoomBox", 72, "Ribbon.ZoomBox.ToolTip", ZoomChosen);
            zoomBox.Items.AddRange(s_zoomLevels.Select(z => (object)(z + "%")).ToArray());
            // typed levels are taken with Enter, as well as on leaving the box
            zoomBox.KeyDown += (sender, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                    ZoomChosen(sender, e);
            };
            RibbonItemStack levels = Stack(zoom);
            AddRow(levels, SmallButton(Ids.ZoomOut, pictureOnly: true), zoomBox, SmallButton(Ids.ZoomIn, pictureOnly: true));
            AddRow(levels, SmallButton(Ids.ZoomActualSize));
        }

        private ToolStripDropDownButton SizeMenu(string textKey, string prefix) =>
            DropDownOf(textKey, Ids.SizeSteps.Select(percent => prefix + percent).ToArray());

        private void BuildViewTab(RibbonTabPage page)
        {
            AddLarge(page.Groups.Add(ShellText("Ribbon.Group.Show")), LargeButton(Ids.ViewShapesPanel), LargeButton(Ids.ViewPropertiesPanel));
        }

        private void BuildStatusBar()
        {
            StatusBar = new StatusStrip { Name = "statusStrip", Dock = DockStyle.Bottom, AutoSize = false, Height = StatusBarHeight };
            statusSelected = StatusLabel("statusSelected", 230);
            statusPlace = StatusLabel("statusPlace", 110);
            StatusBar.Items.Add(new ToolStripSeparator());
            statusCounts = StatusLabel("statusCounts", 270);
            StatusBar.Items.Add(new ToolStripStatusLabel { Name = "statusSpring", Spring = true });
            statusPointer = StatusLabel("statusPointer", 130);
            statusZoom = StatusLabel("statusZoom", 56);
        }

        // The strip gives a label the width it is told, whatever its text.
        private ToolStripStatusLabel StatusLabel(string name, int width)
        {
            var label = new ToolStripStatusLabel { Name = name, Size = new Size(width, 17) };
            StatusBar.Items.Add(label);
            return label;
        }

        // ── Zoom ─────────────────────────────────────────────────────────────────

        // A level was chosen in the box, or typed.
        private void ZoomChosen(object sender, EventArgs e)
        {
            if (_showingZoom || !int.TryParse(zoomBox.Text.Replace("%", ""), NumberStyles.Integer, CultureInfo.CurrentCulture, out int percent))
                return;
            _map.Zoom = percent > 1000 ? 8 : Math.Max(percent / 100f, .1f);
        }

        /// <summary>Goes to the next level the zoom box offers.</summary>
        internal void ZoomStep(bool closer)
        {
            int now = ZoomPercent();
            int next = closer ? s_zoomLevels.LastOrDefault(z => z > now) : s_zoomLevels.FirstOrDefault(z => z < now);
            if (next != 0)
                _map.Zoom = next / 100f;
        }

        private int ZoomPercent() => (int)Math.Round(_map.Zoom * 100, 0);

        /// <summary>Shows the canvas's zoom, which the wheel changes too.</summary>
        internal void ShowZoom()
        {
            string text = ZoomPercent() + "%";
            _showingZoom = true;        // it is rounded: the canvas must not take it back from the box
            try
            {
                zoomBox.Text = text;
            }
            finally
            {
                _showingZoom = false;
            }
            statusZoom.Text = text;
        }

        // ── Following the map ────────────────────────────────────────────────────

        private protected override void SyncShellState()
        {
            SyncDropDowns();
            if (StatusBar == null)
                return;     // still being built

            int selected = _map.SelectedList.Count;
            statusSelected.Text = selected == 0 ? ShellText("Panel.NothingSelected")
                : selected == 1 ? SelectedText()
                : string.Format(ShellText("Status.Selected"), selected);
            statusPlace.Text = selected == 1 ? PlaceText() : "";
            statusCounts.Text = string.Format(ShellText("Status.Counts"), _shapes.CountOf("Polygon"), _shapes.CountOf("Lines"), _shapes.CountOf("Text"));
            ShowPointer();
        }

        private string SelectedText()
        {
            (string title, string name) = ShapeNames.Titled(_map, _map.SelectedItem, _shapes.NumberOf(_map.SelectedItem));
            return (title + " " + name).Trim();
        }

        // How many points a polygon has, and where the shape starts.
        private string PlaceText()
        {
            System.Drawing.Point[] points = _map.PointsOf(_map.SelectedItem);
            if (points.Length == 0)
                return "";
            return _map.SelectedItem.Name == "Polygon"
                ? string.Format(ShellText("Status.Points"), points.Length)
                : string.Format(ShellText("Status.At"), points[0].X, points[0].Y);
        }

        /// <summary>Shows where the pointer is on the map.</summary>
        internal void ShowPointer()
        {
            System.Drawing.Point at = _map.PointerLocation;
            statusPointer.Text = string.Format(ShellText("Status.Pointer"), at.X, at.Y);
        }

        /// <summary>Draws the pictures again, in the theme's colours.</summary>
        internal void ApplyThemeColors() => ApplyShellIcons();
    }
}
