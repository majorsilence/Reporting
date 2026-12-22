// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using Majorsilence.Forms;
using Majorsilence.Forms.Drawing;
using Majorsilence.Reporting.RdlViewer.Shell;
using Color = System.Drawing.Color;
using Rectangle = System.Drawing.Rectangle;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// One of the two default themes in the options: a small picture of a window in it over its name.
    /// Pressing it picks the theme.
    /// </summary>
    internal sealed class ThemeCard : ChromeButtonBase
    {
        private readonly bool _dark;
        private bool _checked;

        internal ThemeCard(string theme, bool dark)
        {
            Text = theme;
            _dark = dark;
            AccessibleRole = AccessibleRole.RadioButton;
        }

        /// <summary>Whether it is the theme that is picked.</summary>
        internal bool Checked
        {
            get => _checked;
            set
            {
                _checked = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            var card = new Rectangle(0, 0, Width, Height);
            ChromeDrawing.Field(g, card, _checked, Hovered ? ChromePalette.Hover : ChromePalette.Surface);

            // the picture is of the theme it stands for, whatever theme it is drawn in
            Color surface = _dark ? Color.FromArgb(0x20, 0x24, 0x2B) : Color.White;
            Color bar = _dark ? Color.FromArgb(0x2C, 0x31, 0x3A) : Color.FromArgb(0xEE, 0xF0, 0xF3);
            Color line = _dark ? Color.FromArgb(0x5A, 0x62, 0x70) : Color.FromArgb(0xC9, 0xCE, 0xD6);
            Color accent = _dark ? Color.FromArgb(0x8F, 0xB0, 0xFF) : Color.FromArgb(0x2F, 0x5B, 0xD8);
            var picture = new Rectangle(8, 8, Width - 16, Height - 38);
            ChromeDrawing.Pill(g, picture, line, 4);
            picture.Inflate(-1, -1);
            ChromeDrawing.Pill(g, picture, surface, 3);
            using (var fill = new SolidBrush(bar))
                g.FillRectangle(fill, picture.X, picture.Y, picture.Width, 12);
            using (var fill = new SolidBrush(accent))
                g.FillRectangle(fill, picture.X + 6, picture.Y + 18, picture.Width / 3, 4);
            using (var fill = new SolidBrush(line))
            {
                g.FillRectangle(fill, picture.X + 6, picture.Y + 27, picture.Width / 2, 3);
                g.FillRectangle(fill, picture.X + 6, picture.Y + 34, picture.Width * 2 / 5, 3);
            }

            using Font font = ChromePalette.FontOf(this, 12, _checked ? FontStyle.Bold : FontStyle.Regular);
            ChromeDrawing.Text(g, Text, font, ChromePalette.Text, new Rectangle(8, Height - 28, Width - 16, 24), StringAlignment.Center);
            if (Focused)
                ChromeDrawing.FocusRing(g, card);
        }
    }
}
