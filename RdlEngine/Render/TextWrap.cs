using System;
using System.Collections.Generic;

namespace Majorsilence.Reporting.Rdl
{
    /// <summary>
    /// How a text box's text is broken into lines: at its line breaks, and each paragraph that does
    /// not fit wrapped at its spaces, a word wider than the line broken between its letters. The PDF
    /// renderer draws the lines this way, and a growing box is measured this way, so that it grows by
    /// the lines it draws and no others.
    /// </summary>
    internal static class TextWrap
    {
        // A line over its width by less than this fits. Sizes were once kept to the hundredth of a
        // millimetre, 0.028pt, and a width written to fit its text to a hair was read a hair wider as
        // often as not; read as written, such a line would break.
        private const float Slack = 0.02f;

        /// <summary>
        /// Wraps one paragraph at its spaces to <paramref name="maxWidth"/>: a word goes on the line
        /// when the line with it, measured without the space after it, still fits. A word wider than
        /// <paramref name="maxWidth"/> starts a line and is broken after the last letter that fits,
        /// its rest carried to the next line, where the words after it follow it as usual; with
        /// <paramref name="breakWords"/> false it has a line of its own, whole.
        /// The spaces a paragraph starts with - an indent, or the spaces a tab became
        /// (Textbox.ExpandTabs) - stay in front of its first word when that word fits after them.
        /// They were taken as empty words and dropped, so a signature set in from the margin by
        /// tabs printed at the margin as soon as its paragraph wrapped.
        /// </summary>
        internal static void WrapParagraph(string text, float maxWidth, Func<string, float> width, List<string> output,
            bool breakWords = true)
        {
            string[] words = text.Split(' ');
            string current = null;      // the line being built; the candidate (line + " " + word) is the only string made per word
            int indent = 0;             // the paragraph's leading spaces, while its first word is still to come

            foreach (string word in words)
            {
                if (current == null && word.Length == 0)
                {
                    indent++;
                    continue;
                }
                if (current == null && indent > 0)
                {
                    string indented = new string(' ', indent) + word;
                    indent = 0;
                    if (width(indented) <= maxWidth + Slack)
                    {
                        current = indented;
                        continue;
                    }
                }
                if (string.IsNullOrEmpty(current))
                {
                    current = breakWords ? BreakWord(word, maxWidth, width, output) : word;
                }
                else
                {
                    string candidate = current + " " + word;
                    if (width(candidate) <= maxWidth + Slack)
                    {
                        current = candidate;
                    }
                    else
                    {
                        output.Add(current);
                        current = breakWords ? BreakWord(word, maxWidth, width, output) : word;
                    }
                }
            }
            if (!string.IsNullOrEmpty(current))
                output.Add(current);
        }

        // A word that starts a line, as it goes on it: whole when it fits, and otherwise, as Crystal
        // and SSRS print one wider than the line, the most of it that fits on each line in turn,
        // those lines added to output and what is left of it returned.
        private static string BreakWord(string word, float maxWidth, Func<string, float> width, List<string> output)
        {
            while (word.Length > 1 && width(word) > maxWidth + Slack)
            {
                int fit = FittingPrefix(word, maxWidth, width);
                if (fit >= word.Length)
                    break;
                // A hyphen inside the part that fits is a better break than cutting the word.
                int cut = fit;
                for (int i = Math.Min(fit, word.Length - 1) - 1; i > 0; i--)
                {
                    if (word[i] == '-')
                    {
                        cut = i + 1;
                        break;
                    }
                }
                output.Add(word.Substring(0, cut));
                word = word.Substring(cut);
            }
            return word;
        }

        /// <summary>
        /// The length of the longest start of <paramref name="word"/>, itself wider than
        /// <paramref name="maxWidth"/>, that fits it, and at least one character, so that a line too
        /// narrow for a single letter still holds one. A pair of surrogates is never parted.
        /// </summary>
        internal static int FittingPrefix(string word, float maxWidth, Func<string, float> width)
        {
            // A start of the word is never narrower than a shorter one, so the longest that fits is
            // found by halving: low fits (or is the one character every line takes), high does not.
            int low = 1, high = word.Length;
            while (high - low > 1)
            {
                int mid = low + (high - low) / 2;
                if (width(word.Substring(0, mid)) <= maxWidth + Slack)
                    low = mid;
                else
                    high = mid;
            }
            if (low < word.Length && char.IsHighSurrogate(word[low - 1]) && char.IsLowSurrogate(word[low]))
                low = low > 1 ? low - 1 : low + 1;
            return low;
        }

        /// <summary>
        /// The number of lines <paramref name="text"/> is drawn in at <paramref name="maxWidth"/>: a
        /// line for each paragraph that fits, the spaces ending it left out, and the lines
        /// <see cref="WrapParagraph"/> makes of one that does not.
        /// </summary>
        internal static int LineCount(string text, float maxWidth, Func<string, float> width)
        {
            text = Textbox.LineBreaksAsLineFeeds(text ?? "");
            if (text.IndexOf('\n') < 0 && FitsOnALine(text, maxWidth, width, out _))
                return 1;           // the usual box: one line that fits

            int lines = 0;
            List<string> wrapped = null;
            foreach (string paragraph in text.Split('\n'))
            {
                if (FitsOnALine(paragraph, maxWidth, width, out string line))
                {
                    lines++;
                    continue;
                }
                wrapped ??= new List<string>();
                wrapped.Clear();
                WrapParagraph(line, maxWidth, width, wrapped);
                lines += Math.Max(1, wrapped.Count);
            }
            return lines;
        }

        private static bool FitsOnALine(string paragraph, float maxWidth, Func<string, float> width, out string line)
        {
            line = paragraph.Length > 0 && paragraph[paragraph.Length - 1] == ' ' ? paragraph.TrimEnd(' ') : paragraph;
            return line.Length == 0 || width(line) <= maxWidth + Slack;
        }
    }
}
