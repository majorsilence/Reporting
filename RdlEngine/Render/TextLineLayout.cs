using System;
using System.Collections.Generic;
using Draw2 = Majorsilence.Forms.Drawing;

namespace Majorsilence.Reporting.Rdl
{
    /// <summary>
    /// Lays a plain text box's value into the lines the report measured it in, so graphics
    /// renderers (TIFF/PNG/SVG and the viewers) draw the same ascent-and-descent pitch as
    /// Style.WrappedHeight and the PDF renderer, rather than the graphics library's own line gap.
    /// </summary>
    public static class TextLineLayout
    {
        /// <summary>
        /// The lines of <paramref name="text"/> at <paramref name="wrapPoints"/> points wide,
        /// broken as <see cref="TextWrap"/> breaks them. <paramref name="pointsPerUnit"/> converts
        /// SetPageUnit(Point) graphics (1) or Pixel graphics (72/DpiX) to points.
        /// </summary>
        public static List<string> Lines(string text, float wrapPoints, StyleInfo si, Draw2.Graphics g,
            Draw2.Font font, bool noWrap, bool kerning, string unkerned, float pointsPerUnit) =>
            Lines(text, wrapPoints, si, g, font, noWrap, kerning, unkerned, pointsPerUnit, 0);

        public static List<string> Lines(string text, float wrapPoints, StyleInfo si, Draw2.Graphics g,
            Draw2.Font font, bool noWrap, bool kerning, string unkerned, float pointsPerUnit, int stretchUnits)
        {
            var output = new List<string>();
            if (text == null)
                return output;
            string value = Textbox.LineBreaksAsLineFeeds(text);
            var drawn = RenderPdf_Raw.DrawnFont(si.FontFamily ?? "", si.IsFontBold(), si.FontStyle == FontStyleEnum.Italic);
            bool useDrawn = drawn != null && Style.HasEveryCharacter(drawn, value);
            Func<string, float> width = useDrawn
                ? line => stretchUnits > 0
                    ? drawn.GetStretchWidthPoint(line, si.FontSize, stretchUnits, false)
                    : drawn.GetWidthPoint(line, si.FontSize, kerning, unkerned)
                : line => g.MeasureRunWidth(line, font) * pointsPerUnit;
            bool wrap = !noWrap && wrapPoints > 0;
            foreach (string paragraph in value.Split('\n'))
            {
                if (paragraph.Length == 0)
                {
                    output.Add(string.Empty);
                    continue;
                }
                if (!wrap)
                {
                    output.Add(paragraph);
                    continue;
                }
                string fitted = paragraph.Length > 0 && paragraph[paragraph.Length - 1] == ' '
                    ? paragraph.TrimEnd(' ')
                    : paragraph;
                if (fitted.Length == 0 || width(fitted) <= wrapPoints + 0.02f)
                {
                    output.Add(paragraph);
                    continue;
                }
                int before = output.Count;
                TextWrap.WrapParagraph(paragraph, wrapPoints, width, output);
                if (output.Count == before)
                    output.Add(paragraph);
            }
            if (output.Count == 0)
                output.Add(string.Empty);
            return output;
        }

        /// <summary>The distance between successive lines, in points, of <paramref name="si"/>.</summary>
        public static float PitchPoints(StyleInfo si)
        {
            if (si.LineHeight > 0)
                return si.LineHeight;
            var drawn = RenderPdf_Raw.DrawnFont(si.FontFamily ?? "", si.IsFontBold(), si.FontStyle == FontStyleEnum.Italic);
            float perPoint = drawn != null && drawn.UnitsPerEm > 0
                ? (float) (drawn.Ascender - drawn.Descender) / drawn.UnitsPerEm
                : 0.905f + 0.212f;
            return si.FontSize * perPoint;
        }
    }
}
