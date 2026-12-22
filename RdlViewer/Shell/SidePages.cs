// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using Majorsilence.Forms;
using Majorsilence.Forms.Drawing;
using Color = System.Drawing.Color;
using FontStyle = Majorsilence.Forms.Drawing.FontStyle;
using Rectangle = System.Drawing.Rectangle;
using RectangleF = System.Drawing.RectangleF;
using Size = System.Drawing.Size;

namespace Majorsilence.Reporting.RdlViewer.Shell
{
    /// <summary>
    /// The pages of a dialog with a list of them at the left, in place of a tab strip. The pages are the
    /// tab pages the dialog had, so what is on them, their names and their tags stay as they are. As a
    /// wizard's (<see cref="Stepped"/>) the list numbers them and marks those already seen; a page that
    /// is disabled shows so and cannot be picked.
    /// </summary>
    internal sealed class SidePages : Panel
    {
        private readonly List<TabPage> _pages = new List<TabPage>();
        private readonly Dictionary<TabPage, (string About, Func<Control, Color, int, Bitmap> Icon)> _about =
            new Dictionary<TabPage, (string, Func<Control, Color, int, Bitmap>)>();
        private readonly HashSet<TabPage> _seen = new HashSet<TabPage>();
        private readonly SideList _list;
        private readonly DialogHeader _header;
        private readonly Panel _body;
        private TabPage _selected;

        internal SidePages(bool stepped = false)
        {
            Stepped = stepped;
            TabStop = false;
            _list = new SideList(this) { Dock = DockStyle.Left, TabIndex = 0, Name = "sideList" };
            _header = new DialogHeader("");
            _body = new Panel { Dock = DockStyle.Fill, TabIndex = 1, TabStop = false, Padding = DialogStyle.ContentPadding };
            Controls.Add(_body);
            Controls.Add(_header);
            Controls.Add(_list);
        }

        /// <summary>Whether the pages are the steps of a wizard.</summary>
        internal bool Stepped { get; }

        /// <summary>The pages, in order.</summary>
        internal IReadOnlyList<TabPage> Pages => _pages;

        /// <summary>The list at the left, for the keyboard.</summary>
        internal SideList List => _list;

        /// <summary>The space around a page.</summary>
        internal Padding PagePadding
        {
            get => _body.Padding;
            set => _body.Padding = value;
        }

        /// <summary>Raised when another page shows.</summary>
        internal event EventHandler SelectedIndexChanged;

        /// <summary>Adds a page, with a line about it and a picture for the list (each null for none).</summary>
        internal void Add(TabPage page, string about = null, Func<Control, Color, int, Bitmap> icon = null)
        {
            _pages.Add(page);
            _about[page] = (about, icon);
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            page.EnabledChanged += (s, e) => _list.Invalidate();
            _body.Controls.Add(page);
            _list.Width = _list.LeastWidth();
            if (_selected == null)
                Show(page);
            _list.Invalidate();
        }

        /// <summary>Takes the page of a name out, if it is there.</summary>
        internal void Remove(string name)
        {
            TabPage page = _pages.FirstOrDefault(p => p.Name == name);
            if (page == null)
                return;
            int index = _pages.IndexOf(page);
            _pages.Remove(page);
            _body.Controls.Remove(page);
            if (_selected == page)
            {
                _selected = null;
                if (_pages.Count > 0)
                    SelectedTab = _pages[Math.Min(index, _pages.Count - 1)];
            }
            _list.Invalidate();
        }

        /// <summary>The page that shows.</summary>
        internal TabPage SelectedTab
        {
            get => _selected;
            set
            {
                if (value == null || value == _selected || !_pages.Contains(value))
                    return;
                Show(value);
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>The number of the page that shows; -1 when there is none.</summary>
        internal int SelectedIndex
        {
            get => _selected == null ? -1 : _pages.IndexOf(_selected);
            set => SelectedTab = _pages[value];
        }

        /// <summary>The nearest page that can be picked before (-1) or after (1) the one that shows; null when there is none.</summary>
        internal TabPage Neighbour(int direction)
        {
            for (int i = SelectedIndex + direction; i >= 0 && i < _pages.Count; i += direction)
            {
                if (_pages[i].Enabled)
                    return _pages[i];
            }
            return null;
        }

        /// <summary>The picture of a page; null for none.</summary>
        internal Func<Control, Color, int, Bitmap> IconOf(TabPage page) => _about[page].Icon;

        /// <summary>Whether a step was shown before.</summary>
        internal bool Seen(TabPage page) => _seen.Contains(page);

        private void Show(TabPage page)
        {
            TabPage before = _selected;
            _selected = page;
            _seen.Add(page);
            _header.Text = page.Text;
            _header.About = _about[page].About;
            page.Visible = true;
            if (before != null)
                before.Visible = false;
            _list.Invalidate();
        }

        /// <summary>The smallest size at which no page is cut off; a page that scrolls takes what there is.</summary>
        internal Size LeastSize()
        {
            int width = 280, height = 200;
            foreach (TabPage page in _pages)
            {
                if (page.Controls.Count == 1 && page.Controls[0] is DialogRows rows)
                {
                    int needed = rows.LeastWidth();
                    width = Math.Max(width, needed);
                }
            }
            foreach (TabPage page in _pages)
            {
                if (page.Controls.Count == 1 && page.Controls[0] is DialogRows rows)
                    height = Math.Max(height, rows.HeightFor(width));
            }
            width += _body.Padding.Horizontal;
            int header = _pages.Select(p => new DialogHeader(p.Text, _about[p].About).HeightFor(width)).DefaultIfEmpty(0).Max();
            return new Size(width + _list.LeastWidth(), Math.Max(height + _body.Padding.Vertical + header, _list.LeastHeight()));
        }

        // The keys a tab strip has: the next and previous page from anywhere in the dialog.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            int direction = keyData == (Keys.Control | Keys.Tab) || keyData == (Keys.Control | Keys.PageDown) ? 1
                : keyData == (Keys.Control | Keys.Shift | Keys.Tab) || keyData == (Keys.Control | Keys.PageUp) ? -1 : 0;
            if (direction != 0 && Neighbour(direction) is TabPage page)
            {
                _list.Focus();
                SelectedTab = page;
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    /// <summary>The list of a <see cref="SidePages"/>: one row for each page.</summary>
    internal sealed class SideList : Control
    {
        private const int Top0 = 12;
        private const int Inset = 8;
        private const int RowHeight = 34;
        private const int FontPixels = 13;
        private const int MarkSize = 22;
        private const int IconSize = 16;
        private readonly SidePages _pages;
        private int _hover = -1;

        internal SideList(SidePages pages)
        {
            _pages = pages;
            TabStop = true;
            DoubleBuffered = true;
            AccessibleRole = AccessibleRole.PageTabList;
        }

        private bool HasPictures => _pages.Stepped || _pages.Pages.Any(p => _pages.IconOf(p) != null);

        private int TextLeft => Inset + 10 + (_pages.Stepped ? MarkSize + 10 : HasPictures ? IconSize + 10 : 0);

        /// <summary>The width its names need.</summary>
        internal int LeastWidth()
        {
            using Font font = ChromePalette.FontOf(this, FontPixels, FontStyle.Bold);
            int text = _pages.Pages.Select(p => TextRenderer.MeasureText(p.Text, font).Width).DefaultIfEmpty(0).Max();
            return Math.Clamp(TextLeft + text + 10 + Inset, 150, 260);
        }

        internal int LeastHeight() => Top0 * 2 + _pages.Pages.Count * RowHeight;

        /// <summary>The row of a page.</summary>
        internal Rectangle RowBounds(int index) => new Rectangle(Inset, Top0 + index * RowHeight, Width - 2 * Inset, RowHeight - 2);

        private int RowAt(System.Drawing.Point point)
        {
            for (int i = 0; i < _pages.Pages.Count; i++)
            {
                if (RowBounds(i).Contains(point))
                    return i;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int row = RowAt(e.Location);
            if (row != _hover)
            {
                _hover = row;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            int row = RowAt(e.Location);
            if (e.Button == MouseButtons.Left && row >= 0 && _pages.Pages[row].Enabled)
                _pages.SelectedIndex = row;
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override bool IsInputKey(Keys keyData) =>
            keyData is Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            TabPage page;
            switch (e.KeyCode)
            {
                case Keys.Up: page = _pages.Neighbour(-1); break;
                case Keys.Down: page = _pages.Neighbour(1); break;
                case Keys.Home: page = _pages.Pages.FirstOrDefault(p => p.Enabled); break;
                case Keys.End: page = _pages.Pages.LastOrDefault(p => p.Enabled); break;
                default: return;
            }
            if (page != null)
                _pages.SelectedTab = page;
            e.Handled = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (var ground = new SolidBrush(ChromePalette.Ground))
                g.FillRectangle(ground, 0, 0, Width, Height);
            using (var line = new SolidBrush(ChromePalette.Border))
                g.FillRectangle(line, Width - 1, 0, 1, Height);

            for (int i = 0; i < _pages.Pages.Count; i++)
                PaintRow(g, i);
        }

        private void PaintRow(Graphics g, int index)
        {
            TabPage page = _pages.Pages[index];
            Rectangle row = RowBounds(index);
            bool selected = page == _pages.SelectedTab;
            if (selected)
                ChromeDrawing.Pill(g, row, ChromePalette.Selected, 6);
            else if (index == _hover && page.Enabled)
                ChromeDrawing.Pill(g, row, ChromePalette.Hover, 6);

            Color ink = !page.Enabled ? ChromePalette.DisabledText : selected ? ChromePalette.Text : ChromePalette.SecondaryText;
            var picture = new Rectangle(row.X + 10, row.Y, _pages.Stepped ? MarkSize : IconSize, row.Height);
            if (_pages.Stepped)
                PaintStep(g, index, page, picture, selected, ink);
            else if (_pages.IconOf(page) is Func<Control, Color, int, Bitmap> icon)
                ChromeDrawing.Icon(g, icon(this, selected ? ChromePalette.AccentText : ink, IconSize), picture, IconSize);

            using Font font = ChromePalette.FontOf(this, FontPixels, selected ? FontStyle.Bold : FontStyle.Regular);
            ChromeDrawing.Text(g, page.Text, font, ink, new Rectangle(TextLeft, row.Y, row.Right - TextLeft - 4, row.Height));

            if (selected && Focused)
                ChromeDrawing.FocusRing(g, row);
        }

        // The number of a step in a ring: a filled one with a tick once it is done.
        private void PaintStep(Graphics g, int index, TabPage page, Rectangle area, bool selected, Color ink)
        {
            var ring = new RectangleF(area.X + 1, area.Y + (area.Height - MarkSize) / 2f + 1, MarkSize - 2, MarkSize - 2);
            bool done = !selected && page.Enabled && index < _pages.SelectedIndex && _pages.Seen(page);
            var mode = g.SmoothingMode;
            g.SmoothingMode = Majorsilence.Forms.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            if (done)
            {
                using (var fill = new SolidBrush(ChromePalette.AccentFill))
                    g.FillEllipse(fill, ring);
                using var tick = new Pen(ChromePalette.OnAccent, 1.8f);
                float cx = ring.X + ring.Width / 2, cy = ring.Y + ring.Height / 2;
                g.DrawLine(tick, cx - 4, cy, cx - 1, cy + 3);
                g.DrawLine(tick, cx - 1, cy + 3, cx + 4.5f, cy - 3.5f);
            }
            else
            {
                using (var line = new Pen(selected ? ChromePalette.AccentText : ChromePalette.Border, selected ? 1.8f : 1.2f))
                    g.DrawEllipse(line, ring);
                using Font font = ChromePalette.FontOf(this, 11, selected ? FontStyle.Bold : FontStyle.Regular);
                ChromeDrawing.Text(g, (index + 1).ToString(), font, selected ? ChromePalette.AccentText : ink,
                    Rectangle.Round(ring), StringAlignment.Center);
            }
            g.SmoothingMode = mode;
        }
    }
}
