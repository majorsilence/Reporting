// SPDX-License-Identifier: MIT OR Apache-2.0 OR BSD-3-Clause
// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>

namespace Majorsilence.Pdf
{
    /// <summary>Horizontal alignment of a text run within its available width.</summary>
    public enum TextAlignment { Left, Center, Right }

    /// <summary>Visual decoration applied to a text run.</summary>
    public enum TextDecoration { None, Underline, Strikethrough, Overline }

    /// <summary>
    /// Immutable description of how text should be drawn on a <see cref="PdfCanvas"/>.
    /// Every <c>With*</c> method returns a new instance; the original is unchanged.
    /// </summary>
    /// <example>
    /// <code>
    /// var heading = TextStyle.Default
    ///     .WithFamily("Arial").WithSize(18).WithBold().WithColor(PdfColor.Black);
    ///
    /// var body = TextStyle.Default
    ///     .WithFontFile("/path/to/NotoSans-Regular.ttf").WithSize(11);
    /// </code>
    /// </example>
    public sealed class TextStyle
    {
        // ── properties ────────────────────────────────────────────────────────

        /// <summary>
        /// Font family name.  Mapped to the nearest standard Type-1 font unless
        /// <see cref="FontFilePath"/> is also set, in which case <c>FontFamily</c> is only
        /// used as a display hint.
        /// Standard names: Helvetica, Times-Roman, Courier, Symbol, ZapfDingbats.
        /// </summary>
        public string FontFamily { get; private set; } = "Helvetica";

        /// <summary>
        /// Absolute path to a TrueType or OpenType font file.  When set, the font is
        /// embedded in the PDF and <see cref="FontFamily"/> is used only as metadata.
        /// When <c>null</c>, a standard Type-1 font derived from <see cref="FontFamily"/> is used.
        /// </summary>
		public string? FontFilePath { get; private set; }

		/// <summary>
		/// When true, <see cref="FontFamily"/> names a standard Type-1 font even if a font family
		/// of the same name is registered in the document's <c>FontRegistry</c>.
		/// </summary>
		internal bool StandardOnly { get; private set; }

        /// <summary>Font size in PDF points (1 pt = 1/72 inch).</summary>
        public float FontSize { get; private set; } = 12f;

        /// <summary>Text colour. Defaults to <see cref="PdfColor.Black"/>.</summary>
        public PdfColor Color { get; private set; } = PdfColor.Black;

        public bool IsBold   { get; private set; }
        public bool IsItalic { get; private set; }

        /// <summary>Horizontal text alignment within the available width.</summary>
        public TextAlignment Alignment { get; private set; } = TextAlignment.Left;

        /// <summary>Visual decoration (underline, strikethrough, overline).</summary>
        public TextDecoration Decoration { get; private set; } = TextDecoration.None;

        /// <summary>
        /// When <c>true</c> the text is rotated 90° counter-clockwise (top-to-bottom writing).
        /// </summary>
        public bool IsVertical { get; private set; }

        /// <summary>
        /// When <c>true</c> the text is rotated 90° clockwise, so it reads top-to-bottom with the
        /// tops of the letters pointing right.
        /// </summary>
        public bool IsVerticalDown { get; private set; }

        /// <summary>
        /// When <c>true</c> the text is rotated 180° about its anchor point, so it runs
        /// right-to-left and upside down, ending at <c>x</c>.
        /// </summary>
        public bool IsUpsideDown { get; private set; }

        /// <summary>
        /// The base direction of the text is right to left: the Unicode Bidirectional Algorithm
        /// lays it out as a right-to-left paragraph, so right-to-left text reads from the right and
        /// a left-to-right word or a number inside it keeps its own order. Combine with
        /// <see cref="TextAlignment.Right"/> so that <c>x</c> is the right edge of the text run.
        /// </summary>
        public bool IsRightToLeft { get; private set; }

        /// <summary>
        /// Every character is laid out in the base direction (<see cref="IsRightToLeft"/>),
        /// whatever its own: the text is not run through the bidirectional algorithm (Unicode
        /// Bidi-Override). Right to left, the characters are simply drawn in reverse order.
        /// </summary>
        public bool IsBidiOverride { get; private set; }

        /// <summary>
        /// Extra space, in points, after each space character (U+0020): how a justified line is
        /// spread to its width. Applied to text in embedded fonts; the standard fonts ignore it.
        /// </summary>
        public float WordSpacing { get; private set; }

        /// <summary>
        /// Apply the font's pair kerning (its <c>kern</c> table): text in an embedded font is
        /// measured and drawn with each listed pair of glyphs moved together or apart, as
        /// GDI-based printing sets it. Text laid out by the shaper (right-to-left, complex scripts,
        /// word spacing) is positioned by the shaper instead, and the standard fonts are not kerned.
        /// </summary>
        public bool Kerning { get; private set; }

        /// <summary>
        /// Characters no pair is kerned beside: with <see cref="Kerning"/>, a pair of which either
        /// character is one of these is set at its glyphs' own advances. Null kerns every pair.
        /// </summary>
        public string? UnkernedCharacters { get; private set; }

        /// <summary>
        /// The units an inch has in which <see cref="PdfCanvas.MeasureTextWidth"/> gives each glyph's
        /// advance, rounded to a whole one; 0, the default, measures the advances as they are drawn.
        /// Only what is measured changes: the text is drawn at its font's own advances.
        /// </summary>
        public int AdvanceUnitsPerInch { get; private set; }

        /// <summary>
        /// With <see cref="Kerning"/>, kern the text a stretch at a time and each pair by whole units of
        /// this part of an inch (<see cref="TrueTypeFont.StretchKerning"/>), in place of
        /// <see cref="UnkernedCharacters"/>; 0, the default, kerns every pair by the font's own amount.
        /// </summary>
        public int StretchKerningUnitsPerInch { get; private set; }

        // ── construction ──────────────────────────────────────────────────────

        private TextStyle() { }

        /// <summary>A sensible starting point: Helvetica 12 pt, black, left-aligned.</summary>
        public static TextStyle Default { get; } = new TextStyle();

        private TextStyle Clone() => (TextStyle)MemberwiseClone();

        // ── fluent mutators ───────────────────────────────────────────────────

        /// <summary>Use a standard Type-1 font by family name (e.g. "Helvetica", "Times-Roman", "Courier").</summary>
		public TextStyle WithFamily(string family)
		{
			var s = Clone(); s.FontFamily = family ?? "Helvetica"; s.FontFilePath = null; s.StandardOnly = false; return s;
		}

		/// <summary>
		/// Use the standard Type-1 font named <paramref name="family"/> without looking up a
		/// registered font family of the same name. Used for Symbol and ZapfDingbats, whose
		/// installed TrueType files may map their glyphs differently from the standard encoding.
		/// </summary>
		public TextStyle WithStandardFont(string family)
		{
			var s = Clone(); s.FontFamily = family ?? "Helvetica"; s.FontFilePath = null; s.StandardOnly = true; return s;
		}

        /// <summary>
        /// Embed the TrueType / OpenType font at <paramref name="path"/>.
        /// The file is read once per document and cached.
        /// </summary>
        public TextStyle WithFontFile(string path)
        {
            var s = Clone(); s.FontFilePath = path; s.StandardOnly = false; return s;
        }

        /// <summary>Font size in points.</summary>
        public TextStyle WithSize(float points)
        {
            var s = Clone(); s.FontSize = points; return s;
        }

        /// <summary>Text foreground colour.</summary>
        public TextStyle WithColor(PdfColor color)
        {
            var s = Clone(); s.Color = color; return s;
        }

        public TextStyle WithBold(bool bold = true)
        {
            var s = Clone(); s.IsBold = bold; return s;
        }

        /// <summary>
        /// Draw the text in the family's italic face. In an embedded font that has none (the family
        /// was registered without one, or <see cref="WithFontFile"/> names an upright font) the
        /// upright glyphs are slanted, at their own widths.
        /// </summary>
        public TextStyle WithItalic(bool italic = true)
        {
            var s = Clone(); s.IsItalic = italic; return s;
        }

        public TextStyle WithAlignment(TextAlignment alignment)
        {
            var s = Clone(); s.Alignment = alignment; return s;
        }

        public TextStyle WithUnderline()      { var s = Clone(); s.Decoration = TextDecoration.Underline;     return s; }
        public TextStyle WithStrikethrough()  { var s = Clone(); s.Decoration = TextDecoration.Strikethrough; return s; }
        public TextStyle WithOverline()       { var s = Clone(); s.Decoration = TextDecoration.Overline;      return s; }
        public TextStyle WithNoDecoration()   { var s = Clone(); s.Decoration = TextDecoration.None;          return s; }

        /// <summary>Rotate text 90° counter-clockwise (top-to-bottom writing direction).</summary>
        public TextStyle WithVertical(bool vertical = true)
        {
            var s = Clone(); s.IsVertical = vertical; return s;
        }

        /// <summary>Rotate text 90° clockwise (reads top-to-bottom).</summary>
        public TextStyle WithVerticalDown(bool down = true)
        {
            var s = Clone(); s.IsVerticalDown = down; return s;
        }

        /// <summary>Rotate text 180° about its anchor point.</summary>
        public TextStyle WithUpsideDown(bool upsideDown = true)
        {
            var s = Clone(); s.IsUpsideDown = upsideDown; return s;
        }

        /// <summary>
        /// Lay the text out as a right-to-left paragraph (see <see cref="IsRightToLeft"/>).
        /// Use together with <see cref="TextAlignment.Right"/> when <c>x</c> should be
        /// the right edge of the text run.
        /// </summary>
        public TextStyle WithRightToLeft(bool rtl = true)
        {
            var s = Clone(); s.IsRightToLeft = rtl; return s;
        }

        /// <summary>
        /// Lay every character out in the base direction, without the bidirectional algorithm
        /// (see <see cref="IsBidiOverride"/>).
        /// </summary>
        public TextStyle WithBidiOverride(bool bidiOverride = true)
        {
            var s = Clone(); s.IsBidiOverride = bidiOverride; return s;
        }

        /// <summary>Add <paramref name="points"/> after each space (see <see cref="WordSpacing"/>).</summary>
        public TextStyle WithWordSpacing(float points)
        {
            var s = Clone(); s.WordSpacing = points; return s;
        }

        /// <summary>Measure and draw with the font's pair kerning (see <see cref="Kerning"/>).</summary>
        public TextStyle WithKerning(bool kerning = true)
        {
            var s = Clone(); s.Kerning = kerning; return s;
        }

        /// <summary>Kern no pair beside one of <paramref name="characters"/> (see <see cref="UnkernedCharacters"/>).</summary>
        public TextStyle WithUnkernedCharacters(string? characters)
        {
            var s = Clone(); s.UnkernedCharacters = string.IsNullOrEmpty(characters) ? null : characters; return s;
        }

        /// <summary>Measure with advances in whole units of an inch (see <see cref="AdvanceUnitsPerInch"/>).</summary>
        public TextStyle WithAdvanceUnitsPerInch(int unitsPerInch)
        {
            var s = Clone(); s.AdvanceUnitsPerInch = System.Math.Max(0, unitsPerInch); return s;
        }

        /// <summary>Kern a stretch at a time, in whole units of an inch (see <see cref="StretchKerningUnitsPerInch"/>).</summary>
        public TextStyle WithStretchKerning(int unitsPerInch)
        {
            var s = Clone(); s.StretchKerningUnitsPerInch = System.Math.Max(0, unitsPerInch); return s;
        }
    }
}
