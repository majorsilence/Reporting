// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using Majorsilence.Forms;
using Font = Majorsilence.Forms.Drawing.Font;
using FontStyle = Majorsilence.Forms.Drawing.FontStyle;
using GraphicsState = Majorsilence.Forms.Drawing.Drawing2D.GraphicsState;
using GraphicsUnit = Majorsilence.Forms.Drawing.GraphicsUnit;
using Rectangle = System.Drawing.Rectangle;
using Size = System.Drawing.Size;
using SolidBrush = Majorsilence.Forms.Drawing.SolidBrush;

namespace Majorsilence.Reporting.RdlViewer.Shell
{
    // The pieces a ribbon and a document row are built from.
    internal abstract partial class ShellChrome
    {
        // The heights of the rows: a 32px row of ribbon tabs over an 88px
        // command area, and slim rows above and below it.
        internal const int RibbonHeight = 120;
        internal const int QuickButtonSize = 26;
        internal const int DocumentTabsHeight = 28;
        internal const int StatusBarHeight = 26;
        private const int DocumentTabMarkHeight = 2;

        // A drop-down button of the ribbon is not a command; it is enabled when what it holds can
        // be used, which is when the command named here can run.
        private readonly List<KeyValuePair<ToolStripItem, string>> _dropDownAvailability = new List<KeyValuePair<ToolStripItem, string>>();

        private protected Panel documentRow;
        private protected Button newReportButton;
        private protected Button themeButton;
        private protected TabControl mainTC;
        private protected Ribbon ribbon;

        /// <summary>The row above the ribbon.</summary>
        internal Panel DocumentRow => documentRow;

        /// <summary>The ribbon; its application button is the File menu.</summary>
        internal Ribbon Ribbon => ribbon;

        /// <summary>The light/dark switch of the document row; null when the owner has no such command.</summary>
        internal Button ThemeButton => themeButton;

        // Enables the drop-downs of the ribbon by what they hold.
        private protected void SyncDropDowns()
        {
            foreach (KeyValuePair<ToolStripItem, string> dropDown in _dropDownAvailability)
                dropDown.Key.Enabled = _commands[dropDown.Value].CanExecute;
        }

        // ── The items ────────────────────────────────────────────────────────────

        private protected bool Has(string commandId) => _commands.Contains(commandId);

        /// <summary>An item that runs a command, with its name and its picture.</summary>
        internal T WithCommand<T>(T item, string commandId, CommandRefresh refresh, ToolStripDropDownItem menu = null,
            int iconSize = SmallIconSize) where T : ToolStripItem
        {
            item.Name = commandId;
            item.Text = Caption(commandId);
            UseIcon(item, commandId, iconSize);
            Bind(item, commandId, refresh, menu);
            return item;
        }

        /// <summary>A large ribbon button: the command's picture over its name. Null when the command is not registered.</summary>
        private protected ToolStripButton LargeButton(string commandId)
        {
            if (!Has(commandId))
                return null;
            var button = WithCommand(new ToolStripButton(), commandId, CommandRefresh.WhenViewChanges, iconSize: LargeIconSize);
            button.ToolTipText = ToolTipFor(commandId);
            return button;
        }

        /// <summary>
        /// A small ribbon button for a row of a stack: the command's picture beside its name, the
        /// name alone when it has no picture, or the picture alone when <paramref name="pictureOnly"/>.
        /// Null when the command is not registered.
        /// </summary>
        private protected ToolStripButton SmallButton(string commandId, bool pictureOnly = false)
        {
            if (!Has(commandId))
                return null;
            var button = WithCommand(new ToolStripButton(), commandId, CommandRefresh.WhenViewChanges);
            button.ToolTipText = ToolTipFor(commandId);
            if (button.Image == null)
                button.DisplayStyle = ToolStripItemDisplayStyle.Text;
            else if (pictureOnly)
                button.DisplayStyle = ToolStripItemDisplayStyle.Image;
            return button;
        }

        /// <summary>An entry of a drop-down, showing the command's keys when it has any; null when the command is not registered.</summary>
        /// <param name="menu">The drop-down that opens it (the one on the ribbon, for an entry of a submenu).</param>
        private protected ToolStripMenuItem MenuEntry(string commandId, ToolStripDropDownItem menu)
        {
            if (!Has(commandId))
                return null;
            var entry = WithCommand(new ToolStripMenuItem(), commandId, CommandRefresh.WhenMenuOpens, menu);
            // Shown, not registered: the key belongs to the command (ProcessShortcut), and an entry
            // with ShortcutKeys of its own would run it a second time.
            entry.ShortcutKeyDisplayString = ShortcutText(_commands[commandId]);
            return entry;
        }

        // Adds the entries of the commands that are registered.
        private protected void AddEntries(ToolStripDropDownItem dropDown, ToolStripDropDownItem menu, IEnumerable<string> commandIds)
        {
            foreach (string id in commandIds)
            {
                ToolStripMenuItem entry = MenuEntry(id, menu);
                if (entry != null)
                    dropDown.DropDownItems.Add(entry);
            }
        }

        /// <summary>
        /// A drop-down button of the ribbon, enabled when <paramref name="availableCommandId"/> can run;
        /// a large one shows a 32px picture.
        /// </summary>
        private protected ToolStripDropDownButton DropDown(string textKey, string availableCommandId, int iconSize = SmallIconSize)
        {
            var dropDown = new ToolStripDropDownButton(ShellText(textKey)) { Name = textKey };
            dropDown.ToolTipText = dropDown.Text;
            UseIcon(dropDown, textKey, iconSize);
            if (availableCommandId != null)
                _dropDownAvailability.Add(new KeyValuePair<ToolStripItem, string>(dropDown, availableCommandId));
            return dropDown;
        }

        // A drop-down of these commands; null when none of them is registered.
        private protected ToolStripDropDownButton DropDownOf(string textKey, params string[] commandIds)
        {
            string[] present = commandIds.Where(Has).ToArray();
            if (present.Length == 0)
                return null;
            ToolStripDropDownButton dropDown = DropDown(textKey, present[0]);
            AddEntries(dropDown, dropDown, present);
            return dropDown;
        }

        private protected ToolStripMenuItem SubMenu(string textKey, ToolStripDropDownItem menu, params string[] commandIds)
        {
            var sub = new ToolStripMenuItem(ShellText(textKey)) { Name = textKey };
            UseIcon(sub, textKey);
            AddEntries(sub, menu, commandIds);
            // The toolkit closes the submenu alone where its pop-ups are not windows of their own (a browser).
            foreach (ToolStripItem entry in sub.DropDownItems)
                entry.Click += (sender, e) => menu.HideDropDown();
            return sub;
        }

        // Adds the items that are there (an unregistered command's is null); nothing when none is.
        private protected static void AddRow(RibbonItemStack stack, params ToolStripItem[] items)
        {
            MenuItem[] present = items.Where(i => i != null).Cast<MenuItem>().ToArray();
            if (present.Length > 0)
                stack.AddRow(present);
        }

        private protected static void AddLarge(RibbonItemGroup group, params ToolStripItem[] items)
        {
            foreach (ToolStripItem item in items)
            {
                if (item != null)
                    group.Items.Add(item);
            }
        }

        private protected static RibbonItemStack Stack(RibbonItemGroup group)
        {
            return group.Items.Add(new RibbonItemStack());
        }

        // A control that sets a value (a font, a colour, a zoom) hosted among the ribbon's items.
        private protected ToolStripControlHost Hosted(Control control, int width, string toolTipKey)
        {
            control.Size = new Size(width, 22);
            var host = new ToolStripControlHost(control) { Name = control.Name, AutoSize = false, Size = control.Size };
            _shellToolTip.SetToolTip(control, ShellText(toolTipKey));
            return host;
        }

        private protected ToolStripComboBox HostedCombo(string name, int width, string toolTipKey, EventHandler changed)
        {
            var combo = new ToolStripComboBox(name) { AutoSize = false, Size = new Size(width, 22) };
            combo.SelectedIndexChanged += changed;
            combo.Validated += changed;
            _shellToolTip.SetToolTip(combo.ComboBox, ShellText(toolTipKey));
            return combo;
        }

        private protected ToolStripItem[] Entries(ToolStripDropDownItem menu, params string[] commandIds) =>
            commandIds.Select(id => MenuEntry(id, menu)).Where(e => e != null).Cast<ToolStripItem>().ToArray();

        // ── Document row ─────────────────────────────────────────────────────────

        // Has a tab control be the document row's tabs. The tab row only: the reports themselves are
        // elsewhere. The tabs are drawn here, in the theme's colours: the framed tabs a tab control
        // otherwise gets in this application are in fixed light colours, and frame a page this row
        // does not have.
        private protected void UseDocumentTabs(TabControl tabs)
        {
            mainTC = tabs;
            tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
            tabs.DrawItem += DrawDocumentTab;
        }

        // A button of the document row: a picture alone, the command's or that of the given icon
        // key. Null when the command is not registered.
        private protected Button QuickButton(string commandId, string iconKey = null)
        {
            if (!Has(commandId))
                return null;

            var button = new Button
            {
                Name = commandId,
                FlatStyle = FlatStyle.Flat,
                TabStop = false,
                Size = new Size(QuickButtonSize, QuickButtonSize),
            };
            button.FlatAppearance.BorderSize = 0;
            // the name is still there for a screen reader, as the tooltip is for the pointer
            button.AccessibleName = Caption(commandId);

            _rowIcons.Add(button, iconKey ?? commandId);
            button.Paint += PaintRowIcon;

            _shellToolTip.SetToolTip(button, ToolTipFor(commandId));
            Bind(button, commandId);
            return button;
        }

        // One tab of the document row: its title, and for the report that is showing a lighter
        // field with the accent line under it.
        private void DrawDocumentTab(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= mainTC.TabCount)
                return;

            // The tab's bounds and the sizes here are logical, but the canvas a tab control hands its
            // DrawItem is in the display's pixels (its Paint's is scaled to them): at a display scale of
            // 2 the tabs would be drawn at half their size, in the corner of their row, and "+" would
            // stand far from the last one.
            GraphicsState unscaled = e.Graphics.Save();
            float scale = IconScale();
            e.Graphics.ScaleTransform(scale, scale);

            Rectangle bounds = e.Bounds;
            if ((e.State & DrawItemState.Selected) != 0)
            {
                using var field = new SolidBrush(ChromeColors.FromToken(Theme.ControlLowColor));
                e.Graphics.FillRectangle(field, bounds);
                using var mark = new SolidBrush(ChromeColors.FromToken(Theme.AccentColor2));
                e.Graphics.FillRectangle(mark, bounds.Left, bounds.Bottom - DocumentTabMarkHeight, bounds.Width, DocumentTabMarkHeight);
            }

            TextRenderer.DrawText(e.Graphics, mainTC.TabPages[e.Index].Text, mainTC.Font, bounds,
                ChromeColors.FromToken(Theme.ForegroundColor),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            e.Graphics.Restore(unscaled);
        }

        // The buttons at the start of the document row, before the tabs; one that is not there is null.
        private protected virtual IEnumerable<Button> LeadingButtons => Enumerable.Empty<Button>();

        /// <summary>Places the document row's buttons and tabs; runs again when one of the buttons is shown or hidden.</summary>
        internal void LayoutDocumentRow()
        {
            if (documentRow == null)
                return;

            const int gap = 2;
            int top = (documentRow.Height - QuickButtonSize) / 2;
            int x = 4;
            foreach (Button button in LeadingButtons)
            {
                if (button == null || !button.Visible)
                    continue;
                button.SetBounds(x, top, QuickButtonSize, QuickButtonSize);
                x += QuickButtonSize + gap;
            }
            x += 6;

            int right = documentRow.Width - 4;
            if (themeButton != null)
            {
                themeButton.SetBounds(Math.Max(documentRow.Width - QuickButtonSize - 4, x), top, QuickButtonSize, QuickButtonSize);
                if (themeButton.Visible)
                    right = themeButton.Left;
            }

            if (mainTC == null)
                return;

            // the tabs stand on the row's bottom edge, on the ribbon; they get what the buttons leave
            int tabsWidth = Math.Max(right - 8 - QuickButtonSize - gap - x, 0);
            mainTC.SetBounds(x, documentRow.Height - DocumentTabsHeight, tabsWidth, DocumentTabsHeight);

            PlaceNewReportButton();
        }

        /// <summary>"+" sits just after the last document tab, or at the end of the tab row when the tabs fill it.</summary>
        internal void PlaceNewReportButton()
        {
            if (newReportButton == null || mainTC == null)
                return;

            int afterTabs = mainTC.Left;
            if (mainTC.TabCount > 0)
            {
                // The tabs are given their places as the tab row paints: a tab just added or renamed
                // has none yet, so the row is painted before asking where the last one ends.
                if (_shellHost.IsShowing)
                    mainTC.Refresh();
                afterTabs = mainTC.Left + mainTC.GetTabRect(mainTC.TabCount - 1).Right;
            }

            int left = Math.Min(afterTabs + 4, mainTC.Right + 2);
            int top = (documentRow.Height - QuickButtonSize) / 2;
            newReportButton.SetBounds(left, top, QuickButtonSize, QuickButtonSize);
            newReportButton.BringToFront();     // it stands on the empty part of the tab row
        }

        // ── Ribbon ───────────────────────────────────────────────────────────────

        // Builds a tab, then takes out what the commands this designer has not registered left empty:
        // a stack with no row, a group with no item, a tab with no group.
        private protected void BuildTab(string textKey, Action<RibbonTabPage> build)
        {
            RibbonTabPage page = ribbon.TabPages.Add(ShellText(textKey));
            build(page);

            foreach (RibbonItemGroup group in page.Groups.ToArray())
            {
                foreach (RibbonItemStack stack in group.Items.OfType<RibbonItemStack>().ToArray())
                {
                    if (!stack.Rows.Any())
                        group.Items.Remove(stack);
                }
                if (group.Items.Count == 0)
                    page.Groups.Remove(group);
            }
            if (page.Groups.Count == 0)
                ribbon.TabPages.Remove(page);
        }
    }
}
