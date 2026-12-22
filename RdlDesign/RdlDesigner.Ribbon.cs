// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer;
using Ids = Majorsilence.Reporting.RdlDesign.Commands.DesignerCommandIds;

namespace Majorsilence.Reporting.RdlDesign
{
    // The chrome of the designer window is the ribbon shell (DesignerChrome), with the parts only a
    // window of many reports has: the tabs of the open reports with "+" after them, Recent Files,
    // and the menu of a report's tab. What is here is what the window adds to it and how it places it.
    public partial class RdlDesigner
    {
        /// <summary>The theme the light/dark switch changes to from a dark one.</summary>
        internal const string LightThemeName = DesignerChrome.LightThemeName;

        /// <summary>The theme the light/dark switch changes to from a light one.</summary>
        internal const string DarkThemeName = DesignerChrome.DarkThemeName;

        // The logical sizes of the pictures: a large ribbon item's, and everything else's.
        internal const int LargeIconSize = DesignerChrome.LargeIconSize;
        internal const int SmallIconSize = DesignerChrome.SmallIconSize;

        // The properties panel's width. The window used to scale its 240px by the designer font
        // (to about 300 with the application's font); the ribbon's metrics must not be scaled that
        // way, so the window no longer is and the panel gets that width outright.
        private const int PropertiesPanelWidth = PanelPalette.PanelWidth;

        private void BuildShell()
        {
            _chrome.Build(statusStrip1);
            BuildTabContextMenu();

            // Docked controls are laid out from the last one added to the first, so the row added
            // last is the top one.
            Controls.Add(_chrome.ExpressionRow);
            Controls.Add(_chrome.Ribbon);
            Controls.Add(_chrome.DocumentRow);
        }

        // The pictures are drawn in the theme's text colour, at the display's scale, or as the host's
        // provider gives them: each change of those draws them again.
        private void ApplyShellIcons() => _chrome.ApplyShellIcons();

        private void ApplyFieldColors() => _chrome.ApplyFieldColors();

        private void ApplyIconProvider() => _chrome.ApplyIconProvider();

        // "+" follows the last tab: a tab added, closed or renamed moves it.
        private void PlaceNewReportButton() => _chrome.PlaceNewReportButton();

        /// <summary>
        /// Lists the recently opened reports under File, Recent Files; choosing one opens it.
        /// </summary>
        internal void RecentFilesMenu()
        {
            ToolStripMenuItem recentFilesMenu = _chrome?.RecentFilesMenu;
            if (recentFilesMenu == null)
                return;

            recentFilesMenu.DropDownItems.Clear();
            int number = 1;
            foreach (string file in _RecentFiles.Values)
            {
                var entry = new ToolStripMenuItem(string.Format("{0} {1}", number++, file)) { Tag = file };
                entry.Click += menuRecentItem_Click;
                recentFilesMenu.DropDownItems.Add(entry);
            }
        }

        private async void menuRecentItem_Click(object sender, EventArgs e)
        {
            if (sender is ToolStripMenuItem entry && entry.Tag is string file)
                await OpenDocumentAsync(new Uri(file), null, true);
        }

        /// <summary>
        /// Puts the custom report items of the engine's configuration under Insert. Safe to call
        /// again; the entries of an earlier call are replaced.
        /// </summary>
        private void BuildCustomItemsInsertMenu() => _chrome.BuildCustomItemsInsertMenu();

        /// <summary>
        /// Switches the designer between <see cref="LightThemeName"/> and <see cref="DarkThemeName"/>
        /// and saves the choice where Options, Appearance keeps the theme, so it is the one the
        /// designer starts with next time.
        /// </summary>
        internal void ToggleTheme()
        {
            string theme = ChromeColors.IsDarkTheme ? LightThemeName : DarkThemeName;
            DialogToolOptions.ApplyAndSaveTheme(theme, "");
        }

        /// <summary>
        /// Sets the measurement units of the rulers and the status bar, and saves the choice where
        /// Options keeps it, so that the dialog and the status bar agree.
        /// </summary>
        internal void SetMeasureUnits(string units) => _chrome.SetMeasureUnits(units);

        /// <summary>
        /// Notes what a Validate RDL run found on the active report; the status bar shows the count
        /// until another report becomes the active one.
        /// </summary>
        internal void NoteValidationResult(int problems) => _chrome.NoteValidationResult(problems);

        private void ClearValidationResult() => _chrome.ClearValidationResult();

        // ── The document tab's context menu ──────────────────────────────────────

        private void BuildTabContextMenu()
        {
            // always enabled: the menu only opens on the tab of the active report
            _chrome.WithCommand(MenuTBClose, Ids.FileClose, DesignerChrome.CommandRefresh.Never).Name = "MenuTBClose";
            _chrome.WithCommand(MenuTBSave, Ids.FileSave, DesignerChrome.CommandRefresh.Never).Name = "MenuTBSave";
            _chrome.WithCommand(MenuTBCloseAllButThis, Ids.WindowCloseAllButCurrent, DesignerChrome.CommandRefresh.Never).Name = "MenuTBCloseAllButThis";
        }
    }
}
