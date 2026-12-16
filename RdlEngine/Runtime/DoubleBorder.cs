using System;

namespace Majorsilence.Reporting.Rdl
{
    /// <summary>
    /// The two lines of a Double border. As in CSS, which the HTML renderer writes, its
    /// BorderWidth is that of the whole: two lines a third of it wide, a third apart, centred on
    /// the edge. One under a point and a half wide is drawn as a single line, as its two lines
    /// would be too fine to tell apart.
    /// </summary>
    public static class DoubleBorder
    {
        /// <summary>The narrowest Double border, in points, drawn as two lines.</summary>
        public const float MinimumWidth = 1.5f;

        /// <summary>
        /// The width of each of the two lines and how far each lies to the side of the edge
        /// (<paramref name="dx"/>, <paramref name="dy"/>; one line is moved by it, the other by
        /// its opposite), for a horizontal or vertical edge. False when the border is drawn as
        /// one line.
        /// </summary>
        public static bool TrySplit(BorderStyleEnum style, float width, float x, float y, float x2, float y2,
            out float lineWidth, out float dx, out float dy)
        {
            lineWidth = width / 3;
            bool vertical = Math.Abs(x2 - x) < Math.Abs(y2 - y);
            dx = vertical ? lineWidth : 0;
            dy = vertical ? 0 : lineWidth;
            return style == BorderStyleEnum.Double && width >= MinimumWidth;
        }
    }
}
