// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlDesign.Commands;
using Majorsilence.Reporting.RdlDesign.Icons;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.RdlViewer.Shell;
using Bitmap = Majorsilence.Forms.Drawing.Bitmap;
using Color = System.Drawing.Color;
using Image = Majorsilence.Forms.Drawing.Image;
using Rectangle = System.Drawing.Rectangle;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// The chrome of a designer, top to bottom: the document row (Save, Undo, Redo, the tabs of the
    /// open reports and "+" where there are tabs, the light/dark switch), the ribbon (File, Home,
    /// Insert, Layout, Data, View), the expression row, and at the bottom the status bar. Built once,
    /// here, for both the designer window (<see cref="RdlDesigner"/>) and the embeddable designer
    /// control (<see cref="RdlUserControl"/>), so the two show the same items, bound to the same
    /// commands, enabled and checked by the same rules.
    /// </summary>
    /// <remarks>
    /// Each designer registers the commands it can run in <see cref="ShellChrome.Commands"/> (the ones that act on
    /// the report being worked on are registered here, by <see cref="RegisterEditingCommands"/>), then
    /// has the chrome built. An item whose command is not registered is left out, and a group of the
    /// ribbon left with nothing in it goes too: that is how the embeddable control, which cannot close
    /// a report or start the desktop server, shows the same ribbon less those items.
    /// </remarks>
    internal sealed partial class DesignerChrome : ShellChrome
    {
        private readonly IDesignerChromeHost _host;
        private readonly DesignerChromeOptions _options;

        /// <param name="host">The window or control the chrome is part of, and what it acts on.</param>
        /// <param name="options">Which of the parts only one designer has this one has.</param>
        /// <param name="components">Where the chrome's tooltip is disposed of with the owner.</param>
        internal DesignerChrome(IDesignerChromeHost host, DesignerChromeOptions options, System.ComponentModel.IContainer components)
            : base(host, typeof(RdlDesigner), components)       // the shell's text is RdlDesigner.resx's, for both designers
        {
            _host = host;
            _options = options ?? new DesignerChromeOptions();
        }

        /// <summary>What a command is called on the ribbon and in the menus.</summary>
        internal override string Caption(string commandId)
        {
            // a custom report item is called what the engine's configuration calls its type
            if (commandId.StartsWith(DesignerCommandIds.InsertCustomPrefix, StringComparison.Ordinal))
                return commandId.Substring(DesignerCommandIds.InsertCustomPrefix.Length);

            return base.Caption(commandId);
        }

        /// <summary>
        /// Gives the expression box the theme's field colours under a dark theme. In this designer a
        /// text box is drawn white whatever the theme, which under a dark theme leaves the theme's light
        /// text on it; under a light theme it is left to the toolkit, like every other text box. (The
        /// font, size and zoom boxes cannot be helped the same way: the part of a combo box that is
        /// typed in does not take the colours the combo box is given.)
        /// </summary>
        internal void ApplyFieldColors()
        {
            if (ctlEditTextbox == null)
                return;
            if (IsDarkTheme())
            {
                ctlEditTextbox.BackColor = ThemeColor(() => Theme.ControlLowColor);
                ctlEditTextbox.ForeColor = ThemeColor(() => Theme.ForegroundColor);
            }
            else
            {
                ctlEditTextbox.ResetBackColor();
                ctlEditTextbox.ResetForeColor();    // not Color.Empty, which writes in a transparent ink
            }
        }

        // ── Icons ───────────────────────────────────────────────────────────────

        // What the host's icon provider gave for each name it was asked; null for none. Asked once
        // per name, not again for every theme change.
        private readonly Dictionary<string, Image> _hostIcons = new Dictionary<string, Image>(StringComparer.Ordinal);

        private protected override Bitmap BuiltInIcon(string iconKey, int size, float scale, Color color) =>
            LucideIcons.Render(DesignerIcons.LucideName(iconKey), size, scale, color);

        // What the host's provider gives for an icon key, by the names it is asked in turn; null to
        // keep the built-in picture.
        private protected override Image HostIcon(string iconKey)
        {
            IDesignerIconProvider provider = _host.IconProvider;
            if (provider == null)
                return null;

            foreach (string name in DesignerIcons.ProviderNames(iconKey))
            {
                if (!_hostIcons.TryGetValue(name, out Image image))
                    _hostIcons[name] = image = provider.GetIcon(name);
                if (image != null)
                    return image;
            }
            return null;
        }

        /// <summary>
        /// Has the icon provider just set replace the built-in icons it names; with none, the
        /// built-in ones come back.
        /// </summary>
        internal void ApplyIconProvider()
        {
            _hostIcons.Clear();
            ApplyShellIcons();
        }

        // The light/dark switch shows the theme it changes to: a moon in a light theme, a sun in a dark one.
        private protected override string RowIconKey(Button button)
        {
            string key = base.RowIconKey(button);
            return key == DesignerCommandIds.ViewToggleTheme && IsDarkTheme() ? DesignerIcons.ThemeSwitchInDarkTheme : key;
        }

        // The keys the menus used to carry. They are the commands' now: the ribbon's buttons have no
        // shortcut of their own, so the designer maps a key to its command itself (ProcessShortcut).
        // A command a designer did not register has no key there.
        private static readonly (string Command, Keys Keys)[] s_shortcuts =
        {
            (DesignerCommandIds.FileNew, Keys.Control | Keys.N),
            (DesignerCommandIds.FileOpen, Keys.Control | Keys.O),
            (DesignerCommandIds.FileClose, Keys.Control | Keys.W),
            (DesignerCommandIds.FileSave, Keys.Control | Keys.S),
            (DesignerCommandIds.FilePrint, Keys.Control | Keys.P),
            (DesignerCommandIds.FileExit, Keys.Control | Keys.Q),
            (DesignerCommandIds.EditUndo, Keys.Control | Keys.Z),
            (DesignerCommandIds.EditRedo, Keys.Control | Keys.Y),
            (DesignerCommandIds.EditCut, Keys.Control | Keys.X),
            (DesignerCommandIds.EditCopy, Keys.Control | Keys.C),
            (DesignerCommandIds.EditPaste, Keys.Control | Keys.V),
            (DesignerCommandIds.EditDelete, Keys.Control | Keys.Delete),
            (DesignerCommandIds.EditSelectAll, Keys.Control | Keys.A),
            (DesignerCommandIds.EditFind, Keys.Control | Keys.F),
            (DesignerCommandIds.EditFindNext, Keys.Control | Keys.F3),
            (DesignerCommandIds.EditReplace, Keys.Control | Keys.H),
            (DesignerCommandIds.EditGoTo, Keys.Control | Keys.G),
            (DesignerCommandIds.ViewDesigner, Keys.F7),
            (DesignerCommandIds.ViewRdlText, Keys.Shift | Keys.F7),
            (DesignerCommandIds.ViewPreview, Keys.F5),
            (DesignerCommandIds.ViewShowReportInBrowser, Keys.F6),
            (DesignerCommandIds.ViewPropertiesWindow, Keys.F4),
            (DesignerCommandIds.WindowCloseAll, Keys.Control | Keys.Shift | Keys.W),
        };

        private protected override IEnumerable<(string Command, Keys Keys)> Shortcuts => s_shortcuts;

        private protected override void SyncShellState() => SyncRibbonState();
    }
}
