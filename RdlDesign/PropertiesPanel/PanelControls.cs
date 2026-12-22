// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Shell;
using Bitmap = Majorsilence.Forms.Drawing.Bitmap;
using Color = System.Drawing.Color;
using Font = Majorsilence.Forms.Drawing.Font;
using FontStyle = Majorsilence.Forms.Drawing.FontStyle;
using Graphics = Majorsilence.Forms.Drawing.Graphics;
using Pen = Majorsilence.Forms.Drawing.Pen;
using Rectangle = System.Drawing.Rectangle;
using RectangleF = System.Drawing.RectangleF;
using SmoothingMode = Majorsilence.Forms.Drawing.Drawing2D.SmoothingMode;
using SolidBrush = Majorsilence.Forms.Drawing.SolidBrush;
using StringAlignment = Majorsilence.Forms.Drawing.StringAlignment;
using StringFormat = Majorsilence.Forms.Drawing.StringFormat;
using StringFormatFlags = Majorsilence.Forms.Drawing.StringFormatFlags;
using StringTrimming = Majorsilence.Forms.Drawing.StringTrimming;

namespace Majorsilence.Reporting.RdlDesign
{
    // The small controls the properties panel is made of. Each paints itself from PanelPalette, so
    // they follow the theme (and a scope's theme) with nothing more than a repaint.

    /// <summary>
    /// A small square button showing a picture (an icon key) or a few letters ("fx"), on when
    /// <see cref="Checked"/>: the header's "more", the Bold and alignment toggles, a field's "fx".
    /// </summary>
    internal sealed class GlyphButton : ChromeButtonBase
    {
        private bool _checked;
        private string _iconKey;
        private string _glyph;

        /// <summary>The icon key of its picture (see <see cref="Icons.DesignerIcons"/>); null to show <see cref="Glyph"/>.</summary>
        internal string IconKey
        {
            get => _iconKey;
            set { _iconKey = value; Invalidate(); }
        }

        /// <summary>The letters shown when it has no picture.</summary>
        internal string Glyph
        {
            get => _glyph;
            set { _glyph = value; Invalidate(); }
        }

        /// <summary>Whether it shows a downward chevron (a field's list of values) in place of a picture or letters.</summary>
        internal bool ChevronGlyph
        {
            get => _chevron;
            set { _chevron = value; Invalidate(); }
        }

        private bool _chevron;

        /// <summary>Whether the glyph is drawn in the accent colour (the "fx" of an expression).</summary>
        internal bool AccentGlyph { get; set; }

        /// <summary>Whether it shows as on.</summary>
        internal bool Checked
        {
            get => _checked;
            set
            {
                if (_checked == value)
                    return;
                _checked = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            var bounds = new Rectangle(0, 0, Width, Height);
            if (_checked)
                ChromeDrawing.Pill(g, bounds, ChromePalette.Selected);
            else if (Hovered && Enabled)
                ChromeDrawing.Pill(g, bounds, ChromePalette.Hover);

            Color ink = !Enabled ? ChromePalette.DisabledText
                : _checked || AccentGlyph ? ChromePalette.AccentText
                : Hovered ? ChromePalette.Text : ChromePalette.SecondaryText;

            if (_chevron)
                ChromeDrawing.Chevron(g, bounds, true, ink);
            else if (_iconKey != null)
                ChromeDrawing.Icon(g, PanelPalette.Icon(this, _iconKey, ink), bounds);
            else if (_glyph != null)
            {
                using Font font = ChromePalette.FontOf(this, 12, AccentGlyph ? FontStyle.Bold | FontStyle.Italic : FontStyle.Regular);
                ChromeDrawing.Text(g, _glyph, font, ink, bounds, StringAlignment.Center);
            }

            if (Focused)
                ChromeDrawing.FocusRing(g, bounds);
        }
    }

    /// <summary>An on/off switch (Can grow, Can shrink): Space or a click turns it over.</summary>
    internal sealed class ToggleSwitch : ChromeButtonBase
    {
        private bool _on;

        /// <summary>Whether it is on.</summary>
        internal bool On
        {
            get => _on;
            set
            {
                if (_on == value)
                    return;
                _on = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            const int trackWidth = 30, trackHeight = 18;
            var track = new Rectangle(1, (Height - trackHeight) / 2, trackWidth, trackHeight);
            ChromeDrawing.Pill(g, track, _on ? ChromePalette.Accent : ChromePalette.Blend(ChromePalette.Surface, ChromePalette.Text, 0.25f), trackHeight / 2f);

            int knob = trackHeight - 4;
            int x = _on ? track.Right - knob - 2 : track.Left + 2;
            SmoothingMode mode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(Color.White))
                g.FillEllipse(brush, x, track.Top + 2, knob, knob);
            g.SmoothingMode = mode;

            if (Focused)
                ChromeDrawing.FocusRing(g, new Rectangle(track.X - 1, track.Y - 2, track.Width + 2, track.Height + 4));
        }
    }

    /// <summary>
    /// A section's caption row: a chevron and the section's name in small capitals, with a line
    /// above; a click, Space or Enter opens or closes the section.
    /// </summary>
    internal sealed class SectionHeader : ChromeButtonBase
    {
        private bool _expanded = true;

        /// <summary>The key the section is known by (its collapsed state is kept by it).</summary>
        internal string Key { get; set; }

        /// <summary>Whether the section's fields show.</summary>
        internal bool Expanded
        {
            get => _expanded;
            set
            {
                if (_expanded == value)
                    return;
                _expanded = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (var line = new Pen(ChromePalette.Border))
                g.DrawLine(line, 0, 0, Width, 0);

            Color ink = Hovered ? ChromePalette.Text : ChromePalette.SecondaryText;
            var chevron = new Rectangle(PanelPalette.Inset - 2, 0, PanelPalette.IconSize, Height);
            ChromeDrawing.Chevron(g, chevron, _expanded, ink);

            using Font font = ChromePalette.FontOf(this, 11, FontStyle.Bold);
            int left = chevron.Right + 4;
            ChromeDrawing.Text(g, (Text ?? "").ToUpperInvariant(), font, ink, new Rectangle(left, 0, Width - left - PanelPalette.Inset, Height));

            if (Focused)
                ChromeDrawing.FocusRing(g, new Rectangle(2, 2, Width - 4, Height - 4));
        }
    }

    /// <summary>
    /// The two-button switch between the panel's views (Common | All): a track with the chosen
    /// segment raised. The arrow keys, Space or a click choose.
    /// </summary>
    internal sealed class SegmentedSwitch : ChromeButtonBase
    {
        private string[] _segments = Array.Empty<string>();
        private int _selected;

        /// <summary>Raised when another segment is chosen.</summary>
        internal event EventHandler SelectedIndexChanged;

        /// <summary>The segments' captions, left to right.</summary>
        internal string[] Segments
        {
            get => _segments;
            set
            {
                _segments = value ?? Array.Empty<string>();
                Invalidate();
            }
        }

        /// <summary>The chosen segment.</summary>
        internal int SelectedIndex
        {
            get => _selected;
            set
            {
                if (_selected == value || value < 0 || value >= _segments.Length)
                    return;
                _selected = value;
                Invalidate();
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>The width that shows every caption.</summary>
        internal int PreferredWidth()
        {
            using Font font = ChromePalette.FontOf(this, 12, FontStyle.Bold);
            int width = 4;
            using (Graphics g = CreateGraphics())
            {
                foreach (string s in _segments)
                    width += (int)Math.Ceiling(g.MeasureString(s, font).Width) + 22;
            }
            return width;
        }

        private Rectangle SegmentBounds(int index)
        {
            int count = Math.Max(1, _segments.Length);
            int inner = Width - 4;
            int left = 2 + inner * index / count;
            int right = 2 + inner * (index + 1) / count;
            return new Rectangle(left, 2, right - left, Height - 4);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            for (int i = 0; i < _segments.Length; i++)
            {
                if (SegmentBounds(i).Contains(e.X, e.Y))
                    SelectedIndex = i;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Left:
                    SelectedIndex = Math.Max(0, _selected - 1);
                    e.Handled = true;
                    return;
                case Keys.Right:
                    SelectedIndex = Math.Min(_segments.Length - 1, _selected + 1);
                    e.Handled = true;
                    return;
                case Keys.Space:
                case Keys.Enter:
                    SelectedIndex = (_selected + 1) % Math.Max(1, _segments.Length);
                    e.Handled = true;
                    return;
            }
            base.OnKeyDown(e);
        }

        protected override bool IsInputKey(Keys keyData) =>
            keyData == Keys.Left || keyData == Keys.Right || base.IsInputKey(keyData);

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ChromeDrawing.Pill(g, new Rectangle(0, 0, Width, Height), ChromePalette.Hover, 7);
            for (int i = 0; i < _segments.Length; i++)
            {
                Rectangle bounds = SegmentBounds(i);
                bool on = i == _selected;
                if (on)
                    ChromeDrawing.Pill(g, bounds, ChromePalette.Surface, 5);
                using Font font = ChromePalette.FontOf(this, 12, on ? FontStyle.Bold : FontStyle.Regular);
                ChromeDrawing.Text(g, _segments[i], font, on ? ChromePalette.Text : ChromePalette.SecondaryText, bounds, StringAlignment.Center);
            }
            if (Focused)
                ChromeDrawing.FocusRing(g, new Rectangle(0, 0, Width, Height));
        }
    }
}
