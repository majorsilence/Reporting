using System;
using System.Collections.Generic;
using System.Text;

namespace Majorsilence.Reporting.Rdl
{
    /// <summary>
    /// Breaks the lines of a box's html text by the character widths its report brings (see
    /// <see cref="LineBreakFont"/>), each run in its own font. The box's
    /// <c>&lt;LineBreaks Font="F" Width="663" UnitsPerInch="600"/&gt;</c> names the font of text that
    /// asks for no other, a run in another asks for it with
    /// <c>&lt;span style="line-break-font:G"&gt;</c>, and UnitsPerInch turns the margins, indents and
    /// tab stops, which are lengths, into the units the widths are in. A line breaks at its spaces,
    /// whatever tags are beside them: fitted a piece at a time, as html text is without these, a
    /// full stop after a bold word can start a line on its own.
    /// </summary>
    internal sealed class HtmlLineBreaks
    {
        /// <summary>Where a line ends and its paragraph goes on, among the lexer's tokens (see <see cref="Break"/>).</summary>
        internal static readonly string LineEnd = PageTextHtmlLexer.HTMLCMD + "<line-end>";

        private readonly Func<string, LineBreakFont> _fontOf;
        private readonly string _font;
        private readonly int _width;
        private readonly float _unitsPerPoint;

        internal HtmlLineBreaks(Func<string, LineBreakFont> fontOf, string font, int width, int unitsPerInch)
        {
            _fontOf = fontOf;
            _font = font;
            _width = width;
            _unitsPerPoint = unitsPerInch / 72f;
        }

        // A character of a paragraph: its font, null where the report has none of that name, and the
        // token and the place in it that it comes from.
        private readonly record struct Letter(char Char, LineBreakFont Font, int Token, int Offset)
        {
            internal bool IsSpace => Char == ' ' || Char == PageTextHtmlLexer.NBSP;
        }

        // The margins of a paragraph and its first line's indent from the left one, in points.
        private readonly record struct Margins(float Left, float Right, float First);

        /// <summary>
        /// The tokens of a text with <see cref="LineEnd"/> before each word that starts a line its
        /// paragraph goes on to, and without the spaces the line before it breaks at. Null when the
        /// lines are the drawn font's to break: a character has no width, or the text has a list,
        /// whose numbers and bullets are not among the tokens.
        /// </summary>
        internal List<string> Break(List<string> tokens, float tabStopInterval)
        {
            var fonts = new Stack<LineBreakFont>();
            fonts.Push(_fontOf(_font));
            var paragraph = new List<Letter>();
            var starts = new HashSet<(int, int)>();     // the letters that start such a line
            var dropped = new HashSet<(int, int)>();    // the spaces before them
            var margins = new Margins();
            for (int t = 0; t < tokens.Count; t++)
            {
                string token = tokens[t];
                if (token == PageTextHtmlLexer.WHITESPACE)
                {
                    if (paragraph.Count > 0)            // html has no space at a paragraph's start
                        paragraph.Add(new Letter(' ', fonts.Peek(), t, 0));
                    continue;
                }
                bool end = token == PageTextHtmlLexer.EOF;
                if (!end && token[0] != PageTextHtmlLexer.HTMLCMD)
                {
                    for (int i = 0; i < token.Length; i++)
                        paragraph.Add(new Letter(token[i], fonts.Peek(), t, i));
                    continue;
                }
                string tag = end ? "" : token.Substring(1, Math.Min(token.Length - 1, 10)).ToLowerInvariant();
                if (tag.StartsWith("<ol") || tag.StartsWith("<ul") || tag.StartsWith("<li"))
                    return null;
                bool division = tag.StartsWith("<div") || tag == "</div>";
                if (end || division || tag.StartsWith("<br") || tag.StartsWith("<hr") || tag.StartsWith("<p") || tag.StartsWith("<img"))
                {
                    if (!BreakParagraph(paragraph, margins, tabStopInterval, starts, dropped))
                        return null;
                    paragraph.Clear();
                    margins = margins with { First = 0 };
                    if (division)
                    {
                        string style = PageTextHtml.StyleOf(token.Substring(1));
                        margins = new Margins(PageTextHtml.StylePoints(style, "margin-left"),
                            PageTextHtml.StylePoints(style, "margin-right"), PageTextHtml.StylePoints(style, "text-indent"));
                    }
                }
                else if (tag.StartsWith("<tab"))
                    paragraph.Add(new Letter('\t', null, t, 0));
                else if (tag.StartsWith("<span"))
                    fonts.Push(PageTextHtml.StyleValue(PageTextHtml.StyleOf(token.Substring(1)), "line-break-font") is { } name
                        ? _fontOf(name) : fonts.Peek());
                else if (tag == "</span>" && fonts.Count > 1)
                    fonts.Pop();
            }
            return starts.Count == 0 ? tokens : WithLineEnds(tokens, starts, dropped);
        }

        private int Units(float points) => (int) Math.Round(points * _unitsPerPoint, MidpointRounding.AwayFromZero);

        // Finds the letters that start each of the paragraph's lines but its first; false when a width
        // is not known. A line holds the words that end within the width less the right margin, and
        // the spaces it breaks at are on neither line. A word wider than a line starts one and is
        // broken after the last letter that fits, as in plain text (TextWrap).
        private bool BreakParagraph(List<Letter> text, Margins margins, float tabStopInterval,
            HashSet<(int, int)> starts, HashSet<(int, int)> dropped)
        {
            int room = _width - Units(margins.Right), left = Units(margins.Left);
            int x = Math.Max(0, Units(margins.Left + margins.First));
            for (int start = 0; start < text.Count; x = left)
            {
                int word = -1, spaces = -1;     // the last word the line may break before, and where the spaces before it start
                int run = -1;                   // where the spaces being read start
                bool breakable = false;         // whether html may break at one of them
                int i = start;
                for (; i < text.Count; i++)
                {
                    Letter c = text[i];
                    bool after = i > start;
                    if (c.Char == '\t')
                    {
                        x = NextStop(x, left, tabStopInterval);
                        continue;
                    }
                    if (c.Font?.WidthOf(Plain(c), after && text[i - 1].Font == c.Font ? Plain(text[i - 1]) : '\0') is not int width)
                    {
                        // A bullet in a font with no widths, hung left of the margin, is taken to
                        // end before the tab that takes the text to the margin.
                        int tab = start == 0 && margins.First < 0 ? text.FindIndex(i, l => l.Char == '\t') : -1;
                        if (tab < 0)
                            return false;
                        i = tab - 1;
                        continue;
                    }
                    x += width;
                    if (c.IsSpace)
                    {
                        if (!after || !text[i - 1].IsSpace)
                        {
                            run = i;
                            breakable = false;
                        }
                        breakable |= c.Char == ' ';
                        continue;
                    }
                    if (after && text[i - 1].Char == '\t')
                        word = spaces = i;
                    else if (after && text[i - 1].IsSpace && breakable && run > start)
                        (word, spaces) = (i, run);
                    if (x > room)
                        break;
                }
                if (i >= text.Count)
                    return true;
                if (word < 0)
                    word = spaces = Math.Max(i, start + 1);
                if (word >= text.Count)
                    return true;
                for (int s = spaces; s < word; s++)
                    dropped.Add((text[s].Token, text[s].Offset));
                starts.Add((text[word].Token, text[word].Offset));
                start = word;
            }
            return true;
        }

        private static char Plain(Letter c) => c.IsSpace ? ' ' : c.Char;

        // Where a tab at x goes, as PageTextHtml sets it: the next stop, or the left margin where the
        // line is still left of it.
        private int NextStop(int x, int left, float interval)
        {
            int stop = Units(interval);
            for (int n = 2; stop <= x && interval > 0; n++)
                stop = Units(n * interval);
            return x < left && left < stop ? left : stop;
        }

        private static List<string> WithLineEnds(List<string> tokens, HashSet<(int, int)> starts, HashSet<(int, int)> dropped)
        {
            var result = new List<string>(tokens.Count + starts.Count);
            var piece = new StringBuilder();
            for (int t = 0; t < tokens.Count; t++)
            {
                string token = tokens[t];
                if (token[0] == PageTextHtmlLexer.HTMLCMD || token == PageTextHtmlLexer.EOF)
                {
                    result.Add(token);
                    continue;
                }
                piece.Clear();
                for (int i = 0; i < token.Length; i++)
                {
                    if (starts.Contains((t, i)))
                    {
                        if (piece.Length > 0)
                            result.Add(piece.ToString());
                        piece.Clear();
                        result.Add(LineEnd);
                    }
                    if (!dropped.Contains((t, i)))
                        piece.Append(token[i]);
                }
                if (piece.Length > 0)
                    result.Add(piece.ToString());
            }
            return result;
        }
    }
}
