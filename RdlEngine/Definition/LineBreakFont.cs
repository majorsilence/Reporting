using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;

namespace Majorsilence.Reporting.Rdl
{
    /// <summary>
    /// Character widths a report brings to say where its lines break, apart from the font they are
    /// drawn in. A report's
    /// <code>
    /// &lt;Custom&gt;&lt;LineBreakFont Name="F"&gt;
    ///   &lt;Width Units="6" Characters="abc"/&gt; ... &lt;Kern Units="-1" Pairs="ToVA"/&gt; ...
    /// &lt;/LineBreakFont&gt;&lt;/Custom&gt;
    /// </code>
    /// gives each character's width, and what each pair of neighbours is moved by, in whole units of
    /// the report's choosing, and a textbox's
    /// <c>&lt;Custom&gt;&lt;LineBreaks Font="F" Width="663"/&gt;&lt;/Custom&gt;</c> breaks its value into lines
    /// of at most that many of the units. Crystal Reports breaks a line by GDI's hinted advances, whole
    /// pixels of the device it formats for, each glyph rounded its own way, so two names the drawn
    /// font sets equally wide can fall on either side of a box's edge: no padding or inset of the
    /// box says which of them goes on to a second line.
    /// </summary>
    internal sealed class LineBreakFont
    {
        private readonly Dictionary<char, int> _widths = new Dictionary<char, int>();
        private readonly Dictionary<(char, char), int> _kerns = new Dictionary<(char, char), int>();

        private LineBreakFont()
        {
        }

        /// <summary>The LineBreakFont elements of a report's Custom element, by name; null when it has none.</summary>
        internal static Dictionary<string, LineBreakFont> FontsOf(XmlNode custom)
        {
            Dictionary<string, LineBreakFont> fonts = null;
            foreach (XmlNode node in custom.ChildNodes)
            {
                if (node.Name != "LineBreakFont" || node.Attributes?["Name"]?.Value is not { Length: > 0 } name)
                    continue;
                var font = new LineBreakFont();
                foreach (XmlNode child in node.ChildNodes)
                {
                    if (!TryUnits(child, "Units", out int units))
                        continue;
                    if (child.Name == "Width")
                    {
                        foreach (char c in child.Attributes["Characters"]?.Value ?? "")
                            font._widths[c] = units;
                    }
                    else if (child.Name == "Kern")
                    {
                        string pairs = child.Attributes["Pairs"]?.Value ?? "";
                        for (int i = 0; i + 1 < pairs.Length; i += 2)
                            font._kerns[(pairs[i], pairs[i + 1])] = units;
                    }
                }
                (fonts ??= new Dictionary<string, LineBreakFont>())[name] = font;
            }
            return fonts;
        }

        internal static bool TryUnits(XmlNode node, string attribute, out int units)
        {
            units = 0;
            return int.TryParse(node.Attributes?[attribute]?.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out units);
        }

        /// <summary>
        /// The text with a line feed wherever a line of at most <paramref name="width"/> units ends,
        /// broken as <see cref="TextWrap"/> breaks a box's text. Null when the text has a character
        /// the font gives no width for, whose lines are then the drawn font's to break.
        /// </summary>
        internal string Break(string text, int width)
        {
            foreach (char c in text)
                if (c != '\n' && !_widths.ContainsKey(c))
                    return null;
            StringBuilder result = null;
            List<string> lines = null;
            string[] paragraphs = text.Split('\n');
            for (int i = 0; i < paragraphs.Length; i++)
            {
                string line = paragraphs[i].TrimEnd(' ');
                bool fits = WidthOf(line) <= width;
                if (fits && result == null)
                    continue;       // the usual text: lines that all fit are left as they are
                if (result == null)
                {
                    result = new StringBuilder(text.Length + 8);
                    for (int j = 0; j < i; j++)
                        result.Append(paragraphs[j]).Append('\n');
                }
                else
                    result.Append('\n');
                if (fits)
                {
                    result.Append(paragraphs[i]);
                    continue;
                }
                (lines ??= new List<string>()).Clear();
                TextWrap.WrapParagraph(line, width, s => WidthOf(s), lines);
                result.Append(string.Join("\n", lines));
            }
            return result == null ? text : result.ToString();
        }

        /// <summary>
        /// The character's width after <paramref name="previous"/>, with what the pair of them is
        /// moved by; null when the font gives no width for it.
        /// </summary>
        internal int? WidthOf(char c, char previous) =>
            _widths.TryGetValue(c, out int units) ? units + (_kerns.TryGetValue((previous, c), out int kern) ? kern : 0) : (int?) null;

        private int WidthOf(string line)
        {
            int units = 0;
            for (int i = 0; i < line.Length; i++)
            {
                units += _widths[line[i]];
                if (i > 0 && _kerns.TryGetValue((line[i - 1], line[i]), out int kern))
                    units += kern;
            }
            return units;
        }
    }
}
