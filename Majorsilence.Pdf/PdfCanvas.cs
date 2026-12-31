// SPDX-License-Identifier: MIT OR Apache-2.0 OR BSD-3-Clause
// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>

using System;
using System.Collections.Generic;
using System.Text;
using Majorsilence.Pdf.Internal;
using Majorsilence.Pdf.Text;

namespace Majorsilence.Pdf
{
    /// <summary>
    /// Drawing surface for a single PDF page.  Coordinates are in PDF points (1 pt = 1/72 inch)
    /// with the <b>top-left corner as the origin</b> (Y increases downward), which matches screen
    /// and document conventions.  Internally the canvas converts to PDF's bottom-left system.
    /// All drawing methods return <c>this</c> for fluent chaining.
    /// </summary>
    /// <example>
    /// <code>
    /// PdfDocument.Create()
    ///     .AddPage(PageSizes.A4, canvas =>
    ///     {
    ///         canvas
    ///             .DrawRectangle(20, 20, 200, 40, ShapeStyle.Filled(PdfColor.LightGray))
    ///             .DrawText("Hello, PDF!", 24, 44, TextStyle.Default.WithSize(18));
    ///     })
    ///     .Save("output.pdf");
    /// </code>
    /// </example>
    public sealed partial class PdfCanvas
    {
        private readonly PageData _page;
        private readonly PdfSerializer _ser;
        private readonly FontCache _fontCache;
        private readonly FontRegistry? _registry;
        private readonly ITextShaper? _shaper;
        private StringBuilder Content => _page.Content;
        private int _stateDepth;

        internal PdfCanvas(PageData page, PdfSerializer ser, FontCache fontCache, FontRegistry? registry = null,
            ITextShaper? shaper = null)
        {
            _page = page;
            _ser = ser;
            _fontCache = fontCache;
            _registry = registry;
            _shaper = shaper;
        }

        // ── coordinate helper ─────────────────────────────────────────────────

        // Convert top-left Y to PDF bottom-left Y
        private float PdfY(float y) => _page.Height - y;

        // ── text ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Draw <paramref name="text"/> with its baseline at (<paramref name="x"/>, <paramref name="y"/>).
        /// When a <see cref="FontRegistry"/> is attached and the style's family is registered, the
        /// text is automatically split into per-font segments so that characters missing from the
        /// primary font are rendered with the first fallback font that has a glyph for them.
        /// </summary>
        public PdfCanvas DrawText(string text, float x, float y, TextStyle? style = null)
        {
            if (string.IsNullOrEmpty(text)) return this;
            style ??= TextStyle.Default;

            // ── resolve font source ───────────────────────────────────────────

            // Explicit file path always wins.
			FontSource? primarySource = style.StandardOnly
				? RegisteredFontForStandard(text, style)
				: style.FontFilePath != null
					? FontSource.FromPath(style.FontFilePath)
					: _registry?.Resolve(style.FontFamily, style.IsBold, style.IsItalic);

            // Right-to-left and complex-script text in an embedded font is laid out by the
            // bidirectional algorithm and the shaper (see PdfCanvas.ComplexText.cs). The standard
            // fonts have nothing to shape with: their text is only put in display order.
            List<ComplexItem>? complex = null;
            if (primarySource != null)
            {
                if (NeedsComplexLayout(text, style))
                    complex = LayoutComplex(text, _fontCache.GetOrLoad(primarySource), primarySource, style);
            }
            else if (style.IsRightToLeft || UnicodeBidi.HasRightToLeftOrControls(text))
            {
                text = VisualOrder(text, style);
            }

            if (style.Alignment != TextAlignment.Left)
            {
                float w = complex != null ? ComplexWidth(complex, style) : MeasureTextWidth(text, style);
                if (style.Alignment == TextAlignment.Right) x -= w;
                else x -= w / 2f;
            }

            float pdfY = PdfY(y);
            float r = style.Color.Rf, g = style.Color.Gf, b = style.Color.Bf;
            var sb = Content;

            sb.Append("q\n");

            bool rotated = style.IsVertical || style.IsVerticalDown || style.IsUpsideDown;
            if (style.IsVertical)
                sb.AppendNum(0).Append(" ").AppendNum(1).Append(" ").AppendNum(-1).Append(" ").AppendNum(0).Append(" ").AppendNum(x).Append(" ").AppendNum(pdfY).Append(" cm\n");
            else if (style.IsVerticalDown)
                sb.AppendNum(0).Append(" ").AppendNum(-1).Append(" ").AppendNum(1).Append(" ").AppendNum(0).Append(" ").AppendNum(x).Append(" ").AppendNum(pdfY).Append(" cm\n");
            else if (style.IsUpsideDown)
                sb.AppendNum(-1).Append(" ").AppendNum(0).Append(" ").AppendNum(0).Append(" ").AppendNum(-1).Append(" ").AppendNum(x).Append(" ").AppendNum(pdfY).Append(" cm\n");
            else
                sb.Append("1 0 0 1 0 0 cm\n");

            sb.AppendNum(r).Append(" ").AppendNum(g).Append(" ").AppendNum(b).Append(" rg\n");

            float totalWidth;

            if (complex != null)
            {
                totalWidth = EmitComplex(sb, complex, x, pdfY, style, rotated);
            }
            else if (primarySource != null)
            {
                // ── TTF path (explicit file or registry family) ───────────────
                var primaryTtf = _fontCache.GetOrLoad(primarySource);

                // Registry fallbacks not already used as primary; none are loaded when the
                // primary font covers the whole string.
                var fallbacks = LoadFallbacks(text, primaryTtf, primarySource, style);

                // Segment text so each run uses the first font that has every glyph.
                var segments = fallbacks.Count == 0
                    ? SingleSegment(text, primaryTtf, primarySource)
                    : SegmentByFont(text, primaryTtf, primarySource, fallbacks);

                totalWidth = 0f;
                float cursorX = x;
                bool inBt = false;
                bool slanted = false;

                foreach (var (segText, segTtf, segSrc) in segments)
                {
                    if (segTtf.IsColorBitmapOnly && !rotated)
                    {
                        // Close any open BT block before emitting image XObjects.
                        if (inBt) { sb.Append("ET\n"); inBt = false; }

                        float ptPerPx = style.FontSize / (float)segTtf.ColorBitmapPpem;

                        for (int si = 0; si < segText.Length; )
                        {
                            int cp;
                            int consumed = 1;
                            if (char.IsHighSurrogate(segText[si]) && si + 1 < segText.Length
                                && char.IsLowSurrogate(segText[si + 1]))
                            {
                                cp = char.ConvertToUtf32(segText[si], segText[si + 1]);
                                consumed = 2;
                            }
                            else cp = segText[si];
                            si += consumed;

                            ushort gid = segTtf.GetGlyphId(cp);
                            float advPt = segTtf.GetAdvanceWidth(gid) / (float)segTtf.UnitsPerEm * style.FontSize;

                            string imgKey = segSrc.CacheKey + ":glyph:" + gid;
                            var img = _ser.FindImage(imgKey);
                            if (img == null
                                && segTtf.TryGetGlyphPng(gid, out var pngBytes,
                                    out byte gw, out byte gh, out sbyte bx, out sbyte by))
                            {
                                if (PngDecoder.TryDecode(pngBytes, out var rgba, out int pw, out int ph))
                                    img = _ser.GetOrAddRgbaImage(imgKey, rgba, pw, ph);
                            }

                            if (img != null)
                            {
                                byte gw2, gh2; sbyte bx2, by2;
                                segTtf.TryGetGlyphPng(gid, out _, out gw2, out gh2, out bx2, out by2);

                                float imgW = gw2 * ptPerPx;
                                float imgH = gh2 * ptPerPx;
                                float imgX = cursorX + bx2 * ptPerPx;
                                // PDF bottom-left of image: baseline is pdfY, top of image is (pdfY + by2*ptPerPx)
                                float imgPdfBottom = pdfY + (by2 * ptPerPx) - imgH;

                                sb.Append("q\n");
                                sb.AppendNum(imgW).Append(" 0 0 ").AppendNum(imgH).Append(" ").AppendNum(imgX).Append(" ").AppendNum(imgPdfBottom).Append(" cm\n");
                                sb.Append($"/{img.PdfName} Do\n");
                                sb.Append("Q\n");
                            }

                            cursorX   += advPt;
                            totalWidth += advPt;
                        }
                    }
                    else
                    {
                        // Normal outline-font path.
                        // Rotated, the CTM above already places (x, pdfY) at the local origin, so 0 0
                        // anchors the run there -- the same baseline-start convention the horizontal
                        // branch uses. 0 FontSize used to shift the whole run FontSize points off-axis,
                        // landing it FontSize points short of the box it was measured and sized for.
                        PlaceText(sb, rotated ? cursorX - x : cursorX, rotated ? 0 : pdfY,
                            NeedsSlant(style, segTtf), ref inBt, ref slanted);

                        var font = _ser.GetOrAddTtfFont(segSrc.CacheKey, segTtf);
                        sb.Append("/").Append(font.PdfName).Append(" ").AppendNum(style.FontSize).Append(" Tf\n");
                        if (style.Kerning && segTtf.HasKerning)
                            AppendKernedGlyphIds(sb, segText, segTtf, font.UsedGlyphs, style);
                        else
                        {
                            PdfSerializer.AppendGlyphIds(sb, segText, segTtf, font.UsedGlyphs);
                            sb.Append(" Tj\n");
                        }
                        float segW = WidthOf(segTtf, segText, style);
                        cursorX   += segW;
                        totalWidth += segW;
                    }
                }

                if (inBt) sb.Append("ET\n");
            }
            else
            {
                // ── Standard Type-1 font path ─────────────────────────────────
                string stdName = ResolveStandardName(style.FontFamily, style.IsBold, style.IsItalic);
                if (_ser.Conformance != PdfConformance.None)
                    throw new InvalidOperationException(
                        $"PDF/A ({_ser.Conformance}) requires embedded fonts, but '{style.FontFamily}' would be drawn in " +
                        $"the standard font '{stdName}', which is not embedded. Add the family to a FontRegistry or " +
                        "use TextStyle.WithFontFile().");
                var font = _ser.GetOrAddStandardFont(stdName);

                string encoded = EscapeWinAnsi(text, out char? unmappable);
                if (unmappable.HasValue)
                    throw new InvalidOperationException(
                        $"Character U+{(int)unmappable.Value:X4} ('{unmappable.Value}') cannot be rendered " +
                        $"with the standard font '{style.FontFamily}' because it is not in Windows-1252. " +
                        $"Embed a TrueType font via TextStyle.WithFontFile() or add the family to a FontRegistry.");

                sb.Append("BT\n");
                sb.Append("/").Append(font.PdfName).Append(" ").AppendNum(style.FontSize).Append(" Tf\n");
                if (rotated)
                    // See the matching comment in the TTF path above: Td 0 0 anchors at (x, pdfY)
                    // through the vertical CTM, matching the horizontal branch's baseline-start.
                    sb.AppendNum(0).Append(" ").AppendNum(0).Append(" Td\n");
                else
                    sb.AppendNum(x).Append(" ").AppendNum(pdfY).Append(" Td\n");
                sb.Append($"({PdfSerializer.PdfString(encoded)}) Tj\n");
                sb.Append("ET\n");

                totalWidth = MeasureStandardFontWidth(encoded, style);
            }

            // ── decorations ───────────────────────────────────────────────────
            if (style.Decoration != TextDecoration.None)
            {
                float lineY;
                switch (style.Decoration)
                {
                    case TextDecoration.Underline: lineY = pdfY - style.FontSize * 0.1f; break;
                    case TextDecoration.Strikethrough: lineY = pdfY + style.FontSize * 0.3f; break;
                    case TextDecoration.Overline: lineY = pdfY + style.FontSize * 0.9f; break;
                    default: lineY = pdfY; break;
                }
                sb.AppendNum(r).Append(" ").AppendNum(g).Append(" ").AppendNum(b).Append(" RG\n");
                sb.Append("0.5 w\n");
                sb.AppendNum(x).Append(" ").AppendNum(lineY).Append(" m ").AppendNum(x + totalWidth).Append(" ").AppendNum(lineY).Append(" l S\n");
            }

            sb.Append("Q\n");
            return this;
        }

        // Italic text in a font that is not italic: its family has no italic face, or the file named
        // is an upright one. Each font of a run counts on its own, so a fallback font with an italic
        // face is not slanted twice. A colour bitmap glyph has no outline to slant.
        private static bool NeedsSlant(TextStyle style, TrueTypeFont ttf) =>
            style.IsItalic && !ttf.IsItalic && !ttf.IsColorBitmapOnly;

        // Opens the text object at (x, y), or moves the open one there when the slant changes.
        // Slanted text is sheared about its baseline, a third of its height to the right (18.4
        // degrees) as Windows slants a face with no italic; the advances stay the font's own.
        private static void PlaceText(StringBuilder sb, float x, float y, bool slant, ref bool inBt, ref bool slanted)
        {
            if (inBt && slant == slanted) return;
            if (!inBt) sb.Append("BT\n");
            if (slant || inBt)
                sb.Append(slant ? "1 0 0.3333 1 " : "1 0 0 1 ").AppendNum(x).Append(" ").AppendNum(y).Append(" Tm\n");
            else
                sb.AppendNum(x).Append(" ").AppendNum(y).Append(" Td\n");
            inBt = true;
            slanted = slant;
        }

        // ── text box (multi-line wrapping) ────────────────────────────────────

        /// <summary>
        /// Draw <paramref name="text"/> wrapped inside a box whose top-left corner is
        /// (<paramref name="x"/>, <paramref name="y"/>), limited to <paramref name="width"/> and
        /// <paramref name="height"/> in points.  Lines are broken at word boundaries; explicit '\n'
        /// characters force a new line.  The method respects <see cref="TextStyle.Alignment"/>.
        /// </summary>
        /// <param name="lineSpacing">
        /// Line-height multiplier relative to font size (default 1.2 = 20 % leading).
        /// </param>
        /// <returns>
        /// The index of the first character of <paramref name="text"/> that did not fit, or
        /// <c>text.Length</c> when all text was rendered.  Use this to paginate overflow.
        /// </returns>
        public int DrawTextBox(string text, float x, float y, float width, float height,
                               TextStyle? style = null, float lineSpacing = 1.2f)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            style ??= TextStyle.Default;
            style = ResolveStandardFallbackStyle(text, style);

            float lineHeight = style.FontSize * lineSpacing;
            float curY       = y + style.FontSize; // first baseline = top + ascent
            int   pos        = 0;

            while (pos < text.Length)
            {
                if (curY > y + height) break; // next baseline would be outside the box

                int lineEnd = BreakTextLine(text, pos, width, style);

                // Text to draw: strip trailing spaces (but not embedded newlines)
                int drawEnd = lineEnd;
                if (drawEnd > pos && text[drawEnd - 1] == '\n') drawEnd--;
                string line = text.Substring(pos, drawEnd - pos).TrimEnd(' ');

                if (line.Length > 0)
                {
                    float drawX = style.Alignment == TextAlignment.Right  ? x + width
                                : style.Alignment == TextAlignment.Center ? x + width / 2f
                                : x;
                    DrawText(line, drawX, curY, style);
                }

                pos   = lineEnd;
                curY += lineHeight;
            }

            return pos;
        }

        /// <summary>
        /// Returns the approximate height in points needed to render <paramref name="text"/>
        /// in a box of the given <paramref name="width"/> with the given style.
        /// </summary>
        public float MeasureTextBoxHeight(string text, float width, TextStyle? style = null,
                                          float lineSpacing = 1.2f)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            style ??= TextStyle.Default;
            style = ResolveStandardFallbackStyle(text, style);
            float lineHeight = style.FontSize * lineSpacing;
            int lines = 0;
            int pos   = 0;
            while (pos < text.Length)
            {
                pos = BreakTextLine(text, pos, width, style);
                lines++;
            }
            return lines == 0 ? 0 : style.FontSize + (lines - 1) * lineHeight;
        }

        // Returns the exclusive end index of the first line of text starting at `start`
        // that fits within `maxWidth` points.  Hard '\n' characters always terminate a line.
        private int BreakTextLine(string text, int start, float maxWidth, TextStyle style)
        {
            style = ResolveStandardFallbackStyle(text, style);
            int   pos       = start;
            int   lastBreak = -1; // position after last whitespace break
            float lineW     = 0f;

            while (pos < text.Length)
            {
                char c = text[pos];
                if (c == '\n') { pos++; break; } // consume the newline and stop

                float cw = MeasureTextWidth(c.ToString(), style);
                if (style.Kerning && pos > start)   // with the pair it makes with the character before
                    cw = MeasureTextWidth(text.Substring(pos - 1, 2), style) - MeasureTextWidth(text[pos - 1].ToString(), style);
                if (lineW + cw > maxWidth && pos > start)
                    return lastBreak >= start ? lastBreak : pos; // word-break or char-break

                lineW += cw;
                pos++;
                if (c == ' ') lastBreak = pos; // break opportunity is AFTER the space
            }
            return pos;
        }

        // The fallback fonts a string needs. A fallback chain can hold large CJK fonts, so they
        // are only loaded when the primary font lacks a glyph for something in the text.
        // The answer when no fallback font is needed. Shared and never added to: callers only read the result.
        private static readonly List<(TrueTypeFont ttf, FontSource src)> NoFallbacks = new List<(TrueTypeFont, FontSource)>();

        // The last font and text found to cover each other. A cell is measured, wrapped, measured again and drawn
        // with the same string, and scanning every glyph for each of those was most of the work.
        private TrueTypeFont? _coveringFont;
        private string? _coveredText;

        private List<(TrueTypeFont ttf, FontSource src)> LoadFallbacks(
            string text, TrueTypeFont primaryTtf, FontSource primarySrc, TextStyle style)
        {
            if (_registry == null) return NoFallbacks;
            if (ReferenceEquals(primaryTtf, _coveringFont) && ReferenceEquals(text, _coveredText)) return NoFallbacks;
            if (CoversText(primaryTtf, text))
            {
                _coveringFont = primaryTtf;
                _coveredText = text;
                return NoFallbacks;
            }

            var fallbacks = new List<(TrueTypeFont ttf, FontSource src)>();

            foreach (var fbSrc in _registry.GetFallbackSources(style.IsBold, style.IsItalic))
            {
                if (fbSrc.CacheKey == primarySrc.CacheKey) continue;
                fallbacks.Add((_fontCache.GetOrLoad(fbSrc), fbSrc));
            }
            return fallbacks;
        }

        private static bool CoversText(TrueTypeFont font, string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                int cp = text[i];
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    cp = char.ConvertToUtf32(text[i], text[i + 1]);
                    i++;
                }
                if (font.GetGlyphId(cp) == 0) return false;
            }
            return true;
        }

        // Segment text into runs where each run uses the same font.
        // Primary font is tried first; if its glyph ID is 0 the fallbacks are tried in order.
        // One run in one font, which is nearly every string: a reused one-item list instead of a new list and tuple.
        // A canvas is used by one thread and DrawText does not call itself, so the list is free again by the next call.
        private readonly List<(string text, TrueTypeFont ttf, FontSource src)> _singleSegment =
            new List<(string, TrueTypeFont, FontSource)>(1);

        private List<(string text, TrueTypeFont ttf, FontSource src)> SingleSegment(string text, TrueTypeFont ttf, FontSource src)
        {
            _singleSegment.Clear();
            _singleSegment.Add((text, ttf, src));
            return _singleSegment;
        }

        // The width of text in a font. The last answer is kept: a string is measured by the wrap check, again by the
        // layout and again by the draw call, all with the same font, size and string.
        private TrueTypeFont? _widthFont;
        private string? _widthText;
        private float _widthSize;
        private bool _widthKerned;
        private string? _widthUnkerned;
        private int _widthUnits, _widthStretchUnits;
        private float _width;

        private float WidthOf(TrueTypeFont ttf, string text, TextStyle style, int unitsPerInch = 0)
        {
            float size = style.FontSize;
            bool kerning = style.Kerning;
            string? unkerned = style.UnkernedCharacters;
            int stretchUnits = kerning ? style.StretchKerningUnitsPerInch : 0;
            if (ReferenceEquals(ttf, _widthFont) && ReferenceEquals(text, _widthText) && size == _widthSize
                && kerning == _widthKerned && ReferenceEquals(unkerned, _widthUnkerned) && unitsPerInch == _widthUnits
                && stretchUnits == _widthStretchUnits)
                return _width;

            float width = stretchUnits > 0
                ? ttf.GetStretchWidthPoint(text, size, stretchUnits, wholeAdvances: unitsPerInch > 0)
                : ttf.GetWidthPoint(text, size, kerning, unkerned, unitsPerInch);
            _widthFont = ttf;
            _widthText = text;
            _widthSize = size;
            _widthKerned = kerning;
            _widthUnkerned = unkerned;
            _widthUnits = unitsPerInch;
            _widthStretchUnits = stretchUnits;
            _width = width;
            return width;
        }

        // The run as a TJ array: its glyph string is broken wherever the font kerns a pair, and the
        // adjustment written between, in thousandths of an em (a positive number moves the next
        // glyph left), so the run is drawn as wide as GetWidthPoint with kerning measures it.
        // A pair beside one of the unkerned characters (TextStyle.UnkernedCharacters) is not kerned; a style
        // that kerns by the stretch (TextStyle.StretchKerningUnitsPerInch) says what each pair takes instead.
        private static void AppendKernedGlyphIds(StringBuilder sb, string text, TrueTypeFont ttf, HashSet<ushort>? usedGlyphs, TextStyle style)
        {
            string? unkerned = style.UnkernedCharacters;
            int units = style.StretchKerningUnitsPerInch;
            int[]? stretchKerning = units > 0 ? ttf.StretchKerning(text, style.FontSize, units) : null;
            double unitThousandths = units > 0 ? 72000.0 / units / style.FontSize : 0;
            const string Hex = "0123456789ABCDEF";
            double toThousandths = 1000.0 / ttf.UnitsPerEm;
            ushort previous = 0;
            int previousCp = 0;
            sb.Append("[<");
            for (int i = 0; i < text.Length; i++)
            {
                int codePoint, at = i;
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                { codePoint = char.ConvertToUtf32(text[i], text[i + 1]); i++; }
                else codePoint = text[i];
                ushort gid = ttf.GetGlyphId(codePoint);
                usedGlyphs?.Add(gid);
                double kern = units > 0 ? (stretchKerning?[at] ?? 0) * unitThousandths
                    : previous != 0 && !TrueTypeFont.IsUnkerned(unkerned, previousCp, codePoint) ? ttf.GetKerning(previous, gid) * toThousandths : 0;
                if (kern != 0)
                    sb.Append("> ").AppendNum((float)Math.Round(-kern, 2)).Append(" <");
                sb.Append(Hex[(gid >> 12) & 0xF]).Append(Hex[(gid >> 8) & 0xF])
                  .Append(Hex[(gid >> 4) & 0xF]).Append(Hex[gid & 0xF]);
                previous = gid;
                previousCp = codePoint;
            }
            sb.Append(">] TJ\n");
        }

        private static List<(string text, TrueTypeFont ttf, FontSource src)> SegmentByFont(
            string text,
            TrueTypeFont primaryTtf,
            FontSource primarySrc,
            List<(TrueTypeFont ttf, FontSource src)> fallbacks)
        {
            var result = new List<(string, TrueTypeFont, FontSource)>();
            if (fallbacks.Count == 0)
            {
                result.Add((text, primaryTtf, primarySrc));
                return result;
            }

            var curText = new StringBuilder();
            TrueTypeFont curTtf = primaryTtf;
            FontSource curSrc = primarySrc;

            for (int i = 0; i < text.Length; i++)
            {
                int cp;
                int consumed = 1;
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    cp = char.ConvertToUtf32(text[i], text[i + 1]);
                    consumed = 2;
                }
                else
                {
                    cp = text[i];
                }

                // Pick the first font that has a glyph for this codepoint
                TrueTypeFont chosenTtf = primaryTtf;
                FontSource chosenSrc = primarySrc;
                if (primaryTtf.GetGlyphId(cp) == 0)
                {
                    foreach (var (fbTtf, fbSrc) in fallbacks)
                    {
                        if (fbTtf.GetGlyphId(cp) != 0) { chosenTtf = fbTtf; chosenSrc = fbSrc; break; }
                    }
                    // If nothing found, stay with primary (will emit .notdef box)
                }

                if (chosenSrc.CacheKey != curSrc.CacheKey && curText.Length > 0)
                {
                    result.Add((curText.ToString(), curTtf, curSrc));
                    curText.Clear();
                    curTtf = chosenTtf;
                    curSrc = chosenSrc;
                }
                else if (chosenSrc.CacheKey != curSrc.CacheKey)
                {
                    curTtf = chosenTtf;
                    curSrc = chosenSrc;
                }

                for (int k = 0; k < consumed; k++)
                    curText.Append(text[i + k]);
                i += consumed - 1;
            }

            if (curText.Length > 0)
                result.Add((curText.ToString(), curTtf, curSrc));

            return result;
        }

        // ── lines ─────────────────────────────────────────────────────────────

        /// <summary>Draw a straight line from (x1,y1) to (x2,y2).</summary>
        public PdfCanvas DrawLine(float x1, float y1, float x2, float y2, StrokeStyle? style = null)
        {
            style ??= StrokeStyle.Default;
            bool wrap = NeedsWrap(style);
            if (wrap) Content.Append("q\n");
            AppendStrokeState(style);
            Content.AppendNum(x1).Append(" ").AppendNum(PdfY(y1)).Append(" m ").AppendNum(x2).Append(" ").AppendNum(PdfY(y2)).Append(" l S\n");
            ResetDash();
            if (wrap) Content.Append("Q\n");
            return this;
        }

        // ── rectangles ───────────────────────────────────────────────────────

        /// <summary>Draw a rectangle with top-left at (x,y) and given width/height.</summary>
        public PdfCanvas DrawRectangle(float x, float y, float width, float height, ShapeStyle? style = null)
        {
            style ??= ShapeStyle.Stroked(PdfColor.Black);
            bool wrap = NeedsWrap(style);
            if (wrap) Content.Append("q\n");
            AppendShapeState(style);
            float pdfY = PdfY(y + height); // bottom edge in PDF coords
            Content.AppendNum(x).Append(" ").AppendNum(pdfY).Append(" ").AppendNum(width).Append(" ").AppendNum(height).Append(" re\n");
            AppendPaintOp(style);
            ResetDash();
            if (wrap) Content.Append("Q\n");
            return this;
        }

        /// <summary>
        /// Draw a rectangle whose corners are quarter ellipses of the given radii: <paramref name="radiusX"/>
        /// along the top and bottom edges, <paramref name="radiusY"/> along the sides. Each radius is held
        /// to half the rectangle, where the shape becomes an ellipse.
        /// </summary>
        public PdfCanvas DrawRoundedRectangle(float x, float y, float width, float height,
            float radiusX, float radiusY, ShapeStyle? style = null)
        {
            style ??= ShapeStyle.Stroked(PdfColor.Black);
            bool wrap = NeedsWrap(style);
            if (wrap) Content.Append("q\n");
            AppendShapeState(style);
            AppendRoundedRectanglePath(x, y, width, height, radiusX, radiusY);
            Content.Append("h\n");
            AppendPaintOp(style);
            ResetDash();
            if (wrap) Content.Append("Q\n");
            return this;
        }

        private void AppendRoundedRectanglePath(float x, float y, float width, float height, float radiusX, float radiusY)
        {
            float rx = Math.Max(0f, Math.Min(radiusX, width / 2f));
            float ry = Math.Max(0f, Math.Min(radiusY, height / 2f));
            const float k = 0.5522847498f; // bezier circle approximation
            float cx = rx * k, cy = ry * k;
            float left = x, right = x + width, bottom = PdfY(y + height), top = PdfY(y);
            var sb = Content;
            sb.AppendNum(left + rx).Append(" ").AppendNum(bottom).Append(" m\n");
            sb.AppendNum(right - rx).Append(" ").AppendNum(bottom).Append(" l\n");
            sb.AppendNum(right - rx + cx).Append(" ").AppendNum(bottom).Append(" ").AppendNum(right).Append(" ").AppendNum(bottom + ry - cy).Append(" ").AppendNum(right).Append(" ").AppendNum(bottom + ry).Append(" c\n");
            sb.AppendNum(right).Append(" ").AppendNum(top - ry).Append(" l\n");
            sb.AppendNum(right).Append(" ").AppendNum(top - ry + cy).Append(" ").AppendNum(right - rx + cx).Append(" ").AppendNum(top).Append(" ").AppendNum(right - rx).Append(" ").AppendNum(top).Append(" c\n");
            sb.AppendNum(left + rx).Append(" ").AppendNum(top).Append(" l\n");
            sb.AppendNum(left + rx - cx).Append(" ").AppendNum(top).Append(" ").AppendNum(left).Append(" ").AppendNum(top - ry + cy).Append(" ").AppendNum(left).Append(" ").AppendNum(top - ry).Append(" c\n");
            sb.AppendNum(left).Append(" ").AppendNum(bottom + ry).Append(" l\n");
            sb.AppendNum(left).Append(" ").AppendNum(bottom + ry - cy).Append(" ").AppendNum(left + rx - cx).Append(" ").AppendNum(bottom).Append(" ").AppendNum(left + rx).Append(" ").AppendNum(bottom).Append(" c\n");
        }

        // ── ellipses ─────────────────────────────────────────────────────────

        /// <summary>Draw an ellipse bounded by the given rectangle.</summary>
        public PdfCanvas DrawEllipse(float x, float y, float width, float height, ShapeStyle? style = null)
        {
            style ??= ShapeStyle.Stroked(PdfColor.Black);
            bool wrap = NeedsWrap(style);
            if (wrap) Content.Append("q\n");
            AppendShapeState(style);

            float cx = x + width / 2f;
            float cy = PdfY(y + height / 2f);
            float rx = width / 2f;
            float ry = height / 2f;

            // Approximate circle with 4 cubic Bézier segments (κ ≈ 0.5523)
            const float k = 0.5523f;
            var sb = Content;
            sb.AppendNum(cx).Append("        ").AppendNum(cy + ry).Append("  m\n");
            sb.AppendNum(cx + k * rx).Append(" ").AppendNum(cy + ry).Append("  ").AppendNum(cx + rx).Append(" ").AppendNum(cy + k * ry).Append(" ").AppendNum(cx + rx).Append(" ").AppendNum(cy).Append(" c\n");
            sb.AppendNum(cx + rx).Append("   ").AppendNum(cy - k * ry).Append(" ").AppendNum(cx + k * rx).Append(" ").AppendNum(cy - ry).Append(" ").AppendNum(cx).Append(" ").AppendNum(cy - ry).Append(" c\n");
            sb.AppendNum(cx - k * rx).Append(" ").AppendNum(cy - ry).Append("  ").AppendNum(cx - rx).Append(" ").AppendNum(cy - k * ry).Append(" ").AppendNum(cx - rx).Append(" ").AppendNum(cy).Append(" c\n");
            sb.AppendNum(cx - rx).Append("   ").AppendNum(cy + k * ry).Append(" ").AppendNum(cx - k * rx).Append(" ").AppendNum(cy + ry).Append(" ").AppendNum(cx).Append(" ").AppendNum(cy + ry).Append(" c\n");
            AppendPaintOp(style);
            ResetDash();
            if (wrap) Content.Append("Q\n");
            return this;
        }

        // ── polygons ──────────────────────────────────────────────────────────

        /// <summary>Draw a closed polygon through the given points.</summary>
        public PdfCanvas DrawPolygon(IReadOnlyList<(float x, float y)> points, ShapeStyle? style = null)
        {
            if (points == null || points.Count < 2) return this;
            style ??= ShapeStyle.Stroked(PdfColor.Black);
            bool wrap = NeedsWrap(style);
            if (wrap) Content.Append("q\n");
            AppendShapeState(style);
            var sb = Content;
            sb.AppendNum(points[0].x).Append(" ").AppendNum(PdfY(points[0].y)).Append(" m\n");
            for (int i = 1; i < points.Count; i++)
                sb.AppendNum(points[i].x).Append(" ").AppendNum(PdfY(points[i].y)).Append(" l\n");
            sb.Append("h\n");
            AppendPaintOp(style);
            ResetDash();
            if (wrap) Content.Append("Q\n");
            return this;
        }

        // ── curves (open polyline through control points) ─────────────────────

        /// <summary>
        /// Draw an open curve (approximated as a quadratic Catmull-Rom spline) through the given points.
        /// </summary>
        public PdfCanvas DrawCurve(IReadOnlyList<(float x, float y)> points, StrokeStyle? style = null)
        {
            if (points == null || points.Count < 2) return this;
            style ??= StrokeStyle.Default;
            bool wrap = NeedsWrap(style);
            if (wrap) Content.Append("q\n");
            AppendStrokeState(style);
            var sb = Content;
            sb.AppendNum(points[0].x).Append(" ").AppendNum(PdfY(points[0].y)).Append(" m\n");
            if (points.Count == 2)
            {
                sb.AppendNum(points[1].x).Append(" ").AppendNum(PdfY(points[1].y)).Append(" l\n");
            }
            else
            {
                for (int i = 0; i < points.Count - 1; i++)
                {
                    // Catmull-Rom → cubic Bézier
                    var p0 = i > 0 ? points[i - 1] : points[0];
                    var p1 = points[i];
                    var p2 = points[i + 1];
                    var p3 = i + 2 < points.Count ? points[i + 2] : points[i + 1];

                    float cp1x = p1.x + (p2.x - p0.x) / 6f;
                    float cp1y = p1.y + (p2.y - p0.y) / 6f;
                    float cp2x = p2.x - (p3.x - p1.x) / 6f;
                    float cp2y = p2.y - (p3.y - p1.y) / 6f;

                    sb.AppendNum(cp1x).Append(" ").AppendNum(PdfY(cp1y)).Append(" ").AppendNum(cp2x).Append(" ").AppendNum(PdfY(cp2y)).Append(" ").AppendNum(p2.x).Append(" ").AppendNum(PdfY(p2.y)).Append(" c\n");
                }
            }
            sb.Append("S\n");
            ResetDash();
            if (wrap) Content.Append("Q\n");
            return this;
        }

        // ── images ───────────────────────────────────────────────────────────

        /// <summary>
        /// Draw an image with top-left at (x,y) scaled to (width × height) points.
        /// <paramref name="imageData"/> must be either raw JPEG bytes or raw RGB24 bytes.
        /// </summary>
        public PdfCanvas DrawImage(byte[] imageData, int pixelWidth, int pixelHeight, bool isJpeg,
                                   float x, float y, float width, float height)
        {
            var img = _ser.GetOrAddImage(imageData, pixelWidth, pixelHeight, isJpeg);
            float pdfY = PdfY(y + height);
            var sb = Content;
            sb.Append("q\n");
            sb.AppendNum(width).Append(" 0 0 ").AppendNum(height).Append(" ").AppendNum(x).Append(" ").AppendNum(pdfY).Append(" cm\n");
            sb.Append($"/{img.PdfName} Do\n");
            sb.Append("Q\n");
            return this;
        }

        /// <summary>
        /// Draw <paramref name="image"/> with top-left at (x,y) scaled to (width × height) points.
        /// </summary>
        public PdfCanvas DrawImage(PdfImage image, float x, float y, float width, float height)
        {
            if (image == null) throw new ArgumentNullException(nameof(image));
            ImageResource res;
            switch (image.Format)
            {
                case PdfImage.Kind.Jpeg:
                    res = _ser.GetOrAddImage(image.Data, image.PixelWidth, image.PixelHeight, isJpeg: true, image.Components);
                    break;
                case PdfImage.Kind.Rgb24:
                    res = _ser.GetOrAddImage(image.Data, image.PixelWidth, image.PixelHeight, isJpeg: false, 3);
                    break;
                default:
                    res = _ser.GetOrAddRgbaImage(
                        "rgba:" + image.PixelWidth + "x" + image.PixelHeight + ":" + image.Data.Length + ":" + ContentHash(image.Data),
                        image.Data, image.PixelWidth, image.PixelHeight);
                    break;
            }
            float pdfY = PdfY(y + height);
            var sb = Content;
            sb.Append("q\n");
            sb.AppendNum(width).Append(" 0 0 ").AppendNum(height).Append(" ").AppendNum(x).Append(" ").AppendNum(pdfY).Append(" cm\n");
            sb.Append($"/{res.PdfName} Do\n");
            sb.Append("Q\n");
            return this;
        }

        private static string ContentHash(byte[] data)
        {
            ulong h = 14695981039346656037UL; // FNV-1a
            foreach (byte b in data) { h ^= b; h *= 1099511628211UL; }
            return h.ToString("x");
        }

        // ── table ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Render a <see cref="PdfTable"/> with its top-left corner at (<paramref name="x"/>,
        /// <paramref name="y"/>).  Each cell's text is word-wrapped to fit its column.
        /// </summary>
        /// <param name="table">Table to render.</param>
        /// <param name="x">Left edge in points.</param>
        /// <param name="y">Top edge in points.</param>
        /// <param name="tableHeight">
        /// Output: actual rendered height in points (sum of all row heights + borders).
        /// </param>
        /// <returns>This canvas for fluent chaining.</returns>
        public PdfCanvas DrawTable(PdfTable table, float x, float y, out float tableHeight)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));

            float pad = table.CellPadding;
            float bw  = table.BorderColor.HasValue ? table.BorderWidth : 0f;

            var placed = TableGrid.Place(table);
            var rowHeights = ComputeRowHeights(table, placed);

            // Column and row offsets.
            var colX = new float[table.ColumnWidths.Length + 1];
            for (int ci = 0; ci < table.ColumnWidths.Length; ci++) colX[ci + 1] = colX[ci] + table.ColumnWidths[ci];
            var rowY = new float[rowHeights.Length + 1];
            for (int ri = 0; ri < rowHeights.Length; ri++) rowY[ri + 1] = rowY[ri] + rowHeights[ri];

            foreach (var p in placed)
            {
                var   row      = table.Rows[p.Row];
                var   cell     = p.Cell;
                bool  isHeader = p.Row == 0 && table.HeaderBackground.HasValue;
                float cx = x + colX[p.Column], cy = y + rowY[p.Row];
                float cw = colX[p.Column + p.ColumnSpan] - colX[p.Column];
                float ch = rowY[p.Row + p.RowSpan] - rowY[p.Row];

                // Cell background
                PdfColor? bg = cell?.BackgroundColor
                    ?? row.BackgroundColor
                    ?? (isHeader ? table.HeaderBackground
                        : (p.Row % 2 == 1 ? table.AlternateRowBackground : (PdfColor?)null));

                if (bg.HasValue)
                    DrawRectangle(cx, cy, cw, ch, ShapeStyle.Filled(bg.Value));

                // Cell border
                if (table.BorderColor.HasValue)
                    DrawRectangle(cx, cy, cw, ch, ShapeStyle.Stroked(table.BorderColor.Value, bw));

                // Cell text
                string txt = cell?.Text ?? "";
                var    ts  = cell?.Style ?? (isHeader ? table.HeaderTextStyle : table.CellTextStyle);
                DrawTextBox(txt, cx + pad, cy + pad, cw - 2 * pad, ch - 2 * pad, ts);
            }

            tableHeight = rowY[rowHeights.Length];
            return this;
        }

        /// <summary>
        /// Render a <see cref="PdfTable"/> with its top-left corner at (<paramref name="x"/>,
        /// <paramref name="y"/>).  Fluent overload (discards the rendered height).
        /// </summary>
        public PdfCanvas DrawTable(PdfTable table, float x, float y)
        {
            float _; return DrawTable(table, x, y, out _);
        }

        /// <summary>
        /// Returns the total height <paramref name="table"/> would occupy if drawn, without
        /// drawing it. Used by layout code that needs to decide whether a table fits in the
        /// remaining space on a page before committing to draw it there.
        /// </summary>
        public float MeasureTableHeight(PdfTable table)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            float total = 0f;
            var rowHeights = ComputeRowHeights(table, TableGrid.Place(table));
            for (int i = 0; i < rowHeights.Length; i++)
                total += rowHeights[i];
            return total;
        }

        // Pre-compute row heights: the tallest wrapped text among the cells that sit in a single
        // row, then grow the last row of any row-spanning cell that needs more than its rows give.
        private float[] ComputeRowHeights(PdfTable table, List<PlacedCell> placed)
        {
            float pad = table.CellPadding;
            var rowHeights = new float[table.Rows.Count];
            var needs = new float[placed.Count];

            for (int i = 0; i < placed.Count; i++)
            {
                var p = placed[i];
                bool isHeader = p.Row == 0 && table.HeaderBackground.HasValue;
                var style = p.Cell?.Style ?? (isHeader ? table.HeaderTextStyle : table.CellTextStyle);
                float colW = -2 * pad;
                for (int c = p.Column; c < p.Column + p.ColumnSpan; c++) colW += table.ColumnWidths[c];

                float h = 0f;
                if (colW > 0)
                {
                    h = MeasureTextBoxHeight(p.Cell?.Text ?? "", colW, style);
                    if (h < style.FontSize) h = style.FontSize; // minimum one line height
                }
                needs[i] = h + 2 * pad;
                if (p.RowSpan == 1 && needs[i] > rowHeights[p.Row]) rowHeights[p.Row] = needs[i];
            }

            // Spanning cells, shortest span first so nested spans settle in order.
            var spanning = new List<int>();
            for (int i = 0; i < placed.Count; i++) if (placed[i].RowSpan > 1) spanning.Add(i);
            spanning.Sort((a, b) => placed[a].RowSpan.CompareTo(placed[b].RowSpan));
            foreach (int i in spanning)
            {
                var p = placed[i];
                float have = 0f;
                for (int r = p.Row; r < p.Row + p.RowSpan; r++) have += rowHeights[r];
                if (needs[i] > have) rowHeights[p.Row + p.RowSpan - 1] += needs[i] - have;
            }
            return rowHeights;
        }

        // ── links and tooltips ────────────────────────────────────────────────

        /// <summary>Add a clickable hyperlink over the given area.</summary>
        public PdfCanvas AddLink(float x, float y, float width, float height, string uri)
        {
            _page.Annotations.Add(new PageAnnotation(x, PdfY(y + height), x + width, PdfY(y), uri, null));
            return this;
        }

        /// <summary>
        /// Add a tooltip (text annotation) over the given area. Under PDF/A (see
        /// <see cref="PdfDocument.WithConformance"/>) tooltips are left out of the file: a text
        /// annotation has no appearance stream, which PDF/A requires of every annotation.
        /// </summary>
        public PdfCanvas AddTooltip(float x, float y, float width, float height, string tooltip)
        {
            _page.Annotations.Add(new PageAnnotation(x, PdfY(y + height), x + width, PdfY(y), null, tooltip));
            return this;
        }

        // ── internal links, destinations and bookmarks ───────────────────────

        /// <summary>
        /// Name a position on this page (top-left coordinates) so internal links and viewers can
        /// jump to it. Names are document-wide; if a name is added twice the first one wins.
        /// </summary>
        public PdfCanvas AddDestination(string name, float x, float y)
        {
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("A destination needs a name.", nameof(name));
            _page.Destinations.Add(new PageDestination(name, x, PdfY(y)));
            return this;
        }

        /// <summary>
        /// Add a clickable area that jumps to the destination called <paramref name="destinationName"/>
        /// (added with <see cref="AddDestination"/> on any page). Saving throws
        /// <see cref="InvalidOperationException"/> if the destination does not exist.
        /// </summary>
        public PdfCanvas AddInternalLink(float x, float y, float width, float height, string destinationName)
        {
            if (string.IsNullOrEmpty(destinationName))
                throw new ArgumentException("A destination name is required.", nameof(destinationName));
            _page.Annotations.Add(new PageAnnotation(x, PdfY(y + height), x + width, PdfY(y), null, null, destinationName));
            return this;
        }

        /// <summary>
        /// Add an entry to the document outline (the bookmarks pane) pointing at vertical position
        /// <paramref name="y"/> on this page. <paramref name="level"/> 0 is top level; deeper levels
        /// nest under the previous bookmark (at most one level deeper than it).
        /// </summary>
        public PdfCanvas AddBookmark(string title, float y = 0f, int level = 0)
        {
            if (title == null) throw new ArgumentNullException(nameof(title));
            _page.Bookmarks.Add(new PageBookmark(title, Math.Max(0, level), PdfY(y)));
            return this;
        }

        // ── graphics state: clipping and transforms ──────────────────────────

        /// <summary>Push the graphics state (clip, transform, colours). Pair with <see cref="RestoreState"/>.</summary>
        public PdfCanvas SaveState()
        {
            Content.Append("q\n");
            _stateDepth++;
            return this;
        }

        /// <summary>Pop the graphics state pushed by <see cref="SaveState"/>.</summary>
        public PdfCanvas RestoreState()
        {
            if (_stateDepth == 0)
                throw new InvalidOperationException("RestoreState called without a matching SaveState.");
            Content.Append("Q\n");
            _stateDepth--;
            return this;
        }

        /// <summary>
        /// Restrict all following drawing to the rectangle (top-left coordinates). The clip lasts
        /// until the enclosing <see cref="RestoreState"/>, so call <see cref="SaveState"/> first.
        /// </summary>
        public PdfCanvas ClipRectangle(float x, float y, float width, float height)
        {
            Content.AppendNum(x).Append(" ").AppendNum(PdfY(y + height)).Append(" ")
                   .AppendNum(width).Append(" ").AppendNum(height).Append(" re W n\n");
            return this;
        }

        /// <summary>Like <see cref="ClipRectangle"/> but with rounded corners of the given radius.</summary>
        public PdfCanvas ClipRoundedRectangle(float x, float y, float width, float height, float radius)
        {
            float r = Math.Max(0f, Math.Min(radius, Math.Min(width, height) / 2f));
            AppendRoundedRectanglePath(x, y, width, height, r, r);
            Content.Append("h W n\n");
            return this;
        }

        /// <summary>Move the origin by (<paramref name="dx"/>, <paramref name="dy"/>) points (y grows downward).</summary>
        public PdfCanvas Translate(float dx, float dy) => Concat(1f, 0f, 0f, 1f, dx, -dy);

        /// <summary>Rotate clockwise by <paramref name="degrees"/> around the point (<paramref name="cx"/>, <paramref name="cy"/>).</summary>
        public PdfCanvas Rotate(float degrees, float cx = 0f, float cy = 0f)
        {
            double a = -degrees * Math.PI / 180.0; // PDF's y axis points up, so clockwise is negative
            float cos = (float)Math.Cos(a), sin = (float)Math.Sin(a);
            float px = cx, py = PdfY(cy);
            return Concat(cos, sin, -sin, cos, px - cos * px + sin * py, py - sin * px - cos * py);
        }

        /// <summary>Scale by (<paramref name="sx"/>, <paramref name="sy"/>) around the point (<paramref name="cx"/>, <paramref name="cy"/>).</summary>
        public PdfCanvas Scale(float sx, float sy, float cx = 0f, float cy = 0f)
        {
            float px = cx, py = PdfY(cy);
            return Concat(sx, 0f, 0f, sy, px * (1f - sx), py * (1f - sy));
        }

        private PdfCanvas Concat(float a, float b, float c, float d, float e, float f)
        {
            Content.AppendNum(a).Append(" ").AppendNum(b).Append(" ").AppendNum(c).Append(" ")
                   .AppendNum(d).Append(" ").AppendNum(e).Append(" ").AppendNum(f).Append(" cm\n");
            return this;
        }

        // ── line breaking ────────────────────────────────────────────────────

        /// <summary>
        /// Break <paramref name="text"/> into the lines <see cref="DrawTextBox"/> would draw at the
        /// given width: word-wrapped, with explicit '\n' forcing a break. Line text excludes the
        /// trailing newline and trailing spaces.
        /// </summary>
        public IReadOnlyList<TextLine> BreakLines(string text, float width, TextStyle? style = null)
        {
            var lines = new List<TextLine>();
            if (string.IsNullOrEmpty(text)) return lines;
            style ??= TextStyle.Default;
            style = ResolveStandardFallbackStyle(text, style);
            int pos = 0;
            while (pos < text.Length)
            {
                int end = BreakTextLine(text, pos, width, style);
                int drawEnd = end;
                if (drawEnd > pos && text[drawEnd - 1] == '\n') drawEnd--;
                string line = text.Substring(pos, drawEnd - pos).TrimEnd(' ');
                lines.Add(new TextLine(line, pos, end - pos, MeasureTextWidth(line, style), style));
                pos = end;
            }
            return lines;
        }

        /// <summary>The distance between consecutive baselines for <paramref name="style"/>.</summary>
        public float GetLineHeight(TextStyle? style = null, float lineSpacing = 1.2f) =>
            (style ?? TextStyle.Default).FontSize * lineSpacing;

        /// <summary>
        /// The ascent, descent and line gap (in points, scaled to <paramref name="style"/>'s font
        /// size) of the TrueType font that actually renders <paramref name="style"/>'s text, read
        /// from the font's own <c>hhea</c> table. Falls back to a FontSize-based estimate when no
        /// embeddable TrueType font is resolved (e.g. a built-in standard PDF font).
        /// </summary>
        public (float ascent, float descent, float lineGap) GetFontMetrics(TextStyle? style = null)
        {
            style ??= TextStyle.Default;
            TrueTypeFont? ttf = ResolvePrimaryFont(style);
            if (ttf == null || ttf.UnitsPerEm <= 0)
                return (style.FontSize * 0.905f, style.FontSize * 0.212f, 0f);

            float scale = style.FontSize / ttf.UnitsPerEm;
            return (ttf.Ascender * scale, -ttf.Descender * scale, ttf.LineGap * scale);
        }

        // The TrueType font that will draw most of a run in `style`, ignoring any per-character
        // fallback substitution: enough to answer whole-line questions like ascent and line gap.
        private TrueTypeFont? ResolvePrimaryFont(TextStyle style)
        {
            if (style.StandardOnly)
                return null;

            if (style.FontFilePath != null)
                return _fontCache.GetOrLoad(style.FontFilePath);

            if (_registry != null)
            {
                var src = _registry.Resolve(style.FontFamily, style.IsBold, style.IsItalic);
                if (src != null)
                    return _fontCache.GetOrLoad(src);
            }

            return null;
        }

        // ── measurement ──────────────────────────────────────────────────────

        /// <summary>Returns the width of <paramref name="text"/> in points when rendered with <paramref name="style"/>.</summary>
        public float MeasureTextWidth(string text, TextStyle? style = null)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            style ??= TextStyle.Default;

			if (style.StandardOnly)
			{
				var registered = RegisteredFontForStandard(text, style);
				if (registered != null)
				{
					var registeredTtf = _fontCache.GetOrLoad(registered);
					if (NeedsComplexLayout(text, style))
						return ComplexWidth(LayoutComplex(text, registeredTtf, registered, style), style);
					return WidthOf(registeredTtf, text, style.FontSize, style.Kerning, style.UnkernedCharacters);
				}
				return MeasureStandardFontWidth(EscapeWinAnsi(text), style);
			}

            // Explicit TTF file
            if (style.FontFilePath != null)
            {
                var fileTtf = _fontCache.GetOrLoad(style.FontFilePath);
                if (NeedsComplexLayout(text, style))
                    return ComplexWidth(LayoutComplex(text, fileTtf, FontSource.FromPath(style.FontFilePath), style), style);
                return WidthOf(fileTtf, text, style, style.AdvanceUnitsPerInch);
            }

            // Registry-resolved family (may have fallback segments)
            if (_registry != null)
            {
                var src = _registry.Resolve(style.FontFamily, style.IsBold, style.IsItalic);
                if (src != null)
                {
                    var primary = _fontCache.GetOrLoad(src);
                    if (NeedsComplexLayout(text, style))
                        return ComplexWidth(LayoutComplex(text, primary, src, style), style);
                    var fallbacks = LoadFallbacks(text, primary, src, style);
                    if (fallbacks.Count == 0)
                        return WidthOf(primary, text, style, style.AdvanceUnitsPerInch);

                    // Width of each run in the font that will draw it; no pair is kerned across runs.
                    float total = 0f;
                    foreach (var (segText, segTtf, _) in SegmentByFont(text, primary, src, fallbacks))
                        total += WidthOf(segTtf, segText, style, style.AdvanceUnitsPerInch);
                    return total;
                }
            }

            return MeasureStandardFontWidth(EscapeWinAnsi(text), style);
        }

		// Width of already-WinAnsi-escaped text using AFM tables.
		private float MeasureStandardFontWidth(string escapedText, TextStyle style)
		{
			string resolved = ResolveStandardName(style.FontFamily, style.IsBold, style.IsItalic);
			string baseFamily = resolved.StartsWith("Helvetica", StringComparison.Ordinal) ? "Helvetica"
				: resolved.StartsWith("Times", StringComparison.Ordinal) ? "Times-Roman"
				: resolved.StartsWith("Courier", StringComparison.Ordinal) ? "Courier"
				: resolved;
			var widths = GetStandardFontWidths(baseFamily, style.IsBold, style.IsItalic);
            if (widths != null)
            {
                float total = 0f;
                foreach (char c in escapedText)
                {
                    int idx = (int)c;
                    total += (idx >= 0 && idx < widths.Length) ? widths[idx] : 556;
                }
                return total / 1000f * style.FontSize;
            }
            return escapedText.Length * style.FontSize * 0.5f;
        }

        // Returns per-character advance widths in 1/1000 em units for the named standard PDF font,
        // or null if the font name is not recognised.
		private static int[]? GetStandardFontWidths(string family, bool bold, bool italic)
		{
			// Helvetica / Helvetica-Bold / Helvetica-Oblique / Helvetica-BoldOblique
			if (family == "Helvetica" || family == "helvetica")
				return bold ? HelveticaBoldWidths : HelveticaWidths;

			// Times
			if (family == "Times-Roman" || family == "Times")
				return (bold && italic) ? TimesBoldItalicWidths
				     : bold ? TimesBoldWidths
				     : italic ? TimesItalicWidths
				                        : TimesRomanWidths;

			// Courier is monospaced — every glyph is 600
			if (family == "Courier" || family == "Courier-Bold"
				|| family == "Courier-Oblique" || family == "Courier-BoldOblique")
				return CourierWidths;

			if (family == "Symbol")
				return SymbolWidths;

			if (family == "ZapfDingbats")
				return ZapfDingbatsWidths;

			return null;
		}

        // AFM widths for WinAnsi positions 0-255 (missing/undefined positions use 278).
        // Source: Adobe Core 14 Fonts AFM files.

        private static readonly int[] HelveticaWidths = BuildHelveticaWidths(bold: false);
        private static readonly int[] HelveticaBoldWidths = BuildHelveticaWidths(bold: true);

        private static int[] BuildHelveticaWidths(bool bold)
        {
            // Widths for chars 32-127 (ASCII printable) — same for regular and bold
            // Bold widths are very close; we use the same table as a good approximation.
            var w = new int[256];
            for (int i = 0; i < 256; i++) w[i] = 278; // default
            // Standard ASCII 32-127
            int[] ascii = {
                278,278,355,556,556,889,667,191,333,333,389,584,278,333,278,278, // 32-47
                556,556,556,556,556,556,556,556,556,556,278,278,584,584,584,556, // 48-63
                1015,667,667,722,722,667,611,778,722,278,500,667,556,833,722,778,// 64-79
                667,778,722,667,611,722,667,944,667,667,611,278,278,278,469,556, // 80-95
                333,556,556,500,556,556,278,556,556,222,222,500,222,833,556,556, // 96-111
                556,556,333,500,278,556,500,722,500,500,500,334,260,334,584,333  // 112-127
            };
            Array.Copy(ascii, 0, w, 32, ascii.Length);
            // Selected WinAnsi 0x80-0x9F extras
            w[0x80] = 556; // €
            w[0x82] = 278; // ‚
            w[0x83] = 556; // ƒ
            w[0x84] = 278; // „
            w[0x85] = 1000;// …
            w[0x86] = 556; // †
            w[0x87] = 556; // ‡
            w[0x88] = 278; // ˆ
            w[0x89] = 1000;// ‰
            w[0x8A] = 667; // Š
            w[0x8B] = 278; // ‹
            w[0x8C] = 1000;// Œ
            w[0x8E] = 667; // Ž
            w[0x91] = 222; // '
            w[0x92] = 222; // '
            w[0x93] = 333; // "
            w[0x94] = 333; // "
            w[0x95] = 350; // •
            w[0x96] = 556; // –
            w[0x97] = 1000;// —
            w[0x98] = 333; // ˜
            w[0x99] = 1000;// ™
            w[0x9A] = 556; // š
            w[0x9B] = 278; // ›
            w[0x9C] = 1000;// œ
            w[0x9E] = 556; // ž
            w[0x9F] = 611; // Ÿ
            // Latin-1 supplement 0xA0-0xFF
            int[] lat1 = {
                278,333,556,556,556,556,260,556,333,737,370,556,584,333,737,278, // A0-AF
                400,584,333,333,333,556,537,278,333,333,365,556,834,834,834,611, // B0-BF
                667,667,667,667,667,667,1000,722,667,667,667,667,278,278,278,278,// C0-CF
                722,722,778,778,778,778,778,584,778,722,722,722,722,667,667,611, // D0-DF
                556,556,556,556,556,556,889,500,556,556,556,556,278,278,278,278, // E0-EF
                556,556,556,556,556,556,556,611,556,556,556,556,556,500,556,500  // F0-FF
            };
            Array.Copy(lat1, 0, w, 0xA0, lat1.Length);
            return w;
        }

        private static readonly int[] TimesRomanWidths = BuildTimesWidths(false, false);
        private static readonly int[] TimesBoldWidths = BuildTimesWidths(true, false);
        private static readonly int[] TimesItalicWidths = BuildTimesWidths(false, true);
        private static readonly int[] TimesBoldItalicWidths = BuildTimesWidths(true, true);

        private static int[] BuildTimesWidths(bool bold, bool italic)
        {
            var w = new int[256];
            for (int i = 0; i < 256; i++) w[i] = 250;
            // ASCII 32-127 — Times-Roman
            int[] ascii = {
                250,333,408,500,500,833,778,180,333,333,500,564,250,333,250,278, // 32-47
                500,500,500,500,500,500,500,500,500,500,278,278,564,564,564,444, // 48-63
                921,722,667,667,722,611,556,722,722,333,389,722,611,889,722,722, // 64-79
                556,722,667,556,611,722,722,944,722,722,611,333,278,333,469,500, // 80-95
                333,444,500,444,500,444,333,500,500,278,278,500,278,778,500,500, // 96-111
                500,500,333,389,278,500,500,722,500,500,444,480,200,480,541,333  // 112-127
            };
            if (bold)
            {
                int[] b = {
                    250,333,555,500,500,1000,833,278,333,333,500,570,250,333,250,278,
                    500,500,500,500,500,500,500,500,500,500,333,333,570,570,570,500,
                    930,722,667,722,722,667,611,778,778,389,500,778,667,944,722,778,
                    611,778,722,556,667,722,722,1000,722,722,667,333,278,333,581,500,
                    333,500,556,444,556,444,333,500,556,278,333,556,278,833,556,500,
                    556,556,444,389,333,556,500,722,500,500,444,394,220,394,520,333
                };
                Array.Copy(b, 0, w, 32, b.Length);
            }
            else if (italic)
            {
                int[] it = {
                    250,333,420,500,500,833,778,214,333,333,500,675,250,333,250,278,
                    500,500,500,500,500,500,500,500,500,500,333,333,675,675,675,500,
                    920,611,611,667,722,611,611,722,722,333,444,667,556,833,667,722,
                    611,722,611,500,556,722,611,833,611,556,556,389,278,389,422,500,
                    333,500,500,444,500,444,278,500,500,278,278,444,278,722,500,500,
                    500,500,389,389,278,500,444,667,444,444,389,400,275,400,541,333
                };
                Array.Copy(it, 0, w, 32, it.Length);
            }
            else
            {
                Array.Copy(ascii, 0, w, 32, ascii.Length);
            }
            return w;
        }

		private static readonly int[] CourierWidths = BuildCourierWidths();
		private static readonly int[] SymbolWidths = BuildSymbolWidths();
		private static readonly int[] ZapfDingbatsWidths = BuildZapfDingbatsWidths();

		// Adobe Symbol and ZapfDingbats AFM advances, indexed by their built-in encoding slots.
		private static int[] BuildSymbolWidths()
		{
			var w = new int[256];
			for (int i = 0; i < 256; i++) w[i] = 600;
			int[] widths = {
600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600,
600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600,
250, 333, 713, 500, 549, 833, 778, 439, 333, 333, 500, 549, 250, 549, 250, 278,
500, 500, 500, 500, 500, 500, 500, 500, 500, 500, 278, 278, 549, 549, 549, 444,
549, 722, 667, 722, 612, 611, 763, 603, 722, 333, 631, 722, 686, 889, 722, 722,
768, 741, 556, 592, 611, 690, 439, 768, 645, 795, 611, 333, 863, 333, 658, 500,
500, 631, 549, 549, 494, 439, 521, 411, 603, 329, 603, 549, 549, 576, 521, 549,
549, 521, 549, 603, 439, 576, 713, 686, 493, 686, 494, 480, 200, 480, 549, 600,
600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600,
600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600, 600,
750, 620, 247, 549, 167, 713, 500, 753, 753, 753, 753, 1042, 987, 603, 987, 603,
400, 549, 411, 549, 549, 713, 494, 460, 549, 549, 549, 549, 1000, 603, 1000, 658,
823, 686, 795, 987, 768, 768, 823, 768, 768, 713, 713, 713, 713, 713, 713, 713,
768, 713, 790, 790, 890, 823, 549, 250, 713, 603, 603, 1042, 987, 603, 987, 603,
494, 329, 790, 790, 786, 713, 384, 384, 384, 384, 384, 384, 494, 494, 494, 494,
600, 329, 274, 686, 686, 686, 384, 384, 384, 384, 384, 384, 494, 494, 494, 600
			};
			Array.Copy(widths, 0, w, 0, widths.Length);
			return w;
		}

		private static int[] BuildZapfDingbatsWidths()
		{
			var w = new int[256];
			for (int i = 0; i < 256; i++) w[i] = 700;
			int[] widths = {
700, 700, 700, 700, 700, 700, 700, 700, 700, 700, 700, 700, 700, 700, 700, 700,
700, 700, 700, 700, 700, 700, 700, 700, 700, 700, 700, 700, 700, 700, 700, 700,
278, 974, 961, 974, 980, 719, 789, 790, 791, 690, 960, 939, 549, 855, 911, 933,
911, 945, 974, 755, 846, 762, 761, 571, 677, 763, 760, 759, 754, 494, 552, 537,
577, 692, 786, 788, 788, 790, 793, 794, 816, 823, 789, 841, 823, 833, 816, 831,
923, 744, 723, 749, 790, 792, 695, 776, 768, 792, 759, 707, 708, 682, 701, 826,
815, 789, 789, 707, 687, 696, 689, 786, 787, 713, 791, 785, 791, 873, 761, 762,
762, 759, 759, 892, 892, 788, 784, 438, 138, 277, 415, 392, 392, 668, 668, 700,
390, 390, 317, 317, 276, 276, 509, 509, 410, 410, 234, 234, 334, 334, 700, 700,
700, 700, 700, 700, 700, 700, 700, 700, 700, 700, 700, 700, 700, 700, 700, 700,
700, 732, 544, 544, 910, 667, 760, 760, 776, 595, 694, 626, 788, 788, 788, 788,
788, 788, 788, 788, 788, 788, 788, 788, 788, 788, 788, 788, 788, 788, 788, 788,
788, 788, 788, 788, 788, 788, 788, 788, 788, 788, 788, 788, 788, 788, 788, 788,
788, 788, 788, 788, 894, 838, 1016, 458, 748, 924, 748, 918, 927, 928, 928, 834,
873, 828, 924, 924, 917, 930, 931, 463, 883, 836, 836, 867, 867, 696, 696, 874,
700, 874, 760, 946, 771, 865, 771, 888, 967, 888, 831, 873, 927, 970, 918, 700
			};
			Array.Copy(widths, 0, w, 0, widths.Length);
			return w;
		}

		// Keep one font selection for measuring a wrapped run and for drawing its lines.
		private TextStyle ResolveStandardFallbackStyle(string text, TextStyle style)
		{
			if (!style.StandardOnly || string.IsNullOrEmpty(text))
				return style;
			return RegisteredFontForStandard(text, style) != null
				? style.WithFamily(style.FontFamily)
				: style;
		}

		// A standard Symbol or ZapfDingbats face has no WinAnsi code point for its picture glyphs.
		// Where a host font registered under the same family name covers the text, keep that font
		// for the run rather than throwing on the unmappable character.
		private FontSource? RegisteredFontForStandard(string text, TextStyle style)
		{
			if (_registry == null)
				return null;
			var src = _registry.Resolve(style.FontFamily, style.IsBold, style.IsItalic);
			if (src == null)
				return null;
			bool unmappable = false;
			foreach (char c in text)
				if (c > 0xFF && !Win1252Extras.ContainsKey(c))
				{
					unmappable = true;
					break;
				}
			if (!unmappable)
				return null;
			try
			{
				return CoversText(_fontCache.GetOrLoad(src), text) ? src : null;
			}
			catch
			{
				return null;
			}
		}

		private static int[] BuildCourierWidths()
        {
            var w = new int[256];
            for (int i = 0; i < 256; i++) w[i] = 600; // monospaced
            return w;
        }

        // ── internal helpers ─────────────────────────────────────────────────


        private void AppendStrokeState(StrokeStyle style)
        {
            var sb = Content;
            float opacity = style.Opacity;
            if (opacity < 0.9999f && !_ser.ForbidsTransparency)
            {
                string gsName = _ser.GetOrAddExtGState(1f, opacity);
                sb.Append($"/{gsName} gs\n");
                opacity = 1f;
            }
            AppendColor(sb, style.Color, opacity).Append(" RG\n");
            sb.AppendNum(style.Width).Append(" w\n");
            AppendDash(style.LineStyle, style.DashPattern);
        }

        private void AppendShapeState(ShapeStyle style)
        {
            var sb = Content;
            bool hasFillOp   = style.HasFill   && style.FillOpacity   < 0.9999f;
            bool hasStrokeOp = style.HasStroke && style.StrokeOpacity < 0.9999f;
            // Without transparency (PDF/A-1) a translucent colour is drawn as the colour it has over white.
            float fillOpacity = 1f, strokeOpacity = 1f;
            if ((hasFillOp || hasStrokeOp) && _ser.ForbidsTransparency)
            {
                if (hasFillOp)   fillOpacity   = style.FillOpacity;
                if (hasStrokeOp) strokeOpacity = style.StrokeOpacity;
            }
            else if (hasFillOp || hasStrokeOp)
            {
                float fa = style.HasFill   ? style.FillOpacity   : 1f;
                float sa = style.HasStroke ? style.StrokeOpacity : 1f;
                string gsName = _ser.GetOrAddExtGState(fa, sa);
                sb.Append($"/{gsName} gs\n");
            }
            if (style.HasFill)
                AppendColor(sb, style.FillColor!.Value, fillOpacity).Append(" rg\n");
            if (style.HasStroke)
            {
                AppendColor(sb, style.StrokeColor!.Value, strokeOpacity).Append(" RG\n");
                sb.AppendNum(style.StrokeWidth).Append(" w\n");
                AppendDash(style.LineStyle, style.DashPattern);
            }
        }

        // The colour's components, blended with white by (1 - opacity).
        private static StringBuilder AppendColor(StringBuilder sb, PdfColor c, float opacity)
        {
            if (opacity >= 0.9999f)
                return sb.AppendNum(c.Rf).Append(" ").AppendNum(c.Gf).Append(" ").AppendNum(c.Bf);
            float a = Math.Max(0f, opacity), w = 1f - a;
            return sb.AppendNum(c.Rf * a + w).Append(" ").AppendNum(c.Gf * a + w).Append(" ").AppendNum(c.Bf * a + w);
        }

        private static bool NeedsWrap(ShapeStyle style) =>
            (style.HasFill && style.FillOpacity < 0.9999f) ||
            (style.HasStroke && style.StrokeOpacity < 0.9999f);

        private static bool NeedsWrap(StrokeStyle style) => style.Opacity < 0.9999f;

        private void AppendDash(LineStyle ls, (float Dash, float Gap) dashed)
        {
            switch (ls)
            {
                case LineStyle.Dashed: Content.Append("[").AppendNum(dashed.Dash).Append(" ").AppendNum(dashed.Gap).Append("] 0 d\n"); break;
                case LineStyle.Dotted: Content.Append("[1 3] 0 d\n"); break;
                default: Content.Append("[] 0 d\n"); break;
            }
        }

        private void ResetDash() => Content.Append("[] 0 d\n");

        private void AppendPaintOp(ShapeStyle style)
        {
            if (style.HasFill && style.HasStroke)
                Content.Append("B\n");
            else if (style.HasFill)
                Content.Append("f\n");
            else if (style.HasStroke)
                Content.Append("S\n");
            // else nothing (empty/invisible)
        }

        private static string ResolveStandardName(string family, bool bold, bool italic)
        {
            switch (family?.ToLowerInvariant())
            {
                case "times-roman":
                case "times":
                case "times new roman":
                    if (bold && italic) return "Times-BoldItalic";
                    if (bold) return "Times-Bold";
                    if (italic) return "Times-Italic";
                    return "Times-Roman";

                case "courier":
                case "courier new":
                    if (bold && italic) return "Courier-BoldOblique";
                    if (bold) return "Courier-Bold";
                    if (italic) return "Courier-Oblique";
                    return "Courier";

                case "symbol":
                    return "Symbol";

                case "zapfdingbats":
                case "zapf dingbats":
                    return "ZapfDingbats";

                default: // Helvetica / Arial / anything else
                    if (bold && italic) return "Helvetica-BoldOblique";
                    if (bold) return "Helvetica-Bold";
                    if (italic) return "Helvetica-Oblique";
                    return "Helvetica";
            }
        }

        // Windows-1252 maps certain Unicode codepoints to bytes 0x80–0x9F.
        // Latin-1 (ISO-8859-1) leaves that range undefined, so these characters
        // must be translated explicitly when encoding text for /WinAnsiEncoding.
        private static readonly System.Collections.Generic.Dictionary<char, char> Win1252Extras =
            new System.Collections.Generic.Dictionary<char, char>
            {
                { '€', '\x80' }, // €
                { '‚', '\x82' }, // ‚
                { 'ƒ', '\x83' }, // ƒ
                { '„', '\x84' }, // „
                { '…', '\x85' }, // …
                { '†', '\x86' }, // †
                { '‡', '\x87' }, // ‡
                { 'ˆ', '\x88' }, // ˆ
                { '‰', '\x89' }, // ‰
                { 'Š', '\x8A' }, // Š
                { '‹', '\x8B' }, // ‹
                { 'Œ', '\x8C' }, // Œ
                { 'Ž', '\x8E' }, // Ž
                { '‘', '\x91' }, // '
                { '’', '\x92' }, // '
                { '“', '\x93' }, // "
                { '”', '\x94' }, // "
                { '•', '\x95' }, // •
                { '–', '\x96' }, // –
                { '—', '\x97' }, // —
                { '˜', '\x98' }, // ˜
                { '™', '\x99' }, // ™
                { 'š', '\x9A' }, // š
                { '›', '\x9B' }, // ›
                { 'œ', '\x9C' }, // œ
                { 'ž', '\x9E' }, // ž
                { 'Ÿ', '\x9F' }, // Ÿ
            };

        // Overload used by MeasureTextWidth and tests — silent substitution with '?'.
        internal static string EscapeWinAnsi(string text) => EscapeWinAnsi(text, out _);

        // Returns the encoded string and the first character that had no WinAnsi mapping,
        // or null if all characters mapped successfully.
        internal static string EscapeWinAnsi(string text, out char? firstUnmappable)
        {
            firstUnmappable = null;
            var sb = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (c <= 0xFF)
                    sb.Append(c);
                else if (Win1252Extras.TryGetValue(c, out char mapped))
                    sb.Append(mapped);
                else
                {
                    firstUnmappable ??= c;
                    sb.Append('?');
                }
            }
            return sb.ToString();
        }
    }
}
