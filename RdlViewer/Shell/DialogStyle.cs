// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using Majorsilence.Forms;
using Majorsilence.Forms.Drawing;
using FontStyle = Majorsilence.Forms.Drawing.FontStyle;
using Rectangle = System.Drawing.Rectangle;
using Size = System.Drawing.Size;

namespace Majorsilence.Reporting.RdlViewer.Shell
{
    /// <summary>The top of a dialog or of one of its pages: a picture, what it is for, and a line about it.</summary>
    internal sealed class DialogHeader : Control
    {
        internal const int Inset = 20;
        private const int TitlePixels = 16;
        private const int AboutPixels = 12;
        private const int IconSize = 20;
        private string _about;
        private Label _title;       // null when the title is drawn

        internal DialogHeader(string title, string about = null, Func<DialogHeader, int, Bitmap> icon = null)
        {
            TabStop = false;
            DoubleBuffered = true;
            Dock = DockStyle.Top;
            Icon = icon;
            _about = about;
            Text = title;
            Fit();
        }

        /// <summary>Shows a label of the form as the title, for one that is still looked up by its name.</summary>
        /// <param name="label">The label, which moves into the header.</param>
        internal void ShowTitle(Label label)
        {
            _title = label;
            Text = label.Text;
            label.Visible = true;
            label.AutoSize = false;
            label.BackColor = System.Drawing.Color.Transparent;
            label.ForeColor = ChromePalette.Text;
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.Font = ChromePalette.FontOf(this, TitlePixels, FontStyle.Bold);
            Controls.Add(label);
            Fit();
        }

        /// <summary>Draws its picture at a size; null for none.</summary>
        internal Func<DialogHeader, int, Bitmap> Icon { get; }

        /// <summary>The line under the title; null for none.</summary>
        internal string About
        {
            get => _about;
            set { _about = value; Fit(); Invalidate(); }
        }

        private int TextLeft => Inset + (Icon != null ? IconSize + 10 : 0);

        private int AboutHeight(int width)
        {
            if (string.IsNullOrEmpty(_about))
                return 0;
            using Font font = ChromePalette.FontOf(this, AboutPixels);
            return TextRenderer.MeasureText(_about, font, new Size(Math.Max(80, width), int.MaxValue), TextFormatFlags.WordBreak).Height + 2;
        }

        /// <summary>The height it needs at a width.</summary>
        internal int HeightFor(int width) => 16 + 22 + (AboutHeight(width - TextLeft - Inset) is int about && about > 0 ? about + 2 : 0) + 12;

        private void Fit()
        {
            _title?.SetBounds(TextLeft, 16, Math.Max(0, Width - TextLeft - Inset), 22);
            int height = HeightFor(Width);
            if (Height != height)
                Height = height;
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            Fit();
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (Icon != null)
                ChromeDrawing.Icon(g, Icon(this, IconSize), new Rectangle(Inset, 16, IconSize, 22), IconSize);
            int width = Width - TextLeft - Inset;
            if (_title == null)
            {
                using Font font = ChromePalette.FontOf(this, TitlePixels, FontStyle.Bold);
                ChromeDrawing.Text(g, Text, font, ChromePalette.Text, new Rectangle(TextLeft, 16, width, 22));
            }
            if (!string.IsNullOrEmpty(_about))
            {
                using Font font = ChromePalette.FontOf(this, AboutPixels);
                TextRenderer.DrawText(g, _about, font, new Rectangle(TextLeft + 2, 40, width - 2, Height - 40), ChromePalette.SecondaryText,
                    TextFormatFlags.WordBreak);
            }
        }
    }

    /// <summary>
    /// The bottom of a dialog: its buttons at the right with the one to press next last and filled, and
    /// anything else (a test, a delete, "Step 2 of 7") at the left.
    /// </summary>
    internal sealed class DialogFooter : Panel
    {
        internal const int FooterHeight = 52;
        private const int ButtonHeight = 28;
        private const int Gap = 8;
        private readonly Control[] _left;
        private readonly Button[] _right;
        private Button _primary;

        internal DialogFooter(IEnumerable<Control> left, IEnumerable<Button> right, Button primary)
        {
            // before anything that has it lay itself out
            _left = left?.ToArray() ?? Array.Empty<Control>();
            _right = right.ToArray();
            Dock = DockStyle.Bottom;
            Height = FooterHeight;
            TabStop = false;
            int index = 0;
            foreach (Control control in _left.Concat(_right))
            {
                control.Dock = DockStyle.None;
                control.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                control.TabIndex = index++;
                // the footer's own colour behind it, not that of the content
                if (control is Label)
                    control.BackColor = System.Drawing.Color.Transparent;
                control.VisibleChanged += (s, e) => PerformLayout();
                control.TextChanged += (s, e) => PerformLayout();
                Controls.Add(control);
            }
            Primary = primary;
        }

        /// <summary>The button that is filled: what Enter presses.</summary>
        internal Button Primary
        {
            get => _primary;
            set
            {
                if (_primary == value)
                    return;
                if (_primary != null)
                    DialogStyle.Plain(_primary);
                _primary = value;
                if (value != null)
                    DialogStyle.Primary(value);
            }
        }

        private static int WidthOf(Control control) => control is Button
            ? Math.Max(80, TextRenderer.MeasureText(control.Text ?? "", control.Font).Width + 28)
            : TextRenderer.MeasureText(control.Text ?? "", control.Font).Width + 10;

        private static bool Showing(Control control) => control.Visible;

        /// <summary>The least width its buttons need.</summary>
        internal int LeastWidth() => DialogHeader.Inset * 2 + _left.Concat(_right).Sum(c => WidthOf(c) + Gap) + Gap;

        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            // the colours depend on the theme of the window it is now in
            if (_primary != null)
                DialogStyle.Primary(_primary);
        }

        protected override void OnThemeChanged(EventArgs e)
        {
            base.OnThemeChanged(e);
            if (_primary != null)
                DialogStyle.Primary(_primary);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int top = (Height - ButtonHeight + 1) / 2, x = DialogHeader.Inset;
            foreach (Control control in _left.Where(Showing))
            {
                int width = WidthOf(control);
                control.SetBounds(x, top, width, ButtonHeight);
                x += width + Gap;
            }
            x = Width - DialogHeader.Inset;
            foreach (Button button in _right.Where(Showing).Reverse())
            {
                int width = WidthOf(button);
                x -= width;
                button.SetBounds(x, top, width, ButtonHeight);
                x -= Gap;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (var ground = new SolidBrush(ChromePalette.Ground))
                e.Graphics.FillRectangle(ground, 0, 0, Width, Height);
            using (var line = new SolidBrush(ChromePalette.Border))
                e.Graphics.FillRectangle(line, 0, 0, Width, 1);
        }
    }

    /// <summary>
    /// How the dialogs of the viewer and designer look: a header, their content, and a row of buttons
    /// with one that stands out. It moves the controls a dialog already has; what they do is theirs.
    /// </summary>
    internal static class DialogStyle
    {
        /// <summary>The space around a dialog's content.</summary>
        internal static readonly Padding ContentPadding = new Padding(DialogHeader.Inset, 4, DialogHeader.Inset, 16);

        /// <summary>
        /// Lays a dialog out: <paramref name="header"/> (null for none) over <paramref name="content"/>
        /// over the buttons, <paramref name="accept"/> last and filled. Enter presses it and Escape
        /// presses <paramref name="cancel"/>. The dialog opens at <paramref name="size"/> and gets no
        /// smaller than its content needs.
        /// </summary>
        internal static DialogFooter Arrange(Form form, DialogHeader header, Control content, Button accept, Button cancel,
            Size size, bool resizable = false, IEnumerable<Button> between = null, IEnumerable<Control> left = null)
        {
            form.SuspendLayout();
            // Drawn for a font of 5 by 13, these forms are stretched as they open where the font is larger
            // (Linux), after their least size was worked out here from the text itself.
            form.AutoScaleBaseSize = Size.Empty;
            form.Controls.Clear();

            var right = new List<Button>();
            if (cancel != null && cancel != accept)
                right.Add(cancel);
            if (between != null)
                right.AddRange(between);
            right.Add(accept);
            var footer = new DialogFooter(left, right, accept);

            if (content is DialogRows rows)
                rows.Padding = ContentPadding;
            content.Dock = DockStyle.Fill;
            content.TabIndex = 0;
            footer.TabIndex = 1;
            // docked controls take their space from the last one added to the first
            form.Controls.Add(content);
            form.Controls.Add(footer);
            if (header != null)
                form.Controls.Add(header);

            // a grid keeps the system's colours unless it is told; it may be on a page that is made later
            form.Load += (sender, e) => Grids(content);

            form.AcceptButton = accept;
            form.CancelButton = cancel;
            if (resizable && form.FormBorderStyle != FormBorderStyle.SizableToolWindow)
                form.FormBorderStyle = FormBorderStyle.Sizable;

            Size least = LeastSize(header, content, footer);
            size = new Size(Math.Max(size.Width, least.Width), Math.Max(size.Height, least.Height));
            form.MinimumSize = Size.Empty;
            form.MaximumSize = Size.Empty;      // what the form was drawn with is for its old layout
            // a window's own size is that of the display, but what is in it is drawn Application.UiScale
            // times as large: without this a dialog had half the room it needs at a scale of 2
            size = Scaled(size);
            least = Scaled(least);
            form.ClientSize = size;
            if (resizable)
            {
                Size frame = form.Size - form.ClientSize;
                form.MinimumSize = least + frame;
            }
            form.ResumeLayout(true);
            return footer;
        }

        private static Size Scaled(Size size) => new Size((int)Math.Ceiling(size.Width * Application.UiScale), (int)Math.Ceiling(size.Height * Application.UiScale));

        private static void Grids(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                if (child is DataGridView grid)
                {
                    using (ChromePalette.Enter(grid))
                    {
                        grid.BackgroundColor = ChromePalette.Surface;
                        grid.GridColor = ChromePalette.Border;
                    }
                }
                else
                    Grids(child);
            }
        }

        /// <summary>The smallest client area at which nothing of a dialog is cut off.</summary>
        private static Size LeastSize(DialogHeader header, Control content, DialogFooter footer)
        {
            int width = footer.LeastWidth(), height;
            switch (content)
            {
                case DialogRows rows:
                    width = Math.Max(width, rows.LeastWidth());
                    height = rows.HeightFor(width - rows.Padding.Horizontal);
                    break;
                case SidePages pages:
                    Size least = pages.LeastSize();
                    width = Math.Max(width, least.Width);
                    height = least.Height;
                    break;
                default:
                    width = Math.Max(width, content.MinimumSize.Width);
                    height = content.MinimumSize.Height;
                    break;
            }
            return new Size(width, height + (header?.HeightFor(width) ?? 0) + DialogFooter.FooterHeight);
        }

        /// <summary>Fills a button with the accent, in the theme of the window it is in.</summary>
        internal static void Primary(Button button)
        {
            using IDisposable scope = ChromePalette.Enter(button);
            System.Drawing.Color fill = ChromePalette.AccentFill, ink = ChromePalette.OnAccent;
            Colour(button.Style, fill, ink);
            Colour(button.StyleHover, ChromePalette.Blend(fill, ink, 0.12f), ink);
            Colour(button.StyleActive, ChromePalette.Blend(fill, System.Drawing.Color.Black, 0.12f), ink);
            Colour(button.StyleDisabled, ChromePalette.Hover, ChromePalette.DisabledText);
            button.Invalidate();
        }

        /// <summary>Gives a button back the theme's own colours.</summary>
        internal static void Plain(Button button)
        {
            foreach (ControlStyle style in new[] { button.Style, button.StyleHover, button.StyleActive, button.StyleDisabled })
                Colour(style, null, null);
            button.Invalidate();
        }

        private static void Colour(ControlStyle style, System.Drawing.Color? fill, System.Drawing.Color? ink)
        {
            style.BackgroundColor = fill;
            style.ForegroundColor = ink;
        }
    }
}
