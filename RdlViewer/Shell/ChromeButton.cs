// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlViewer.Icons;
using Color = System.Drawing.Color;
using Font = Majorsilence.Forms.Drawing.Font;
using Graphics = Majorsilence.Forms.Drawing.Graphics;
using Rectangle = System.Drawing.Rectangle;
using StringAlignment = Majorsilence.Forms.Drawing.StringAlignment;

namespace Majorsilence.Reporting.RdlViewer.Shell
{
    /// <summary>How a <see cref="ChromeButton"/> stands out.</summary>
    internal enum ChromeButtonKind
    {
        /// <summary>No outline until the pointer is over it, or it is on.</summary>
        Flat,
        /// <summary>Outlined: something else that can be done.</summary>
        Secondary,
        /// <summary>Filled with the accent: the thing to do next.</summary>
        Primary,
    }

    /// <summary>
    /// A button of the viewer's bars and states: a picture (an icon key of <see cref="ViewerIcons"/>), a
    /// name, or both, drawn from the theme so that a change of theme needs only a repaint.
    /// </summary>
    internal sealed class ChromeButton : ChromeButtonBase
    {
        internal const int ButtonHeight = 26;
        private const int IconSize = 16;
        private const int FontPixels = 12;
        private bool _checked;
        private string _iconKey;

        internal ChromeButton(ChromeButtonKind kind = ChromeButtonKind.Flat)
        {
            Kind = kind;
            Height = ButtonHeight;
        }

        internal ChromeButtonKind Kind { get; }

        /// <summary>The icon key of its picture; null for none.</summary>
        internal string IconKey
        {
            get => _iconKey;
            set { _iconKey = value; Invalidate(); }
        }

        /// <summary>The colour of its picture and name; null for the theme's.</summary>
        internal Func<Color> Ink { get; set; }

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

        /// <summary>The width its picture and name need.</summary>
        internal int PreferredButtonWidth()
        {
            bool text = !string.IsNullOrEmpty(Text);
            int width = 0;
            if (_iconKey != null)
                width += IconSize;
            if (text)
            {
                using Font font = ChromePalette.FontOf(this, FontPixels);
                width += TextRenderer.MeasureText(Text, font).Width + (_iconKey != null ? 6 : 0);
            }
            return text ? width + (Kind == ChromeButtonKind.Flat ? 14 : 24) : Math.Max(width + 10, ButtonHeight);
        }

        /// <summary>Gives it the width its picture and name need.</summary>
        internal void FitWidth() => Width = PreferredButtonWidth();

        protected override void OnTextChanged(EventArgs e)
        {
            Invalidate();
            base.OnTextChanged(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            var bounds = new Rectangle(0, 0, Width, Height);

            Color ink = Ink?.Invoke() ?? ChromePalette.Text;
            switch (Kind)
            {
                case ChromeButtonKind.Primary:
                    Color fill = Enabled ? ChromePalette.AccentFill : ChromePalette.Hover;
                    ChromeDrawing.Pill(g, bounds, Hovered && Enabled ? ChromePalette.Blend(fill, ChromePalette.OnAccent, 0.12f) : fill);
                    ink = ChromePalette.OnAccent;
                    break;
                case ChromeButtonKind.Secondary:
                    ChromeDrawing.Field(g, bounds, false, Hovered && Enabled ? ChromePalette.Hover : ChromePalette.Surface);
                    break;
                default:
                    if (_checked)
                        ChromeDrawing.Pill(g, bounds, ChromePalette.Selected);
                    else if (Hovered && Enabled)
                        ChromeDrawing.Pill(g, bounds, ChromePalette.Hover);
                    if (_checked)
                        ink = ChromePalette.AccentText;
                    break;
            }
            if (!Enabled)
                ink = ChromePalette.DisabledText;

            bool text = !string.IsNullOrEmpty(Text);
            if (_iconKey != null)
            {
                int left = text ? (Kind == ChromeButtonKind.Flat ? 7 : 12) : (Width - IconSize) / 2;
                ChromeDrawing.Icon(g, ViewerIcons.Render(_iconKey, IconSize, ChromePalette.Scale(this), ink),
                    new Rectangle(left, 0, IconSize, Height));
                if (text)
                {
                    using Font font = ChromePalette.FontOf(this, FontPixels);
                    ChromeDrawing.Text(g, Text, font, ink, new Rectangle(left + IconSize + 5, 0, Width - left - IconSize - 6, Height));
                }
            }
            else if (text)
            {
                using Font font = ChromePalette.FontOf(this, FontPixels);
                ChromeDrawing.Text(g, Text, font, ink, bounds, StringAlignment.Center);
            }

            if (Focused)
                ChromeDrawing.FocusRing(g, bounds);
        }
    }
}
