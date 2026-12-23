// SPDX-License-Identifier: MIT OR Apache-2.0 OR BSD-3-Clause
// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>

using System;

namespace Majorsilence.Pdf
{
    /// <summary>
    /// Immutable description of how a line or shape outline is drawn.
    /// Every <c>With*</c> method returns a new instance; the original is unchanged.
    /// </summary>
    /// <example>
    /// <code>
    /// var thin  = StrokeStyle.Default;
    /// var thick = StrokeStyle.Default.WithWidth(3).WithColor(PdfColor.Red);
    /// var dash  = StrokeStyle.Default.WithWidth(0.5f).Dashed();
    /// </code>
    /// </example>
    public sealed class StrokeStyle
    {
        public float     Width     { get; private set; } = 1f;
        public PdfColor  Color     { get; private set; } = PdfColor.Black;
        public LineStyle LineStyle { get; private set; } = LineStyle.Solid;
        /// <summary>The lengths in points of a <see cref="Pdf.LineStyle.Dashed"/> line's dashes and gaps.</summary>
        public (float Dash, float Gap) DashPattern { get; private set; } = (6f, 3f);
        /// <summary>Stroke opacity: 0.0 = fully transparent, 1.0 = fully opaque (default).</summary>
        public float     Opacity   { get; private set; } = 1f;

        private StrokeStyle() { }

        // Lengths are written to three decimals, and a dash array of zeros is not valid.
        internal static (float Dash, float Gap) CheckedDashes(float dash, float gap)
        {
            if (!(dash >= 0.001f) || float.IsInfinity(dash))
                throw new ArgumentOutOfRangeException(nameof(dash), "A dash must be a finite length of at least 0.001.");
            if (!(gap >= 0.001f) || float.IsInfinity(gap))
                throw new ArgumentOutOfRangeException(nameof(gap), "A gap must be a finite length of at least 0.001.");
            return (dash, gap);
        }

        /// <summary>1 pt solid black line.</summary>
        public static StrokeStyle Default { get; } = new StrokeStyle();

        private StrokeStyle Clone() => (StrokeStyle)MemberwiseClone();

        public StrokeStyle WithWidth(float width)        { var s = Clone(); s.Width     = width;  return s; }
        public StrokeStyle WithColor(PdfColor color)     { var s = Clone(); s.Color     = color;  return s; }
        public StrokeStyle WithLineStyle(LineStyle style) { var s = Clone(); s.LineStyle = style;  return s; }
        /// <summary>The same style with a <see cref="Pdf.LineStyle.Dashed"/> line's dashes and gaps of these lengths, in points.</summary>
        /// <exception cref="ArgumentOutOfRangeException">A length is not finite, or is under 0.001, which a PDF writes as 0.</exception>
        public StrokeStyle WithDashPattern(float dash, float gap) { var s = Clone(); s.DashPattern = CheckedDashes(dash, gap); return s; }
        public StrokeStyle Solid()                       { var s = Clone(); s.LineStyle = Pdf.LineStyle.Solid;  return s; }
        public StrokeStyle Dashed()                      { var s = Clone(); s.LineStyle = Pdf.LineStyle.Dashed; return s; }
        public StrokeStyle Dotted()                      { var s = Clone(); s.LineStyle = Pdf.LineStyle.Dotted; return s; }
        /// <summary>Set stroke opacity (0 = transparent, 1 = opaque).</summary>
        public StrokeStyle WithOpacity(float opacity)
        { var s = Clone(); s.Opacity = opacity < 0f ? 0f : opacity > 1f ? 1f : opacity; return s; }
    }
}
