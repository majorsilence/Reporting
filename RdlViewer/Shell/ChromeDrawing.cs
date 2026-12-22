// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using Majorsilence.Forms;
using Bitmap = Majorsilence.Forms.Drawing.Bitmap;
using Color = System.Drawing.Color;
using Font = Majorsilence.Forms.Drawing.Font;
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

namespace Majorsilence.Reporting.RdlViewer.Shell
{
    /// <summary>Drawing helpers shared by the controls that paint themselves.</summary>
    internal static class ChromeDrawing
    {
        /// <summary>Text on one line, cut with an ellipsis where it does not fit.</summary>
        internal static void Text(Graphics g, string text, Font font, Color color, Rectangle bounds,
            StringAlignment horizontal = StringAlignment.Near)
        {
            if (string.IsNullOrEmpty(text) || bounds.Width <= 0)
                return;
            using var format = new StringFormat(StringFormatFlags.NoWrap)
            {
                Alignment = horizontal,
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter,
            };
            using var brush = new SolidBrush(color);
            g.DrawString(text, font, brush, bounds, format);
        }

        /// <summary>A rounded field: its background and its outline (in the accent when it has the keyboard).</summary>
        internal static void Field(Graphics g, Rectangle bounds, bool focused, Color? background = null)
        {
            var area = new RectangleF(bounds.X + 0.5f, bounds.Y + 0.5f, bounds.Width - 1, bounds.Height - 1);
            SmoothingMode mode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var fill = new SolidBrush(background ?? ChromePalette.Field))
                g.FillRoundedRectangle(fill, area, 5);
            using (var line = new Pen(focused ? ChromePalette.Accent : ChromePalette.Border, focused ? 1.5f : 1f))
                g.DrawRoundedRectangle(line, area, 5);
            g.SmoothingMode = mode;
        }

        /// <summary>A rounded fill behind a button (under the pointer, or on).</summary>
        internal static void Pill(Graphics g, Rectangle bounds, Color color, float radius = 5)
        {
            SmoothingMode mode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var fill = new SolidBrush(color))
                g.FillRoundedRectangle(fill, new RectangleF(bounds.X, bounds.Y, bounds.Width, bounds.Height), radius);
            g.SmoothingMode = mode;
        }

        /// <summary>A picture centred in a rectangle, at its logical size (the canvas is scaled to the display).</summary>
        internal static void Icon(Graphics g, Bitmap icon, Rectangle bounds, int size = 16)
        {
            if (icon == null)
                return;
            g.DrawImage(icon, new Rectangle(bounds.X + (bounds.Width - size) / 2, bounds.Y + (bounds.Height - size) / 2, size, size));
        }

        /// <summary>
        /// A chevron pointing down or right, centred in a rectangle: drawn as two strokes rather than
        /// taken from the icons, whose thin chevrons leave too little ink at this size.
        /// </summary>
        internal static void Chevron(Graphics g, Rectangle bounds, bool down, Color color, float size = 8)
        {
            float cx = bounds.X + bounds.Width / 2f, cy = bounds.Y + bounds.Height / 2f, h = size / 2f, q = size / 4f;
            SmoothingMode mode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var line = new Pen(color, 1.5f))
            {
                if (down)
                {
                    g.DrawLine(line, cx - h, cy - q, cx, cy + q);
                    g.DrawLine(line, cx, cy + q, cx + h, cy - q);
                }
                else
                {
                    g.DrawLine(line, cx - q, cy - h, cx + q, cy);
                    g.DrawLine(line, cx + q, cy, cx - q, cy + h);
                }
            }
            g.SmoothingMode = mode;
        }

        /// <summary>The ring that shows which control has the keyboard.</summary>
        internal static void FocusRing(Graphics g, Rectangle bounds)
        {
            SmoothingMode mode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var line = new Pen(ChromePalette.Accent, 1.5f))
                g.DrawRoundedRectangle(line, new RectangleF(bounds.X + 1, bounds.Y + 1, bounds.Width - 2, bounds.Height - 2), 5);
            g.SmoothingMode = mode;
        }
    }

    /// <summary>
    /// A control that paints itself and can take the keyboard: Space and Enter press it as a
    /// click does. Its pressing is <see cref="Control.Click"/>.
    /// </summary>
    internal abstract class ChromeButtonBase : Control
    {
        private bool _hover;

        protected ChromeButtonBase()
        {
            TabStop = true;
            DoubleBuffered = true;
        }

        /// <summary>Whether the pointer is over it.</summary>
        protected bool Hovered => _hover;

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!e.Handled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                PerformClick();
                e.Handled = true;
            }
        }

        /// <summary>Presses it, as a click or the keyboard does; nothing while it is disabled.</summary>
        internal void PerformClick()
        {
            if (Enabled)
                OnClick(EventArgs.Empty);
        }
    }
}
