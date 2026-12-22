// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.RdlViewer.Icons;
using Majorsilence.Reporting.RdlViewer.Shell;
using Bitmap = Majorsilence.Forms.Drawing.Bitmap;
using Color = System.Drawing.Color;
using ViewerStrings = Majorsilence.Reporting.RdlViewer.Resources.Strings;
using Ids = Majorsilence.Reporting.RdlReader.ReaderCommandIds;
using Size = System.Drawing.Size;

namespace Majorsilence.Reporting.RdlReader
{
    /// <summary>
    /// The reader's chrome: the row of report tabs, and the ribbon with its File menu. The ribbon stands
    /// for the viewer's own toolbar, which the reader does not show.
    /// </summary>
    internal sealed class ReaderChrome : ShellChrome
    {
        private const int DocumentRowHeight = 36;

        private readonly Func<RdlViewer.RdlViewer> _viewer;
        private readonly Func<bool> _hasRecentFiles;
        private readonly TabControl _tabs;
        private ToolStripMenuItem recentFilesMenu;
        private ToolStripMenuItem aboutMenuItem;
        private ToolStripButton warningsButton;
        private ToolStripDropDownButton zoomMenu;
        private ToolStripLabel pageCount;
        private ViewerPageBox _pageBox;
        private TextBox pageBox;
        private int _warningsShown = -1;

        /// <param name="host">The reader's window.</param>
        /// <param name="tabs">The tabs of the open reports.</param>
        /// <param name="viewer">Gives the viewer of the active report; null when none is open.</param>
        /// <param name="hasRecentFiles">Whether there are recent files to list.</param>
        /// <param name="components">Where the chrome's tooltip is disposed of with the window.</param>
        internal ReaderChrome(IShellHost host, TabControl tabs, Func<RdlViewer.RdlViewer> viewer, Func<bool> hasRecentFiles, IContainer components)
            : base(host, typeof(RdlReader), components)
        {
            _tabs = tabs;
            _viewer = viewer;
            _hasRecentFiles = hasRecentFiles;
        }

        /// <summary>The File menu's list of recently opened reports.</summary>
        internal ToolStripMenuItem RecentFilesMenu => recentFilesMenu;

        /// <summary>File, About.</summary>
        internal ToolStripMenuItem AboutMenuItem => aboutMenuItem;

        /// <summary>The box of the current page.</summary>
        internal TextBox PageBox => pageBox;

        /// <summary>"of 12", beside <see cref="PageBox"/>.</summary>
        internal ToolStripLabel PageCount => pageCount;

        /// <summary>The drop-down that names the zoom and offers others.</summary>
        internal ToolStripDropDownButton ZoomMenu => zoomMenu;

        /// <summary>The "+" after the tabs.</summary>
        internal Button OpenTabButton => newReportButton;

        // ── Pictures and names ───────────────────────────────────────────────────

        private protected override Bitmap BuiltInIcon(string iconKey, int size, float scale, Color color)
        {
            if (iconKey == Ids.ViewWarnings && HasWarnings())
                color = ThemeColor(() => ChromeColors.Warning);
            // the entries of the zoom drop-down are the viewer's
            return ReaderIcons.Lucide.TryGetValue(iconKey, out string name)
                ? ViewerIcons.Set.Render(name, size, scale, color)
                : ViewerIcons.Render(iconKey, size, scale, color);
        }

        private protected override string RowIconKey(Button button)
        {
            string key = base.RowIconKey(button);
            return key == Ids.ViewToggleTheme && IsDarkTheme() ? ReaderIcons.ThemeSwitchInDarkTheme : key;
        }

        // An export entry is called what the save dialog calls its format.
        internal override string Caption(string commandId)
        {
            if (commandId.StartsWith(Ids.FileExportPrefix, StringComparison.Ordinal))
            {
                ViewerExport.Format format = ViewerExport.Formats().FirstOrDefault(f => Ids.FileExportPrefix + f.Id == commandId);
                if (format != null)
                    return format.Name;
            }
            return base.Caption(commandId);
        }

        private static readonly (string Command, Keys Keys)[] s_shortcuts =
        {
            (Ids.FileOpen, Keys.Control | Keys.O),
            (Ids.FileClose, Keys.Control | Keys.W),
            (Ids.FileSaveAs, Keys.Control | Keys.S),
            (Ids.FilePrint, Keys.Control | Keys.P),
            (Ids.FileExit, Keys.Control | Keys.Q),
            (Ids.EditCopy, Keys.Control | Keys.C),
            (Ids.EditFind, Keys.Control | Keys.F),
            (Ids.WindowCloseAll, Keys.Control | Keys.Shift | Keys.W),
        };

        private protected override IEnumerable<(string Command, Keys Keys)> Shortcuts => s_shortcuts;

        // ── Building ─────────────────────────────────────────────────────────────

        /// <summary>Builds the document row and the ribbon, which the window adds to its controls. The commands are registered first.</summary>
        internal void Build()
        {
            BuildDocumentRow();
            BuildRibbon();
            SyncViewCommands();
        }

        private void BuildDocumentRow()
        {
            documentRow = new Panel { Name = "documentRow", Dock = DockStyle.Top, Height = DocumentRowHeight };
            newReportButton = QuickButton(Ids.FileOpen, ReaderIcons.OpenTab);
            themeButton = QuickButton(Ids.ViewToggleTheme);
            documentRow.Controls.Add(newReportButton);
            documentRow.Controls.Add(themeButton);
            UseDocumentTabs(_tabs);
            documentRow.Controls.Add(_tabs);

            documentRow.SizeChanged += (sender, e) => LayoutDocumentRow();
            LayoutDocumentRow();
        }

        private void BuildRibbon()
        {
            ribbon = new Ribbon { Name = "ribbon", Dock = DockStyle.Top, Height = RibbonHeight };

            BuildFileMenu();
            BuildTab("Ribbon.Tab.Home", BuildHomeTab);
            BuildTab("Ribbon.Tab.View", BuildViewTab);
            ribbon.SelectedTabPageIndexChanged += (sender, e) => SyncViewCommands();
        }

        private string[] ExportCommands() => _commands.Select(c => c.Id).Where(id => id.StartsWith(Ids.FileExportPrefix, StringComparison.Ordinal)).ToArray();

        private void BuildFileMenu()
        {
            ToolStripDropDownButton file = ribbon.ApplicationButton;
            file.Text = ShellText("Ribbon.File");
            file.Visible = true;        // a ribbon hides it until it is given something

            ToolStripMenuItem export = SubMenu(ReaderIcons.ExportMenu, file, ExportCommands());
            recentFilesMenu = new ToolStripMenuItem(ShellText(ReaderIcons.RecentFilesMenu)) { Name = ReaderIcons.RecentFilesMenu };
            UseIcon(recentFilesMenu, recentFilesMenu.Name);
            aboutMenuItem = MenuEntry(Ids.HelpAbout, file);

            var groups = new[]
            {
                Entries(file, Ids.FileOpen, Ids.FileClose, Ids.WindowCloseAll),
                Entries(file, Ids.FileSaveAs).Append(export).Concat(Entries(file, Ids.FilePrint)),
                new ToolStripItem[] { recentFilesMenu },
                new ToolStripItem[] { aboutMenuItem },
                Entries(file, Ids.FileExit),
            };
            foreach (IEnumerable<ToolStripItem> group in groups)
            {
                if (file.DropDownItems.Count > 0)
                    file.DropDownItems.Add(new ToolStripSeparator());
                foreach (ToolStripItem item in group)
                    file.DropDownItems.Add(item);
            }

            file.DropDownOpening += (sender, e) =>
            {
                export.Enabled = _commands[Ids.FileSaveAs].CanExecute;
                recentFilesMenu.Enabled = _hasRecentFiles();
            };
        }

        private void BuildHomeTab(RibbonTabPage page)
        {
            RibbonItemGroup file = page.Groups.Add(ShellText("Ribbon.Group.File"));
            ToolStripDropDownButton export = DropDown(ReaderIcons.ExportMenu, Ids.FileSaveAs, LargeIconSize);
            AddEntries(export, export, ExportCommands());
            AddLarge(file, LargeButton(Ids.FileOpen), export, LargeButton(Ids.FilePrint));

            RibbonItemGroup pages = page.Groups.Add(ShellText("Ribbon.Group.Pages"));
            pageBox = new TextBox { Name = "pageBox" };
            _pageBox = new ViewerPageBox(pageBox, _viewer);
            pageCount = new ToolStripLabel(string.Format(ViewerStrings.Viewer_OfPages, 9999)) { Name = "pageCount" };     // sized for as many
            RibbonItemStack turn = Stack(pages);
            AddRow(turn, Hosted(pageBox, 46, "Ribbon.PageBox.ToolTip"), pageCount);
            AddRow(turn, SmallButton(Ids.PageFirst, pictureOnly: true), SmallButton(Ids.PagePrevious, pictureOnly: true),
                SmallButton(Ids.PageNext, pictureOnly: true), SmallButton(Ids.PageLast, pictureOnly: true));

            RibbonItemGroup zoom = page.Groups.Add(ShellText("Ribbon.Group.Zoom"));
            AddLarge(zoom, LargeButton(Ids.ZoomFitPage), LargeButton(Ids.ZoomFitWidth));
            zoomMenu = DropDown("Ribbon.Menu.Zoom", Ids.ZoomActualSize);
            zoomMenu.DisplayStyle = ToolStripItemDisplayStyle.Text;
            ViewerZoomMenu.Fill(zoomMenu, _viewer, (item, key) => UseIcon(item, key));
            RibbonItemStack levels = Stack(zoom);
            AddRow(levels, SmallButton(Ids.ZoomOut, pictureOnly: true), zoomMenu, SmallButton(Ids.ZoomIn, pictureOnly: true));
            AddRow(levels, SmallButton(Ids.ZoomActualSize));

            RibbonItemGroup find = page.Groups.Add(ShellText("Ribbon.Group.Find"));
            AddLarge(find, LargeButton(Ids.EditFind), LargeButton(Ids.EditSelectTool));
            AddRow(Stack(find), SmallButton(Ids.EditCopy));

            RibbonItemGroup show = page.Groups.Add(ShellText("Ribbon.Group.Show"));
            AddLarge(show, LargeButton(Ids.ViewDocumentMap), LargeButton(Ids.ViewThumbnails), LargeButton(Ids.ViewParameters));

            warningsButton = LargeButton(Ids.ViewWarnings);
            AddLarge(page.Groups.Add(ShellText("Ribbon.Group.Report")), warningsButton);
        }

        private void BuildViewTab(RibbonTabPage page)
        {
            RibbonItemStack layout = Stack(page.Groups.Add(ShellText("Ribbon.Group.PageLayout")));
            AddRow(layout, SmallButton(Ids.LayoutSinglePage), SmallButton(Ids.LayoutContinuous));
            AddRow(layout, SmallButton(Ids.LayoutFacing), SmallButton(Ids.LayoutContinuousFacing));

            AddRow(Stack(page.Groups.Add(ShellText("Ribbon.Group.Zoom"))), SmallButton(Ids.ZoomTo));

            AddLarge(page.Groups.Add(ShellText("Ribbon.Group.Window")), LargeButton(Ids.FileClose), LargeButton(Ids.WindowCloseAll));
        }

        // ── Following the active report ──────────────────────────────────────────

        private bool HasWarnings() => _viewer()?.Messages.Count > 0;

        private protected override void SyncShellState()
        {
            SyncDropDowns();
            if (_pageBox == null || warningsButton == null)
                return;     // still being built

            RdlViewer.RdlViewer viewer = _viewer();
            bool pages = viewer != null && viewer.State == ViewerState.Report;
            pageBox.Enabled = pages;
            _pageBox.ShowPage();
            pageCount.Text = _pageBox.OfPages;
            zoomMenu.Text = pages ? viewer.ZoomText() : ShellText("Ribbon.Menu.Zoom");
            zoomMenu.AutoSize = false;
            zoomMenu.Size = new Size(84, 22);       // whatever the zoom: the ribbon does not shift as it changes

            int warnings = viewer?.Messages.Count ?? 0;
            if (warnings == _warningsShown)
                return;
            _warningsShown = warnings;
            warningsButton.Text = warnings > 0 ? viewer.WarningsText() : Caption(Ids.ViewWarnings);
            ApplyThemeColors();
        }

        /// <summary>Draws the pictures again, and gives what has colours of its own those of the theme.</summary>
        internal void ApplyThemeColors()
        {
            ApplyShellIcons();
            if (warningsButton == null)
                return;
            if (HasWarnings())
                warningsButton.ForeColor = ThemeColor(() => ChromeColors.Warning);
            else
                warningsButton.ForeColor = Color.Empty;     // an item without a colour takes the ribbon's
            using (Scope()?.Enter())
                RdlViewer.RdlViewer.ApplyFieldColors(pageBox);
        }
    }
}
