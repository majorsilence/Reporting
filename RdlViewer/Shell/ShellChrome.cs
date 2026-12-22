// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Bitmap = Majorsilence.Forms.Drawing.Bitmap;
using Color = System.Drawing.Color;
using Image = Majorsilence.Forms.Drawing.Image;
using Rectangle = System.Drawing.Rectangle;

namespace Majorsilence.Reporting.RdlViewer.Shell
{
    /// <summary>
    /// What the ribbon shells of the report designer and the report reader have in common: commands
    /// bound to ribbon items, menu entries and buttons, the one path from a key to a command, the text
    /// and pictures of the items, the document row's tabs and buttons, and the pieces a ribbon is built
    /// from. What is on the ribbon is the business of the class that derives from this.
    /// </summary>
    internal abstract partial class ShellChrome
    {
        /// <summary>The theme the light/dark switch changes to from a dark one.</summary>
        internal const string LightThemeName = ThemeApplier.ModernLight;

        /// <summary>The theme the light/dark switch changes to from a light one.</summary>
        internal const string DarkThemeName = ThemeApplier.ModernDark;

        // The logical sizes of the pictures: a large ribbon item's, and everything else's (a small
        // ribbon item, a menu entry, a button of the document row).
        internal const int LargeIconSize = 32;
        internal const int SmallIconSize = 16;


        private readonly IShellHost _shellHost;
        private protected readonly ShellCommandRegistry _commands = new ShellCommandRegistry();

        /// <param name="host">The window or control the chrome is part of.</param>
        /// <param name="textOwner">The type whose resx holds the shell's text.</param>
        /// <param name="components">Where the chrome's tooltip is disposed of with the owner.</param>
        private protected ShellChrome(IShellHost host, Type textOwner, System.ComponentModel.IContainer components)
        {
            _shellHost = host ?? throw new ArgumentNullException(nameof(host));
            _shellResources = new ComponentResourceManager(textOwner);
            _shellToolTip = components == null ? new ToolTip() : new ToolTip(components);
        }

        /// <summary>Everything the window or control can do, by id.</summary>
        internal ShellCommandRegistry Commands => _commands;

        // ── Text ─────────────────────────────────────────────────────────────────

        // The shell's text and pictures are those of one form or control's resx.
        private readonly ComponentResourceManager _shellResources;
        private protected readonly ToolTip _shellToolTip;

        /// <summary>A string of the shell in the current language; the neutral (English) one where it has no translation.</summary>
        internal string ShellText(string key)
        {
            return ShellString(key) ?? key;
        }

        // Null when the shell has no such string.
        private protected string ShellString(string key)
        {
            return _shellResources.GetString(key, CultureInfo.CurrentUICulture);
        }

        /// <summary>What a command is called on the ribbon and in the menus.</summary>
        internal virtual string Caption(string commandId) => ShellText("Command." + commandId);

        /// <summary>The keys that run a command, as a menu shows them ("Ctrl+S"); empty when it has none.</summary>
        internal static string ShortcutText(ShellCommand command)
        {
            return command.ShortcutKeys == Keys.None
                ? ""
                : new KeysConverter().ConvertToString(command.ShortcutKeys) ?? "";
        }

        // The tip of something that shows a command: its name, then its keys when it has any.
        private protected string ToolTipFor(string commandId)
        {
            string tip = ShellString("Command." + commandId + ".ToolTip") ?? Caption(commandId);
            string keys = ShortcutText(_commands[commandId]);
            return keys.Length == 0 ? tip : tip + " (" + keys + ")";
        }

        // ── Theme ────────────────────────────────────────────────────────────────

        // The scope the chrome paints under; null for the application's theme.
        private protected ThemeScope Scope() => _shellHost.PaintScope;

        // A colour of the theme the owner is painted in.
        private protected Color ThemeColor(Func<Color> token)
        {
            using (Scope()?.Enter())
                return ChromeColors.FromToken(token());
        }

        /// <summary>Whether the theme the owner is painted in is a dark one.</summary>
        internal bool IsDarkTheme()
        {
            using (Scope()?.Enter())
                return ChromeColors.IsDarkTheme;
        }

        // ── Icons ───────────────────────────────────────────────────────────────

        // A ribbon item or menu entry showing a picture: what it shows (its icon key, see
        // DesignerIcons) and at what logical size. The pictures are drawn again for each theme and
        // display scale, so every one is kept here.
        private sealed class ShellIcon
        {
            public ToolStripItem Item;
            public string Key;
            public int Size;
        }

        private readonly List<ShellIcon> _shellIcons = new List<ShellIcon>();

        // The buttons of the document row by their icon key. A button lays its image out at its
        // pixel size as if those were logical pixels, so a picture sharp at a display scale of 2
        // would be shown twice as big: the row's buttons draw theirs themselves (PaintRowIcon).
        private readonly Dictionary<Button, string> _rowIcons = new Dictionary<Button, string>();

        /// <summary>
        /// Has an item show the picture of an icon key, now and after every change of theme, display
        /// scale or icon provider.
        /// </summary>
        internal void UseIcon(ToolStripItem item, string iconKey, int size = SmallIconSize)
        {
            var icon = new ShellIcon { Item = item, Key = iconKey, Size = size };
            _shellIcons.Add(icon);
            // shown at once: the ribbon measures an item with its picture
            DrawShellIcon(icon, IconScale(), IconColor());
        }

        private void DrawShellIcon(ShellIcon icon, float scale, Color color)
        {
            icon.Item.Image = HostIcon(icon.Key) ?? BuiltInIcon(icon.Key, icon.Size, scale, color);
        }

        /// <summary>
        /// Draws every picture of the chrome again: in the theme's text colour, at the owner's display
        /// scale, or as the host's provider gives it. Runs when any of those changes.
        /// </summary>
        internal void ApplyShellIcons()
        {
            float scale = IconScale();
            Color color = IconColor();
            foreach (ShellIcon icon in _shellIcons)
                DrawShellIcon(icon, scale, color);

            foreach (KeyValuePair<Button, string> row in _rowIcons)
            {
                // a host's picture is the button's own image; the built-in one is drawn by PaintRowIcon
                row.Key.Image = HostIcon(RowIconKey(row.Key));
                row.Key.Invalidate();
            }
        }

        // How many device pixels a logical one is where the chrome is shown.
        private protected float IconScale() => _shellHost.DisplayScale;

        // The pictures are line drawings in the colour of the theme's text, as the labels beside them are.
        private protected Color IconColor() => ThemeColor(() => Theme.ForegroundColor);

        // The built-in picture of an icon key; null when it has none.
        private protected abstract Bitmap BuiltInIcon(string iconKey, int size, float scale, Color color);

        // The host application's own picture of an icon key; null to keep the built-in one.
        private protected virtual Image HostIcon(string iconKey) => null;

        // The icon key of what a document row button shows as things stand.
        private protected virtual string RowIconKey(Button button) => _rowIcons[button];

        // Draws a document row button's built-in picture, 16 logical pixels square at the middle of the
        // button, sharp at any display scale. It is greyed with the button, as the toolkit greys an image.
        private void PaintRowIcon(object sender, PaintEventArgs e)
        {
            if (sender is not Button button)
                return;
            Bitmap icon = RowIcon(button);
            if (icon == null)
                return;

            // A Paint handler draws in logical units, as in WinForms; the canvas is scaled to the
            // display, so the bitmap's pixels land one to one on the display's.
            var bounds = new Rectangle((button.Width - SmallIconSize) / 2, (button.Height - SmallIconSize) / 2, SmallIconSize, SmallIconSize);
            e.Graphics.DrawImage(icon, bounds);
        }

        // The built-in picture a document row button draws as it stands (its theme, display scale and
        // enabled state); null when a host's picture is the button's image instead.
        private protected Bitmap RowIcon(Button button)
        {
            if (button.Image != null)
                return null;

            int size = button.LogicalToDeviceUnits(SmallIconSize);
            Color color = button.Enabled ? IconColor() : ThemeColor(() => Theme.ForegroundDisabledColor);
            return BuiltInIcon(RowIconKey(button), SmallIconSize, size / (float)SmallIconSize, color);
        }

        // ── Commands: binding ────────────────────────────────────────────────────

        /// <summary>When something bound to a command takes its enabled and checked state from it.</summary>
        internal enum CommandRefresh
        {
            /// <summary>Never: the item is always enabled (the document tab's context menu).</summary>
            Never,
            /// <summary>As the drop-down it is in opens, from <see cref="ShellCommand.CanExecute"/>.</summary>
            WhenMenuOpens,
            /// <summary>
            /// When the active report, its Design/Source/Preview view or its selection changes, from
            /// <see cref="ShellCommand.IsAvailable"/>: what an item that is always on screen follows.
            /// </summary>
            WhenViewChanges,
        }

        private sealed class CommandBinding
        {
            public object Target;               // the ribbon item, menu entry or button that shows the command
            public ShellCommand Command;
            public CommandRefresh Refresh;
            public ToolStripDropDownItem Menu;  // the drop-down the entry is in, for WhenMenuOpens
            public Action<bool> SetEnabled;
            public Action<bool> SetChecked;     // null for a target that cannot show a check
            public Action Detach;               // takes the click handler off the target again
        }

        private readonly List<CommandBinding> _commandBindings = new List<CommandBinding>();
        private readonly Dictionary<Keys, ShellCommand> _commandsByKeys = new Dictionary<Keys, ShellCommand>();
        // the drop-downs whose entries are brought up to date as they open
        private readonly HashSet<ToolStripDropDownItem> _watchedMenus = new HashSet<ToolStripDropDownItem>();

        /// <summary>The command a ribbon item, menu entry or button runs; null when it is not bound to one.</summary>
        internal ShellCommand CommandFor(object target)
        {
            foreach (CommandBinding binding in _commandBindings)
            {
                if (ReferenceEquals(binding.Target, target))
                    return binding.Command;
            }
            return null;
        }

        /// <summary>The command a key combination runs; null when the keys are no command's shortcut.</summary>
        internal ShellCommand CommandForKeys(Keys keys)
        {
            return _commandsByKeys.TryGetValue(keys, out ShellCommand command) ? command : null;
        }

        /// <summary>
        /// Has a ribbon item or menu entry run a command and show its state. An entry of a drop-down
        /// names the drop-down it opens from in <paramref name="menu"/> and is refreshed as that opens.
        /// </summary>
        internal void Bind(ToolStripItem item, string commandId, CommandRefresh refresh, ToolStripDropDownItem menu = null)
        {
            ShellCommand command = _commands[commandId];
            EventHandler click = (sender, e) => Run(command);
            item.Click += click;

            _commandBindings.Add(new CommandBinding
            {
                Target = item,
                Command = command,
                Refresh = refresh,
                Menu = menu,
                SetEnabled = enabled => item.Enabled = enabled,
                SetChecked = isChecked => item.Checked = isChecked,
                Detach = () => item.Click -= click,
            });

            if (menu != null && _watchedMenus.Add(menu))
                menu.DropDownOpening += (sender, e) => SyncMenuCommands(menu);
        }

        /// <summary>Has a button of the document row run a command; it is always on screen, so it follows the view.</summary>
        private protected void Bind(Button button, string commandId)
        {
            ShellCommand command = _commands[commandId];
            EventHandler click = (sender, e) => Run(command);
            button.Click += click;

            _commandBindings.Add(new CommandBinding
            {
                Target = button,
                Command = command,
                Refresh = CommandRefresh.WhenViewChanges,
                SetEnabled = enabled => button.Enabled = enabled,
                Detach = () => button.Click -= click,
            });
        }

        private protected void Unbind(object target)
        {
            _shellIcons.RemoveAll(icon => ReferenceEquals(icon.Item, target));
            for (int i = _commandBindings.Count - 1; i >= 0; i--)
            {
                CommandBinding binding = _commandBindings[i];
                if (!ReferenceEquals(binding.Target, target))
                    continue;
                binding.Detach();
                _commandBindings.RemoveAt(i);
            }
        }

        private protected void Run(ShellCommand command)
        {
            command.Execute();
            // an item shows what its command says is checked, not a toggle of its own
            if (command.IsCheckable)
                SyncCommandChecks();
        }

        // ── Commands: keys ───────────────────────────────────────────────────────

        /// <summary>The keys of the commands. A command that is not registered has none.</summary>
        private protected abstract IEnumerable<(string Command, Keys Keys)> Shortcuts { get; }

        /// <summary>Gives each registered command the keys it has; call once every command is registered.</summary>
        internal void AssignShortcuts()
        {
            foreach ((string id, Keys keys) in Shortcuts)
            {
                if (!_commands.TryGet(id, out ShellCommand command))
                    continue;
                command.ShortcutKeys = keys;
                _commandsByKeys[keys] = command;
            }
        }

        /// <summary>
        /// Runs the command a shortcut belongs to; the one path from a key to a command, called from
        /// the designer's <c>ProcessCmdKey</c>. The entries of the menus show their keys as text and
        /// carry no shortcut of their own, so the toolkit's scan of menu shortcuts finds nothing to run
        /// a second time.
        /// </summary>
        /// <param name="keys">The keys pressed.</param>
        /// <param name="accept">Whether the designer takes the keys of this command just now; null for always.</param>
        /// <param name="handled">Whether the command ran: false when it cannot run right now.</param>
        /// <returns>Whether the keys are the shortcut of a command the designer takes.</returns>
        internal bool ProcessShortcut(Keys keys, Func<ShellCommand, bool> accept, out bool handled)
        {
            handled = false;
            ShellCommand command = CommandForKeys(keys);
            if (command == null || (accept != null && !accept(command)))
                return false;

            if (command.CanExecute)
            {
                Run(command);
                handled = true;
            }
            return true;
        }

        // ── Showing the commands' state ──────────────────────────────────────────

        /// <summary>Enables and checks the entries of a drop-down from their commands, as it opens.</summary>
        private protected void SyncMenuCommands(ToolStripDropDownItem menu)
        {
            foreach (CommandBinding binding in _commandBindings)
            {
                if (binding.Refresh != CommandRefresh.WhenMenuOpens || binding.Menu != menu)
                    continue;
                binding.SetEnabled(binding.Command.CanExecute);
                if (binding.Command.IsCheckable)
                    binding.SetChecked?.Invoke(binding.Command.IsChecked);
            }
        }

        // Brings up to date what the shell shows beyond the commands' own state; runs with SyncViewCommands.
        private protected virtual void SyncShellState()
        {
        }

        /// <summary>
        /// Enables and checks what is always on screen (the ribbon's items, the document row, the
        /// status bar) from the commands, when the report, its view or its selection changes.
        /// </summary>
        internal void SyncViewCommands()
        {
            foreach (CommandBinding binding in _commandBindings)
            {
                if (binding.Refresh != CommandRefresh.WhenViewChanges)
                    continue;
                binding.SetEnabled(binding.Command.IsAvailable);
                if (binding.Command.IsCheckable)
                    binding.SetChecked?.Invoke(binding.Command.IsChecked);
            }

            SyncShellState();
        }

        /// <summary>Shows every checkable command's state on the items bound to it.</summary>
        internal void SyncCommandChecks()
        {
            foreach (CommandBinding binding in _commandBindings)
            {
                if (binding.Command.IsCheckable)
                    binding.SetChecked?.Invoke(binding.Command.IsChecked);
            }
        }
    }
}
