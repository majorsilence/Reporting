// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using Majorsilence.Forms;
using Color = System.Drawing.Color;
using Font = Majorsilence.Forms.Drawing.Font;
using FontStyle = Majorsilence.Forms.Drawing.FontStyle;
using GraphicsUnit = Majorsilence.Forms.Drawing.GraphicsUnit;

namespace Majorsilence.Reporting.RdlViewer.Shell
{
    /// <summary>
    /// The colours and fonts of the controls the viewer, reader and designer paint themselves, all from
    /// the theme they are painted in (<see cref="Theme"/>, or the scope of the window or control they are
    /// in), read each time they are used so that a change of theme needs nothing but a repaint.
    /// </summary>
    /// <remarks>
    /// Read inside a paint handler the toolkit has already entered the control's scope; read anywhere
    /// else (to give a text box its colours), wrap the read in <see cref="Enter"/>.
    /// </remarks>
    internal static class ChromePalette
    {
        private static Color Token(Color c) => ChromeColors.FromToken(c);

        /// <summary>The background.</summary>
        internal static Color Surface => Token(Theme.BackgroundColor);

        /// <summary>The ground behind the pages, a shade off <see cref="Surface"/> so that bars and panels stand on it.</summary>
        internal static Color Ground => ChromeColors.IsDarkTheme ? Blend(Surface, Color.Black, 0.3f) : Blend(Surface, Color.Black, 0.06f);

        /// <summary>A field's background (a text box, a drop-down).</summary>
        internal static Color Field => Token(Theme.ControlLowColor);

        /// <summary>The lines between the header, the sections and the fields' outline.</summary>
        internal static Color Border => Token(Theme.BorderMidColor);

        /// <summary>Text and pictures.</summary>
        internal static Color Text => Token(Theme.ForegroundColor);

        /// <summary>
        /// The labels, the breadcrumb, the item's name: the text colour a third of the way to the
        /// background, quieter than the values yet well readable in a light theme and a dark one alike
        /// (the theme's disabled colour is meant to look unavailable, which these are not).
        /// </summary>
        internal static Color SecondaryText => Blend(Text, Surface, 0.32f);

        /// <summary>Text of something that cannot be used right now.</summary>
        internal static Color DisabledText => Token(Theme.ForegroundDisabledColor);

        /// <summary>Behind a button under the pointer, and the track of the Common | All switch.</summary>
        internal static Color Hover => Blend(Surface, Text, 0.08f);

        /// <summary>The accent: the "fx" of an expression, a switch that is on, the outline of a focused field.</summary>
        internal static Color Accent => Token(Theme.AccentColor);

        /// <summary>Behind a toggle that is on (Bold, an alignment).</summary>
        internal static Color Selected => Blend(Surface, Accent, 0.22f);

        /// <summary>The colour of an accent drawn as text or lines: the accent, or the text colour where the accent would not read on the background.</summary>
        internal static Color AccentText => Contrast(Accent, Surface) >= 4.5f ? Accent : Blend(Accent, Text, 0.6f);

        /// <summary>
        /// A fill of the accent to write on (see <see cref="OnAccent"/>): the accent itself, or a little
        /// darker when white would otherwise not quite read on it.
        /// </summary>
        internal static Color AccentFill
        {
            get
            {
                Color accent = Accent;
                if (Contrast(Color.White, accent) < 3f)
                    return accent;      // a light accent: written on in black
                float darker = 0f;
                while (Contrast(Color.White, Blend(accent, Color.Black, darker)) < 4.5f)
                    darker += 0.04f;
                return Blend(accent, Color.Black, darker);
            }
        }

        /// <summary>Text on <see cref="AccentFill"/>.</summary>
        internal static Color OnAccent => Contrast(Color.White, Accent) >= 3f ? Color.White : Color.Black;

        /// <summary>A colour <paramref name="amount"/> of the way from one to another.</summary>
        internal static Color Blend(Color from, Color to, float amount)
        {
            amount = Math.Clamp(amount, 0f, 1f);
            return Color.FromArgb(
                255,
                (int)Math.Round(from.R + (to.R - from.R) * amount),
                (int)Math.Round(from.G + (to.G - from.G) * amount),
                (int)Math.Round(from.B + (to.B - from.B) * amount));
        }

        /// <summary>The WCAG contrast ratio of two colours (1 to 21).</summary>
        internal static float Contrast(Color a, Color b)
        {
            float la = Luminance(a), lb = Luminance(b);
            return (Math.Max(la, lb) + 0.05f) / (Math.Min(la, lb) + 0.05f);
        }

        private static float Luminance(Color c)
        {
            static float Channel(int v)
            {
                float s = v / 255f;
                return s <= 0.03928f ? s / 12.92f : MathF.Pow((s + 0.055f) / 1.055f, 2.4f);
            }
            return 0.2126f * Channel(c.R) + 0.7152f * Channel(c.G) + 0.0722f * Channel(c.B);
        }

        /// <summary>The theme a control is painted in: its own scope, an ancestor's, its window's; null for the application's.</summary>
        internal static ThemeScope ScopeOf(Control control)
        {
            for (Control c = control; c != null; c = c.Parent)
            {
                if (c.ThemeScope != null)
                    return c.ThemeScope;
            }
            return control?.FindForm()?.ThemeScope;
        }

        /// <summary>Has the theme reads that follow see the theme a control is painted in, until disposed.</summary>
        internal static IDisposable Enter(Control control) => ScopeOf(control)?.Enter();

        /// <summary>A text font at a size and style, in the family of a control's font.</summary>
        internal static Font FontOf(Control control, float pixels, FontStyle style = FontStyle.Regular) =>
            new Font(control.Font.FontFamily, pixels, style, GraphicsUnit.Pixel);

        /// <summary>
        /// The font of names and expressions. The toolkit offers no weight between regular and bold, nor a
        /// guaranteed monospace family; its generic monospace one is used, which falls back where it is missing.
        /// </summary>
        internal static Font MonospaceFont(float pixels) =>
            new Font(Majorsilence.Forms.Drawing.FontFamily.GenericMonospace, pixels, FontStyle.Regular, GraphicsUnit.Pixel);

        /// <summary>How many device pixels a logical one is where a control is shown.</summary>
        internal static float Scale(Control control) => control.LogicalToDeviceUnits(1000) / 1000f;
    }
}
