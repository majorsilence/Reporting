/*
 * Copyright (C) 2025 Peter Gill <peter@majorsilence.com>
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Draw2 = Majorsilence.Forms.Drawing;
using Imaging = Majorsilence.Forms.Drawing.Imaging;
using Majorsilence.Pdf;
using Majorsilence.Pdf.Security;
using Majorsilence.Reporting.Rdl.Utility;

namespace Majorsilence.Reporting.Rdl
{
    /// <summary>
    /// PDF renderer that writes PDF directly using the Majorsilence.Pdf library,
    /// without any third-party PDF dependency.
    /// </summary>
    internal sealed class RenderPdf_Raw : RenderBase
    {
        // ── state ─────────────────────────────────────────────────────────────

        private PdfDocument _doc;
        private PdfCanvas   _currentPage;
        private FontRegistry _fontRegistry;
        private readonly PdfSecurity? _security;
        private readonly PdfSignatureOptions? _signature;

        private static readonly int _osPlatform = (int)Environment.OSVersion.Platform;
        private static bool _dejavuFonts;
        private static bool _liberationFonts;

        // RDL face names that map to a metric-compatible bundled family
        private static readonly Dictionary<string, string> _embeddedFontMap =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Calibri"]   = "Carlito",
                ["Carlito"]   = "Carlito",
                ["Cambria"]   = "Caladea",
                ["Caladea"]   = "Caladea",
                ["Noto Sans"] = "NotoSans",
                ["NotoSans"]  = "NotoSans",
            };

        // ── construction ──────────────────────────────────────────────────────

        public RenderPdf_Raw(Report report, IStreamGen sg,
            PdfSecurity? security = null,
            PdfSignatureOptions? signature = null)
            : base(report, sg)
        {
            _security  = security;
            _signature = signature;

            // PDF/A forbids encryption. Majorsilence.Pdf only finds out when the document is saved,
            // after every page has been rendered, so the combination is refused here.
            if (security != null && report.PdfConformance != PdfConformance.None)
                throw new InvalidOperationException(
                    $"Report.PdfConformance is {report.PdfConformance}, and PDF/A cannot be encrypted. " +
                    "Render without PDF security or set Report.PdfConformance to None.");
        }

        // ── RenderBase abstract implementations ───────────────────────────────

        protected internal override void CreateDocument()
        {
            _fontRegistry = BuildFontRegistry();

            Report r = base.Report();
            _kerning = r.ReportDefinition?.Kerning ?? false;
            _unkerned = r.ReportDefinition?.UnkernedCharacters;
            _advanceUnits = r.ReportDefinition?.AdvanceUnitsPerInch ?? 0;
            _stretchUnits = r.ReportDefinition?.StretchKerningUnits ?? 0;
            _dashPattern = r.ReportDefinition?.DashPattern;
            _hairlineDashPattern = r.ReportDefinition?.HairlineDashPattern ?? _dashPattern;
            _doc = PdfDocument.Create()
                .WithAuthor(r.Author ?? "")
                .WithTitle(r.Name   ?? "")
                .WithSubject(r.Description ?? "")
                .WithCreator("Majorsilence Reporting - RenderPdf_Raw")
                .WithFontRegistry(_fontRegistry);

            // Shapes Arabic, Indic and other complex-script text; without HarfBuzz's native library
            // such text is still put in display order, a glyph per character.
            var shaper = HarfBuzzTextShaper.Instance;
            if (shaper != null) _doc.WithTextShaper(shaper);

            if (r.PdfConformance != PdfConformance.None) _doc.WithConformance(r.PdfConformance);
            if (_security  != null) _doc.WithSecurity(_security);
            if (_signature != null) _doc.WithSignature(_signature);
        }

        protected internal override void EndDocument(Stream sg) => _doc.Save(sg);

        protected internal override void CreatePage()
        {
            _currentPage = _doc.AddPage(PageSize.xWidth, PageSize.yHeight);

            // A report that keeps its margins clear (ReportDefn.ClipToMargins) draws the whole page
            // within them. Margins that leave no page are ignored.
            ReportDefn rd = base.Report().ReportDefinition;
            _clippedToMargins = false;
            if (rd == null || !rd.ClipToMargins) return;
            float left = rd.LeftMargin.Points, top = rd.TopMargin.Points;
            float width = rd.PageWidth.Points - left - rd.RightMargin.Points;
            float height = rd.PageHeight.Points - top - rd.BottomMargin.Points;
            if (width <= 0 || height <= 0) return;
            _currentPage.SaveState();
            _currentPage.ClipRectangle(left, top, width, height);
            _clippedToMargins = true;
        }

        protected internal override void BeginClipAcross(float x, float width)
        {
            _currentPage.SaveState();
            _currentPage.ClipRectangle(x, 0, width, PageSize.yHeight);
        }

        protected internal override void EndClipAcross() => _currentPage.RestoreState();

        private bool _clippedToMargins;

        protected internal override void AfterProcessPage()
        {
            if (_clippedToMargins) _currentPage.RestoreState();
        }
        protected internal override void AddBookmark(PageText pt) { }

        // The document map becomes the PDF outline (the bookmarks panel).
        protected internal override void AddDocumentMapLabel(string label, int level, float y)
            => _currentPage.AddBookmark(label, y, level);

        // ── lines ─────────────────────────────────────────────────────────────

        protected internal override void AddLine(float x, float y, float x2, float y2,
            float width, System.Drawing.Color c, BorderStyleEnum ls)
        {
            if (width <= 0) return;
            if (DoubleBorder.TrySplit(ls, width, x, y, x2, y2, out float lineWidth, out float dx, out float dy))
            {
                AddLine(x - dx, y - dy, x2 - dx, y2 - dy, lineWidth, c, BorderStyleEnum.Solid);
                AddLine(x + dx, y + dy, x2 + dx, y2 + dy, lineWidth, c, BorderStyleEnum.Solid);
                return;
            }
            var line = ConvertLineStyle(ls);
            var key = (width, (c.R << 16) | (c.G << 8) | c.B, line);
            if (!_strokeStyles.TryGetValue(key, out var stroke))
            {
                stroke = StrokeStyle.Default
                    .WithWidth(width)
                    .WithColor(PdfColor.FromRgb(c.R, c.G, c.B))
                    .WithLineStyle(line);
                if (DashPatternOf(width) is { } dashes)
                    stroke = stroke.WithDashPattern(dashes.Dash, dashes.Gap);
                _strokeStyles[key] = stroke;
            }
            _currentPage.DrawLine(x, y, x2, y2, stroke);
        }

        // Stroke and fill styles are immutable and a report repeats a handful of them (cell borders,
        // backgrounds), so each distinct one is made once per render.
        private readonly Dictionary<(float Width, int Rgb, LineStyle Line), StrokeStyle> _strokeStyles =
            new Dictionary<(float, int, LineStyle), StrokeStyle>();
        private readonly Dictionary<int, ShapeStyle> _fillStyles = new Dictionary<int, ShapeStyle>();

        // ── images ────────────────────────────────────────────────────────────

        // The last image decoded, and the bytes it came from: a background image is drawn many
        // times over where it repeats.
        private PdfImage _decoded;
        private byte[] _decodedFrom;

        protected internal override void AddImage(string name, StyleInfo si,
            Imaging.ImageFormat imf, float x, float y, float width, float height,
            System.Drawing.RectangleF clipRect, byte[] im, int samplesW, int samplesH,
            string url, string tooltip)
        {
            if (im == null || im.Length == 0) return;

            bool isJpeg = im.Length > 3 && im[0] == 0xFF && im[1] == 0xD8 && im[2] == 0xFF;
            if (isJpeg)
            {
                _currentPage.DrawImage(im, samplesW, samplesH, true, x, y, width, height);
            }
            else
            {
                // Keep the alpha channel: PdfImage.FromRgba stores fully opaque pixels as plain RGB
                // and adds a soft mask (SMask) only when some pixel is not opaque, so a transparent
                // PNG no longer comes out with black where it should be see-through.
                if (!ReferenceEquals(im, _decodedFrom))
                {
                    byte[] rgba = DecodeToRgba(im, ref samplesW, ref samplesH);
                    if (rgba == null) return;
                    _decoded = PdfImage.FromRgba(rgba, samplesW, samplesH);
                    _decodedFrom = im;
                }
                _currentPage.DrawImage(_decoded, x, y, width, height);
            }
            AddAnnotations(x, y, height, width, url, tooltip);
            iAddBorder(si, x, y, height, width);
        }

        // ── shapes ────────────────────────────────────────────────────────────

        protected internal override void AddPolygon(System.Drawing.PointF[] pts, StyleInfo si, string url)
        {
            if (si.BackgroundColor.IsEmpty || pts.Length < 2) return;
            var c = si.BackgroundColor;
            var points = new List<(float x, float y)>(pts.Length);
            foreach (var p in pts) points.Add((p.X, p.Y));
            _currentPage.DrawPolygon(points,
                ShapeStyle.Filled(PdfColor.FromRgb(c.R, c.G, c.B)));
        }

        protected internal override void AddRectangle(float x, float y, float height, float width,
            StyleInfo si, string url, string tooltip)
        {
            if (height > 0 && width > 0 && HasRoundedCorners(si))
            {
                // One closed outline, filled and stroked: its border is the top edge's, as an ellipse's is.
                ShapeStyle style = BuildShapeStyle(si);
                if (style.HasFill || style.HasStroke)
                    _currentPage.DrawRoundedRectangle(x, y, width, height, si.CornerRadiusX, si.CornerRadiusY, style);
                AddAnnotations(x, y, height, width, url, tooltip);
                return;
            }
            if (height > 0 && width > 0 && !si.BackgroundColor.IsEmpty)
                iAddFillRect(x, y, width, height, si.BackgroundColor);
            iAddBorder(si, x, y, height, width);
            AddAnnotations(x, y, height, width, url, tooltip);
        }

        protected internal override void AddBackgroundColor(PageItem pi)
        {
            if (pi.H <= 0 || pi.W <= 0) return;
            var c = pi.SI.BackgroundColor;
            if (pi is PageRectangle && HasRoundedCorners(pi.SI))
                _currentPage.DrawRoundedRectangle(pi.X, pi.Y, pi.W, pi.H, pi.SI.CornerRadiusX, pi.SI.CornerRadiusY,
                    ShapeStyle.Filled(PdfColor.FromRgb(c.R, c.G, c.B)));
            else
                iAddFillRect(pi.X, pi.Y, pi.W, pi.H, c);
        }

        // A rectangle's corners are rounded when it has corner radii and its four edges are drawn
        // alike or not at all; one with an edge left open or styled apart keeps square corners.
        private static bool HasRoundedCorners(StyleInfo si)
        {
            if (si.CornerRadiusX <= 0 || si.CornerRadiusY <= 0) return false;
            bool Drawn(BorderStyleEnum style, float width) => style != BorderStyleEnum.None && width > 0;
            bool top = Drawn(si.BStyleTop, si.BWidthTop);
            if (Drawn(si.BStyleLeft, si.BWidthLeft) != top || Drawn(si.BStyleRight, si.BWidthRight) != top
                || Drawn(si.BStyleBottom, si.BWidthBottom) != top)
                return false;
            return !top
                || si.BStyleLeft == si.BStyleTop && si.BStyleRight == si.BStyleTop && si.BStyleBottom == si.BStyleTop
                && si.BWidthLeft == si.BWidthTop && si.BWidthRight == si.BWidthTop && si.BWidthBottom == si.BWidthTop
                && si.BColorLeft == si.BColorTop && si.BColorRight == si.BColorTop && si.BColorBottom == si.BColorTop;
        }

        protected internal override void AddPie(float x, float y, float height, float width,
            StyleInfo si, string url, string tooltip)
        {
            if (height > 0 && width > 0 && !si.BackgroundColor.IsEmpty)
                iAddFillRect(x, y, width, height, si.BackgroundColor);
            iAddBorder(si, x, y, height, width);
            AddAnnotations(x, y, height, width, url, tooltip);
        }

        protected internal override void AddCurve(System.Drawing.PointF[] pts, StyleInfo si)
        {
            if (pts.Length < 2) return;
            var points = new List<(float x, float y)>(pts.Length);
            foreach (var p in pts) points.Add((p.X, p.Y));
            StrokeStyle stroke = StrokeStyle.Default
                .WithColor(si.BStyleTop != BorderStyleEnum.None
                    ? PdfColor.FromRgb(si.BColorTop.R, si.BColorTop.G, si.BColorTop.B)
                    : PdfColor.Black)
                .WithLineStyle(ConvertLineStyle(si.BStyleTop));
            if (DashPatternOf(stroke.Width) is { } dashes)
                stroke = stroke.WithDashPattern(dashes.Dash, dashes.Gap);
            _currentPage.DrawCurve(points, stroke);
        }

        protected internal override void AddEllipse(float x, float y, float height, float width,
            StyleInfo si, string url)
        {
            _currentPage.DrawEllipse(x, y, width, height, BuildShapeStyle(si));
        }

        // ── text ──────────────────────────────────────────────────────────────

        protected internal override void AddText(float x, float y, float height, float width,
            string[] sa, StyleInfo si, float[] tw, bool bWrap, string url, bool bNoClip, string tooltip, bool bClipSides, bool bNoWrap,
            bool[] wordBroken, float wrapInset)
        {
            if (sa == null || sa.Length == 0) return;

            TextStyle baseStyle = ResolveFont(si, _kerning && !si.Unkerned);
            TextAlignEnum align = HorizontalAlign(si);

            // RenderBase.MeasureString wraps text using System.Drawing/SkiaSharp metrics, which
            // can differ from Majorsilence.Pdf's embedded TrueType metrics.  Re-wrap here using
            // the actual PDF font metrics so that text fits within cell boundaries.
            // Vertical (tb-rl) text is always kept as RenderBase.MeasureString's single unwrapped
            // line (see its own WritingMode check) -- the box's width is the rotated run's
            // thickness, not its available length, so wrapping against it here would split one
            // rotated line into several that then get drawn on top of each other.
            float availableW = width - si.PaddingLeft - si.PaddingRight;
            // Which lines end a paragraph, for justified text: every line but those is spread
            // to the full width. Known only where the lines are wrapped here.
            List<bool> paragraphEnds = null;

            // The actual TrueType font's own ascent/descent, scaled to si.FontSize, rather
            // than treating the font size itself as the glyphs' height: a 10pt Arial's ascent and
            // descent together run taller than 10pt, which is why native GDI rendering spaces
            // multiline text more generously than si.FontSize alone would. The font's line gap
            // is not part of that distance: Reporting Services sets baselines ascent + descent
            // apart, and it made the text 3% too tall down the page.
            var metrics = _currentPage.GetFontMetrics(baseStyle);
            float emHeight = metrics.ascent + metrics.descent;
            float pitch = LinePitch(si, emHeight);
            int maxLines = MaxLines(height, si, bWrap, bNoClip, emHeight, pitch);

            // bNoWrap: the box asked for its lines whole (Textbox, NoWrap); they are cut at its sides below.
            if (!bNoClip && !bNoWrap && availableW > 0 && si.WritingMode != WritingModeEnum.tb_rl && si.WritingMode != WritingModeEnum.tb_lr)
            {
                if (si.TextAlign == TextAlignEnum.Justified)
                    paragraphEnds = new List<bool>();
                // A word wider than the box is broken between its letters, but not in a box that
                // may not grow and has room for one line only: Crystal sets a word on that line
                // whole and cuts it at the box's edge, so its last letter that fits shows in part,
                // where breaking it would leave that letter off.
                // The lines break wrapInset short of the width they are drawn in; a justified
                // line is still spread to the full width below.
                sa = RewrapLines(RejoinSoftWraps(sa, wordBroken), baseStyle, Math.Max(1, availableW - wrapInset), paragraphEnds,
                    breakWords: maxLines != 1);
            }

            // A textbox that may not grow may not draw outside its own rectangle either.
            // bWrap is the item's CanGrow: when it is false the box keeps the height the
            // report gave it, so wrapped lines past that height belong to nothing and used
            // to be painted straight over whatever sits below - in a table, the next row.
            // Clipping them confines an over-long value to its own cell, which is what
            // CanGrow=false means. Every other renderer already gets this for free: the
            // drawing path hands the string to a layout rectangle and the graphics library
            // clips it. This renderer places each line itself, so it has to say so.
            //
            // The pitch is the line pitch above because that is the pitch the loop below draws
            // at, and never fewer than one line: a single line of text is routinely taller than
            // the cell the report sizes for it, and dropping it would blank the report
            // rather than clip it.
            // Parts of a line are placed on their own where the value has a second one, drawn or not.
            bool byStretch = _stretchUnits > 0 && (si.PlacedByStretch || sa.Skip(1).Any(l => !string.IsNullOrWhiteSpace(l)));
            if (maxLines > 0 && sa.Length > maxLines)
                sa = sa.Take(maxLines).ToArray();

            if (!si.BackgroundColor.IsEmpty && height > 0 && width > 0)
                iAddFillRect(x, y, width, height, si.BackgroundColor);

            // Nor may a line that is wider than the box run out of its sides, where the textbox
            // asks for that (bClipSides: it may not grow and is not a table cell - see
            // Textbox.RunPage). Wrapping leaves such a line only where a word is not broken, in a
            // box one line tall or asked not to wrap - a number, a date, a long word - and it used
            // to be drawn whole, over whatever is beside the box (to the left, for right-aligned
            // text). Clipped, an amount too wide for its box keeps the part that lies inside it,
            // as the other renderers' layout
            // rectangle keeps it.
            // The clip is the box inside its padding, where the text is laid out, and is opened
            // only once a line is found to overflow, so a box whose text fits draws as before.
            // It is horizontal only: the lines the box keeps are already settled above.
            bool clipSides = bClipSides && !bNoClip && width > 0 && availableW > 0
                             && si.WritingMode == WritingModeEnum.lr_tb;
            bool clipped = false;

            for (int i = 0; i < sa.Length; i++)
            {
                string text = sa[i];
                if (string.IsNullOrEmpty(text)) continue;

                float textwidth = PlacedWidth(text, baseStyle);
                float startX = x + si.PaddingLeft;
                float startY = y + si.PaddingTop + i * pitch;

                if (si.WritingMode == WritingModeEnum.lr_tb || si.WritingMode == WritingModeEnum.rl_bt)
                {
                    switch (align)
                    {
                        case TextAlignEnum.Center:
                            if (width > 0)
                                startX = x + si.PaddingLeft
                                       + (width - si.PaddingLeft - si.PaddingRight) / 2f
                                       - textwidth / 2f;
                            break;
                        case TextAlignEnum.Right:
                            if (width > 0)
                                startX = x + width - textwidth - si.PaddingRight;
                            break;
                    }

                    switch (si.VerticalAlign)
                    {
                        case VerticalAlignEnum.Middle:
                            if (height > 0)
                            {
                                startY = y + si.PaddingTop
                                       + (height - si.PaddingTop - si.PaddingBottom) / 2f
                                       - emHeight / 2f;
                                if (sa.Length > 1)
                                    startY += sa.Length % 2 == 0
                                        ? -(((sa.Length / 2) - i) * pitch) + pitch / 2f
                                        : -(((sa.Length / 2) - i) * pitch);
                            }
                            break;
                        case VerticalAlignEnum.Bottom:
                            if (height > 0)
                                startY = y + height - si.PaddingBottom - pitch * (sa.Length - i - 1) - emHeight;
                            break;
                    }

                    if (si.WritingMode == WritingModeEnum.rl_bt)
                    {
                        // Lay the line out as horizontal text, then turn it half a revolution about
                        // the centre of the box: the line's start lands on the opposite corner and the
                        // text runs back along it, upside down. Alignment and line order flip with it.
                        float cx = x + width / 2f, cy = y + height / 2f;
                        float rx = 2 * cx - startX, ry = 2 * cy - (startY + metrics.ascent);
                        float rEndX = 2 * cx - (startX + textwidth);
                        _currentPage.DrawText(text, rx, ry, baseStyle.WithUpsideDown());
                        switch (si.TextDecoration)
                        {
                            case TextDecorationEnum.Underline:
                                AddLine(rEndX, ry - 1, rx, ry - 1, 1, si.Color, BorderStyleEnum.Solid);
                                break;
                            case TextDecorationEnum.LineThrough:
                                {
                                    float ly = 2 * cy - (startY + emHeight / 2f + 1);
                                    AddLine(rEndX, ly, rx, ly, 1, si.Color, BorderStyleEnum.Solid);
                                }
                                break;
                            case TextDecorationEnum.Overline:
                                AddLine(rEndX, 2 * cy - (startY + 1), rx, 2 * cy - (startY + 1), 1, si.Color, BorderStyleEnum.Solid);
                                break;
                        }
                        continue;
                    }

                    // A line is drawn at the font's own advances, which can be wider than it is placed by.
                    if (clipSides && !clipped && (textwidth > availableW
                        || _advanceUnits > 0 && _currentPage.MeasureTextWidth(text, baseStyle) > availableW))
                    {
                        // Reaches well past the box above and below: only the sides are cut.
                        float reach = (sa.Length + 1) * Math.Max(pitch, emHeight);
                        _currentPage.SaveState();
                        _currentPage.ClipRectangle(x + si.PaddingLeft, y - reach,
                            availableW, Math.Max(height, 0) + 2 * reach);
                        clipped = true;
                    }

                    float maxX = width > 0
                        ? Math.Min(x + width, startX + textwidth)
                        : startX + textwidth;

                    if (paragraphEnds != null && i < paragraphEnds.Count && !paragraphEnds[i]
                        && DrawJustified(text, x + si.PaddingLeft, startY + metrics.ascent, availableW, baseStyle, si))
                    {
                        startX = x + si.PaddingLeft;    // a spread line fills the box, whichever side it starts from
                        maxX = startX + availableW;
                    }
                    else if (byStretch && StretchFont(text, si) is { } font)
                    {
                        float partX = startX;
                        foreach (var part in font.KerningStretches(text))
                        {
                            string partText = text.Substring(part.Start, part.Length);
                            TextStyle partStyle = ResolveFont(si, part.Kerned);
                            _currentPage.DrawText(partText, partX, startY + metrics.ascent, partStyle);
                            partX += PlacedWidth(partText, partStyle);
                        }
                    }
                    else
                        _currentPage.DrawText(text, startX, startY + metrics.ascent, baseStyle);

                    switch (si.TextDecoration)
                    {
                        case TextDecorationEnum.Underline:
                            AddLine(startX, startY + metrics.ascent + 1,
                                    maxX,   startY + metrics.ascent + 1,
                                    1, si.Color, BorderStyleEnum.Solid);
                            break;
                        case TextDecorationEnum.LineThrough:
                            AddLine(startX, startY + emHeight / 2f + 1,
                                    maxX,   startY + emHeight / 2f + 1,
                                    1, si.Color, BorderStyleEnum.Solid);
                            break;
                        case TextDecorationEnum.Overline:
                            AddLine(startX, startY + 1,
                                    maxX,   startY + 1,
                                    1, si.Color, BorderStyleEnum.Solid);
                            break;
                    }
                }
                else
                {
                    // Vertical text. TextAlign runs along the text, which is now the box's
                    // height; lines stack across its width.
                    //   tb-rl: reads downward, tops of the letters to the right, first line at the right edge.
                    //   tb-lr: reads upward, tops to the left, first line at the left edge.
                    float inner = height - si.PaddingTop - si.PaddingBottom;
                    float offset;       // distance of the run's start from the start edge of its direction
                    switch (align)
                    {
                        case TextAlignEnum.Center: offset = (inner - textwidth) / 2f; break;
                        case TextAlignEnum.Right:  offset = inner - textwidth;        break;
                        default:                   offset = 0f;                       break;
                    }
                    if (height <= 0) offset = 0f;

                    if (si.WritingMode == WritingModeEnum.tb_rl)
                    {
                        float baseX = x + width - si.PaddingRight - si.FontSize * 0.8f - i * pitch;
                        _currentPage.DrawText(text, baseX, y + si.PaddingTop + offset,
                            baseStyle.WithVerticalDown());
                    }
                    else
                    {
                        float baseX = x + si.PaddingLeft + si.FontSize * 0.8f + i * pitch;
                        _currentPage.DrawText(text, baseX, y + height - si.PaddingBottom - offset,
                            baseStyle.WithVertical());
                    }
                }
            }
            if (clipped)
                _currentPage.RestoreState();

            AddAnnotations(x, y, height, width, url, tooltip);
            iAddBorder(si, x, y, height, width);
        }

        // General alignment is the start edge of the text: the right one for a right-to-left box.
        // (Textbox.RunPage has already made a General number or date Right.) So is the last line of
        // a justified paragraph, the one line it does not spread.
        private static TextAlignEnum HorizontalAlign(StyleInfo si) =>
            si.Direction == DirectionEnum.RTL && (si.TextAlign == TextAlignEnum.General || si.TextAlign == TextAlignEnum.Justified)
                ? TextAlignEnum.Right
                : si.TextAlign;

        // Distance between successive baselines: the style's explicit LineHeight when one is
        // set, otherwise the font's own ascent and descent, without its line gap.
        private static float LinePitch(StyleInfo si, float emHeight)
        {
            return si.LineHeight > 0 ? si.LineHeight : emHeight;
        }

        // The lines a box that may not grow (bWrap false) shows, never fewer than one; 0, no
        // limit, for any other box.
        private static int MaxLines(float height, StyleInfo si, bool bWrap, bool bNoClip, float emHeight, float pitch)
        {
            if (bWrap || bNoClip || height <= 0 || pitch <= 0)
                return 0;
            float availableH = height - si.PaddingTop - si.PaddingBottom;
            // The last line needs its letters' height, an em, not a whole pitch: the space
            // a LineHeight leaves below a line belongs to the line after it. Asking a full
            // pitch of the last line too dropped the third line of a box three lines of
            // 14.25pt high that its letters fit, below 41.25pt. With no LineHeight the pitch
            // is the em, and this is the whole lines that fit, as before.
            return Math.Max(1, (int)Math.Floor((availableH - emHeight) / pitch) + 1);
        }

        // ── PDF-accurate text re-wrapping ─────────────────────────────────────

        // RenderBase breaks a long line after the space that ends a word and keeps that space,
        // while a line that ends a paragraph has its trailing spaces trimmed. So a line ending
        // in a space was split only because the graphics library measured the text too wide
        // for the box, not because the PDF font does. Rejoining those lets RewrapLines break
        // them against the metrics that are actually drawn. Without it, a line measured a
        // fraction too wide lost its last word once the box clipped the second line.
        // A word too wide for the line, which RenderBase broke between its letters (wordBroken),
        // is joined up again in the same way, so that it is broken where the PDF font says.
        internal static string[] RejoinSoftWraps(string[] lines, bool[] wordBroken = null)
        {
            // Nothing to rejoin unless a line ends in a space (the common case is one short line).
            bool anySoftWrap = wordBroken != null;
            foreach (string line in lines)
            {
                if (!string.IsNullOrEmpty(line) && line[line.Length - 1] == ' ') { anySoftWrap = true; break; }
            }
            if (!anySoftWrap)
                return lines;

            var joined = new List<string>(lines.Length);
            var current = new System.Text.StringBuilder();
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                current.Append(line);
                if (!string.IsNullOrEmpty(line) && line[line.Length - 1] == ' ')
                    continue;
                if (wordBroken != null && i < wordBroken.Length && wordBroken[i])
                    continue;
                joined.Add(current.ToString());
                current.Clear();
            }
            if (current.Length > 0)
                joined.Add(current.ToString());
            return joined.ToArray();
        }

        // RenderBase wraps text with System.Drawing metrics; we re-check each
        // line against the actual PDF font metrics and split further if needed.
        // paragraphEnds, when given, is filled with one entry per line returned: whether that
        // line ends its paragraph, as opposed to being wrapped onto the next. A line that
        // RenderBase wrapped and RejoinSoftWraps left alone still ends in its space.
        // breakWords false leaves a word wider than the line whole.
        private string[] RewrapLines(string[] lines, TextStyle style, float maxWidth, List<bool> paragraphEnds = null,
            bool breakWords = true)
        {
            List<string> result = null;     // made only when a line has to be split
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrEmpty(line) || _currentPage.MeasureTextWidth(line, style) <= maxWidth)
                {
                    result?.Add(line);
                    paragraphEnds?.Add(string.IsNullOrEmpty(line) || line[line.Length - 1] != ' ');
                    continue;
                }

                if (result == null)
                {
                    result = new List<string>(lines.Length + 1);
                    for (int j = 0; j < i; j++)
                        result.Add(lines[j]);
                }
                int before = result.Count;
                WrapLine(line, style, maxWidth, result, breakWords);
                if (paragraphEnds != null)
                    for (int k = before; k < result.Count; k++)
                        paragraphEnds.Add(k == result.Count - 1);
            }
            return result == null ? lines : result.ToArray();
        }

        // A line spread to the full width, the space between its words shared out evenly, as
        // a justified paragraph's lines are but its last. Every space takes the same width, so two
        // between two words, as after a full stop, are twice as wide as one. False, having drawn
        // nothing, for a line of one word or one that would have to be squeezed to fit.
        // The spaces a line starts with keep their width and only what follows them is spread:
        // a paragraph whose first line opens with a tab, which Textbox.ExpandTabs has made
        // spaces, prints that line indented to the tab stop, as Crystal Reports prints it. It
        // was drawn from the box's edge.
        private bool DrawJustified(string text, float startX, float baseline, float width, TextStyle style, StyleInfo si)
        {
            if (style.IsRightToLeft || HasRightToLeftLetters(text))
                return DrawJustifiedBidi(text, startX, baseline, width, style);

            int lead = 0;
            while (lead < text.Length && text[lead] == ' ') lead++;
            if (lead > 0 && lead < text.Length)
            {
                float indent = _currentPage.MeasureTextWidth(text.Substring(0, lead), style);
                startX += indent;
                width -= indent;
            }
            // Two spaces in a row leave an empty word between them, of no width.
            string[] words = text.Trim().Split(' ');
            if (words.Length < 2) return false;
            if (_advanceUnits > 0)
                return DrawJustifiedInUnits(text.Trim(), startX, baseline, width, style, si);
            float[] widths = new float[words.Length];
            float total = 0;
            for (int w = 0; w < words.Length; w++)
                total += widths[w] = _currentPage.MeasureTextWidth(words[w], style);
            float gap = (width - total) / (words.Length - 1);
            if (gap < _currentPage.MeasureTextWidth(" ", style)) return false;
            float wx = startX;
            for (int w = 0; w < words.Length; w++)
            {
                if (words[w].Length > 0)
                    _currentPage.DrawText(words[w], wx, baseline, style);
                wx += widths[w] + gap;
            }
            return true;
        }

        // DrawJustified for a report that asks for AdvanceUnitsPerInch: what the line's width in those
        // units leaves of the box goes to its spaces in whole units, the odd ones to the last, and each
        // word stands where the line's own advances and the spaces before it put it.
        // Kerned by the stretch, the line's parts follow one another at the font's own advances, and a
        // word is drawn in as many pieces as it has parts.
        private bool DrawJustifiedInUnits(string line, float startX, float baseline, float width, TextStyle style, StyleInfo si)
        {
            int spaces = line.Count(c => c == ' ');
            int spare = (int)Math.Round((width - PlacedWidth(line, style)) * _advanceUnits / 72.0);
            if (spare < 0) return false;
            int passed = 0;
            if (StretchFont(line, si) is { } font)
                foreach (var part in font.KerningStretches(line))
                    startX += DrawWords(line.Substring(part.Start, part.Length), startX, ResolveFont(si, part.Kerned));
            else
                DrawWords(line, startX, style);
            return true;

            float DrawWords(string text, float left, TextStyle drawn)
            {
                float whole = _currentPage.MeasureTextWidth(text, drawn);
                for (int at = 0; at < text.Length;)
                {
                    if (text[at] == ' ') { passed++; at++; continue; }
                    int end = text.IndexOf(' ', at);
                    if (end < 0) end = text.Length;
                    float before = whole - _currentPage.MeasureTextWidth(text.Substring(at), drawn);
                    _currentPage.DrawText(text.Substring(at, end - at),
                        left + before + SpreadUnits(spare, spaces, passed) * 72f / _advanceUnits, baseline, drawn);
                    at = end;
                }
                return whole;
            }
        }

        // The units the first passed of a line's spaces take of its spare ones, each taking as many
        // whole ones as the others and the last of them one more until none is left over.
        internal static int SpreadUnits(int spare, int spaces, int passed) =>
            spaces == 0 ? 0 : spare / spaces * passed + Math.Max(0, passed - (spaces - spare % spaces));

        // The width a line is placed by: its drawn one, or in the units the report asks for.
        private float PlacedWidth(string text, TextStyle style) =>
            _currentPage.MeasureTextWidth(text, _advanceUnits > 0 ? style.WithAdvanceUnitsPerInch(_advanceUnits) : style);

        // A justified line with right-to-left text is drawn as one line, its runs in the order the
        // bidirectional algorithm displays them, with the spare width shared out after its spaces;
        // placing its words one by one from the left would put them in the wrong order.
        private bool DrawJustifiedBidi(string text, float startX, float baseline, float width, TextStyle style)
        {
            string line = text.Trim(' ');
            int spaces = 0;
            foreach (char c in line)
                if (c == ' ') spaces++;
            if (spaces == 0) return false;
            float natural = _currentPage.MeasureTextWidth(line, style);
            float extra = (width - natural) / spaces;
            if (extra <= 0) return false;
            _currentPage.DrawText(line, startX, baseline, style.WithAlignment(Majorsilence.Pdf.TextAlignment.Left).WithWordSpacing(extra));
            return true;
        }

        // Hebrew, Arabic and the other right-to-left scripts, and their presentation forms.
        private static bool HasRightToLeftLetters(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if ((c >= '\u0590' && c <= '\u08FF') || (c >= '\uFB1D' && c <= '\uFDFF') || (c >= '\uFE70' && c <= '\uFEFF'))
                    return true;
                if (char.IsHighSurrogate(c) && i + 1 < text.Length)
                {
                    int cp = char.ConvertToUtf32(c, text[i + 1]);
                    if ((cp >= 0x10800 && cp <= 0x10FFF) || (cp >= 0x1E800 && cp <= 0x1EFFF))
                        return true;
                    i++;
                }
            }
            return false;
        }

        // As a growing box is measured (Style.MeasureString), so that it grows by the lines drawn here.
        private void WrapLine(string text, TextStyle style, float maxWidth, List<string> output, bool breakWords)
        {
            TextWrap.WrapParagraph(text, maxWidth, line => _currentPage.MeasureTextWidth(line, style), output, breakWords);
        }

        // ── font registry construction ────────────────────────────────────────

        // Scanning the font folders is the same work for every report, so it is done once per
        // distinct set of inputs and the result shared. A FontRegistry is only read after it is
        // built (Resolve / Contains / GetFallbackSources), so sharing it between threads is safe.
        // Like InstalledFontScanner's per-folder cache, fonts installed after the first report
        // are not seen until the process restarts.
        private static readonly ConcurrentDictionary<string, Lazy<FontRegistry>> _sharedRegistries =
            new ConcurrentDictionary<string, Lazy<FontRegistry>>(StringComparer.Ordinal);

        private static FontRegistry BuildFontRegistry()
        {
            // FontFolder sets _liberationFonts / _dejavuFonts as a side-effect
            string sysFolder = FontFolder;
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string key = string.Join("|", sysFolder, _liberationFonts, _dejavuFonts, home, IsOSX, _osPlatform, PdfFonts.CacheKey);
            return _sharedRegistries.GetOrAdd(key,
                _ => new Lazy<FontRegistry>(() => BuildFontRegistryUncached(sysFolder))).Value;
        }

        private static FontRegistry BuildFontRegistryUncached(string sysFolder)
        {
            var reg = new FontRegistry();

            // ── bundled fonts (always available via Majorsilence.Forms.Drawing.Common) ──
            string embDir = Majorsilence.Forms.Drawing.FontResourceLoader.GetFontDirectory();
            if (Directory.Exists(embDir))
                reg.AddDirectory(embDir);

            // ── system fonts — explicit registrations for known naming schemes ──

            if (OperatingSystem.IsBrowser())
            {
                // Nothing installed to look for: the bundled fonts registered above are all there is.
            }
            else if (IsOSX)
            {
                // macOS: "Arial.ttf", "Arial Bold.ttf", etc. (spaces in names)
                TryAddFamily(reg, sysFolder, "Arial",
                    r: "Arial.ttf", b: "Arial Bold.ttf",
                    i: "Arial Italic.ttf", bi: "Arial Bold Italic.ttf");
                TryAddFamily(reg, sysFolder, "Times New Roman",
                    r: "Times New Roman.ttf", b: "Times New Roman Bold.ttf",
                    i: "Times New Roman Italic.ttf", bi: "Times New Roman Bold Italic.ttf");
                TryAddFamily(reg, sysFolder, "Courier New",
                    r: "Courier New.ttf", b: "Courier New Bold.ttf",
                    i: "Courier New Italic.ttf", bi: "Courier New Bold Italic.ttf");
                TryAddFamily(reg, sysFolder, "Georgia",
                    r: "Georgia.ttf", b: "Georgia Bold.ttf",
                    i: "Georgia Italic.ttf", bi: "Georgia Bold Italic.ttf");
            }
            else if (_osPlatform == (int)PlatformID.Unix)
            {
                // Liberation fonts follow FamilyName-Variant.ttf — AddDirectory handles them
                if (_liberationFonts || _dejavuFonts)
                    reg.AddDirectory(sysFolder);

                // Additional common Linux locations
                foreach (string dir in new[]
                {
                    "/usr/share/fonts/truetype/liberation",
                    "/usr/share/fonts/truetype/dejavu",
                    "/usr/share/fonts/truetype/noto",
                    "/usr/share/fonts/noto",
                    "/usr/share/fonts/opentype/noto",
                })
                {
                    if (Directory.Exists(dir) && dir != sysFolder)
                        reg.AddDirectory(dir);
                }
            }

            // Every other installed font, under the family name it declares, as on Windows
            // below. Without this, a font installed anywhere but the few folders above, or named
            // any other way, was never found: Microsoft's core fonts install as
            // /usr/share/fonts/truetype/msttcorefonts/Arial.ttf, so a report asking for Arial got
            // the fallback even where Arial was installed. Families registered above keep their
            // registration. Fonts live a folder or more below these roots, so the walk goes down.
            if ((IsOSX || _osPlatform == (int)PlatformID.Unix) && !OperatingSystem.IsBrowser())
            {
                foreach (string dir in InstalledFontRoots())
                    reg.AddInstalledFonts(dir, includeSubfolders: true);
            }
            else if (!OperatingSystem.IsBrowser())
            {
                // Windows: abbreviated filenames (arial.ttf, arialbd.ttf, etc.)
                TryAddFamily(reg, sysFolder, "Arial",
                    r: "arial.ttf", b: "arialbd.ttf",
                    i: "ariali.ttf", bi: "arialbi.ttf");
                TryAddFamily(reg, sysFolder, "Times New Roman",
                    r: "times.ttf", b: "timesbd.ttf",
                    i: "timesi.ttf", bi: "timesbi.ttf");
                TryAddFamily(reg, sysFolder, "Courier New",
                    r: "cour.ttf", b: "courbd.ttf",
                    i: "couri.ttf", bi: "courbi.ttf");
                TryAddFamily(reg, sysFolder, "Calibri",
                    r: "calibri.ttf", b: "calibrib.ttf",
                    i: "calibrii.ttf", bi: "calibriz.ttf");
                TryAddFamily(reg, sysFolder, "Cambria",
                    r: "cambria.ttc", b: "cambriab.ttf",
                    i: "cambriai.ttf", bi: "cambriaz.ttf");
                TryAddFamily(reg, sysFolder, "Georgia",
                    r: "georgia.ttf", b: "georgiab.ttf",
                    i: "georgiai.ttf", bi: "georgiaz.ttf");
                TryAddFamily(reg, sysFolder, "Verdana",
                    r: "verdana.ttf", b: "verdanab.ttf",
                    i: "verdanai.ttf", bi: "verdanaz.ttf");
                TryAddFamily(reg, sysFolder, "Tahoma",
                    r: "tahoma.ttf", b: "tahomabd.ttf",
                    i: null, bi: null);
                TryAddFamily(reg, sysFolder, "Trebuchet MS",
                    r: "trebuc.ttf", b: "trebucbd.ttf",
                    i: "trebucit.ttf", bi: "trebucbi.ttf");

                // Every other installed font, under the family name it declares. Without this
                // any family not listed above rendered as Arial - Impact, Segoe UI, Arial Black,
                // and a cheque's MICR font or a barcode font among them. The families above are
                // registered first and are not overridden. Windows installs fonts per user as
                // well as per machine, and a MICR or barcode font is as likely to be in either.
                reg.AddInstalledFonts(sysFolder);
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (!string.IsNullOrEmpty(localAppData))
                    reg.AddInstalledFonts(Path.Combine(localAppData, "Microsoft", "Windows", "Fonts"));
            }

            // Fonts the application registered: their families replace scanned ones of the same
            // name, and their fallbacks come before the built-in chain below.
            PdfFonts.ApplyTo(reg);

            // ── fallback chain ────────────────────────────────────────────────
            // Prefer wide-coverage fonts; first match wins
            foreach (string fb in new[]
                { "NotoSans", "LiberationSans", "DejaVuSans", "Arial", "Verdana" })
            {
                if (reg.Contains(fb)) { reg.AddFallback(fb); break; }
            }

            AddCjkFallbacks(reg);
            AddComplexScriptFallbacks(reg);

            return reg;
        }

        // Latin fonts have no Arabic, Hebrew or Indic glyphs either. A family for each script goes
        // on the chain, the first one installed of each, so a report in Arial on a machine whose
        // Arial (or its Liberation substitute) lacks them still draws them. Noto Sans Arabic and
        // Noto Sans Hebrew are bundled, so those two scripts always have one.
        private static readonly string[][] ComplexScriptFallbackFamilies =
        {
            // Arabic
            new[] { "Noto Sans Arabic", "NotoSansArabic", "Noto Naskh Arabic", "Segoe UI", "Arial", "Tahoma", "DejaVu Sans" },
            // Hebrew
            new[] { "Noto Sans Hebrew", "NotoSansHebrew", "Segoe UI", "Arial", "David", "DejaVu Sans" },
            // Devanagari
            new[] { "Noto Sans Devanagari", "Noto Serif Devanagari", "Nirmala UI", "Mangal", "Lohit Devanagari", "Kohinoor Devanagari" },
            // Bengali, Tamil, Telugu, Gujarati, Gurmukhi, Kannada, Malayalam
            new[] { "Noto Sans Bengali", "Nirmala UI", "Vrinda", "Lohit Bengali" },
            new[] { "Noto Sans Tamil", "Nirmala UI", "Latha", "Lohit Tamil" },
            new[] { "Noto Sans Telugu", "Nirmala UI", "Gautami", "Lohit Telugu" },
            new[] { "Noto Sans Gujarati", "Nirmala UI", "Shruti", "Lohit Gujarati" },
            new[] { "Noto Sans Gurmukhi", "Nirmala UI", "Raavi", "Lohit Gurmukhi" },
            new[] { "Noto Sans Kannada", "Nirmala UI", "Tunga", "Lohit Kannada" },
            new[] { "Noto Sans Malayalam", "Nirmala UI", "Kartika", "Lohit Malayalam" },
            // Thai
            new[] { "Noto Sans Thai", "Leelawadee UI", "Tahoma", "Thonburi" },
        };

        private static void AddComplexScriptFallbacks(FontRegistry reg)
        {
            var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string[] script in ComplexScriptFallbackFamilies)
            {
                foreach (string family in script)
                {
                    if (!reg.Contains(family)) continue;
                    if (added.Add(family)) reg.AddFallback(family);
                    break;
                }
            }
        }

        // Latin fonts have no CJK glyphs, so Chinese, Japanese or Korean text in a font the
        // machine lacks - or in a Latin font - would draw as .notdef boxes. A CJK family goes
        // on the end of the fallback chain so those characters come from it instead. The chain
        // is consulted per character and its fonts are only loaded when a string needs them.
        // Noto Sans CJK (CFF outlines) is embedded as a subset, so it is a fallback too.
        private static readonly string[] CjkFallbackFamilies =
        {
            // Windows
            "Microsoft YaHei", "Microsoft JhengHei", "Yu Gothic", "Malgun Gothic",
            "SimSun", "SimHei", "DengXian", "MingLiU", "MS Gothic",
            // Linux
            "WenQuanYi Micro Hei", "WenQuanYi Zen Hei", "Droid Sans Fallback",
            "AR PL UMing CN", "AR PL UKai CN",
            "Noto Sans CJK SC", "Noto Sans CJK JP", "Noto Sans CJK TC", "Noto Sans CJK KR", "Noto Sans CJK HK",
            // macOS
            "PingFang SC", "PingFang TC", "STHeiti", "Apple SD Gothic Neo",
        };

        private static readonly string[] CjkFontDirectories =
        {
            "/usr/share/fonts/truetype/wqy",
            "/usr/share/fonts/wenquanyi/wqy-microhei",
            "/usr/share/fonts/wenquanyi/wqy-zenhei",
            "/usr/share/fonts/truetype/droid",
            "/usr/share/fonts/truetype/arphic",
            "/usr/share/fonts/opentype/noto",
            "/System/Library/Fonts",
            "/Library/Fonts",
        };

        private static void AddCjkFallbacks(FontRegistry reg)
        {
            // Windows fonts were all registered above; elsewhere the CJK fonts live in
            // folders that are not otherwise scanned.
            if (IsOSX || _osPlatform == (int)PlatformID.Unix)
            {
                foreach (string dir in CjkFontDirectories)
                    reg.AddInstalledFonts(dir);
            }

            foreach (string family in CjkFallbackFamilies)
                if (reg.Contains(family)) reg.AddFallback(family);
        }

        // Register a font family only if at least one variant file exists.
        private static void TryAddFamily(FontRegistry reg, string folder,
            string family, string r, string b, string i, string bi)
        {
            string rPath  = r  != null && File.Exists(Path.Combine(folder, r))  ? Path.Combine(folder, r)  : null;
            string bPath  = b  != null && File.Exists(Path.Combine(folder, b))  ? Path.Combine(folder, b)  : null;
            string iPath  = i  != null && File.Exists(Path.Combine(folder, i))  ? Path.Combine(folder, i)  : null;
            string biPath = bi != null && File.Exists(Path.Combine(folder, bi)) ? Path.Combine(folder, bi) : null;

            if (rPath != null || bPath != null || iPath != null || biPath != null)
                reg.AddFamily(family, rPath, bPath, iPath, biPath);
        }

        // ── font resolution ───────────────────────────────────────────────────

        private static string NormalizeFace(string face)
        {
            switch (face?.ToLowerInvariant())
            {
                case "times": case "times-roman": case "times roman":
                case "timesnewroman": case "times new roman":
                case "timesnewromanps": case "timesnewromanpsmt": case "serif":
                    return "Times New Roman";

                case "courier": case "couriernew": case "courier new":
                case "couriernewpsmt": case "monospace":
                    return "Courier New";

                case "symbol":                               return "Symbol";
                case "zapfdingbats":                         return "ZapfDingbats";
                case "wingdings": case "wingding":           return "Wingdings";

                default: return face;
            }
        }

        // Where Linux and macOS keep installed fonts, system-wide and per user.
        private static IEnumerable<string> InstalledFontRoots()
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (IsOSX)
            {
                yield return "/System/Library/Fonts";
                yield return "/Library/Fonts";
                if (!string.IsNullOrEmpty(home)) yield return Path.Combine(home, "Library", "Fonts");
            }
            else
            {
                yield return "/usr/share/fonts";
                yield return "/usr/local/share/fonts";
                if (!string.IsNullOrEmpty(home))
                {
                    yield return Path.Combine(home, ".local", "share", "fonts");
                    yield return Path.Combine(home, ".fonts");
                }
            }
        }

        private static string MapFaceToRegistryFamily(FontRegistry registry, string face)
        {
            switch (face)
            {
                // The font itself when it is installed, as for every other family below; the
                // metric-compatible Liberation font only when it is not.
                case "Times New Roman":
                    if (registry.Contains("Times New Roman"))  return "Times New Roman";
                    if (registry.Contains("LiberationSerif"))  return "LiberationSerif";
                    return null;

                case "Courier New":
                    if (registry.Contains("Courier New"))      return "Courier New";
                    if (registry.Contains("LiberationMono"))   return "LiberationMono";
                    return null;

                case "Symbol":
                case "ZapfDingbats":
                    return null; // handled as standard Type-1 below

                // Wingdings itself where it is installed: its glyphs are its own, and the
                // standard dingbats font has other pictures at the same characters.
                case "Wingdings":
                    return registry.Contains("Wingdings") ? "Wingdings" : null;

                default:
                    // The font itself, when it is there. A metric-compatible substitute is for
                    // when it is not: with every installed font registered, a machine that has
                    // both Calibri and Carlito (LibreOffice installs the latter) would otherwise
                    // draw a report's Calibri in Carlito.
                    if (registry.Contains(face)) return face;

                    // Metric-compatible substitution table (Calibri→Carlito etc.)
                    if (_embeddedFontMap.TryGetValue(face, out string mapped)
                        && registry.Contains(mapped))
                        return mapped;

                    // Helvetica/Arial treated as sans-serif default
                    if (registry.Contains("LiberationSans")) return "LiberationSans";
                    if (registry.Contains("Arial"))          return "Arial";
                    return null;
            }
        }

        // The fonts DrawnFont has read, one per font of the shared registry.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FontSource, TrueTypeFont> _drawnFonts =
            new System.Runtime.CompilerServices.ConditionalWeakTable<FontSource, TrueTypeFont>();

        /// <summary>
        /// The font text in <paramref name="family"/> is drawn in here, chosen as BuildTextStyle
        /// chooses it; null when it is drawn in a standard Type-1 font or the font cannot be read.
        /// A growing box is measured in it (Style), so that it grows by the lines drawn here: the
        /// graphics library measures a family the machine lacks in the system's fallback, while
        /// this renderer draws it in the font it was registered with, or in its substitute.
        /// </summary>
        internal static TrueTypeFont DrawnFont(string family, bool bold, bool italic)
        {
            FontRegistry registry = BuildFontRegistry();
            string face = MapFaceToRegistryFamily(registry, NormalizeFace(family));
            FontSource src = face == null ? null : registry.Resolve(face, bold, italic);
            if (src == null)
                return null;
            try
            {
                return _drawnFonts.GetValue(src, s => s.Data != null
                    ? new TrueTypeFont(s.Data)
                    : s.FaceIndex == 0 ? new TrueTypeFont(s.Path) : new TrueTypeFont(File.ReadAllBytes(s.Path), s.FaceIndex));
            }
            catch (Exception)
            {
                return null;    // drawing it fails as well; the box is measured as before
            }
        }

        // TextStyle is immutable, and the style ResolveFont builds depends only on these values, so one
        // is made per distinct combination per render rather than per text item (each With* call clones).
        private readonly Dictionary<(string Family, float Size, int Rgb, bool Bold, bool Italic, int Flags), TextStyle> _textStyles =
            new Dictionary<(string, float, int, bool, bool, int), TextStyle>();

        // The report asks for the font's pair kerning (ReportDefn.Kerning).
        private bool _kerning;

        // The characters it kerns no pair beside (ReportDefn.UnkernedCharacters).
        private string _unkerned;

        // The units it places text in (ReportDefn.AdvanceUnitsPerInch); 0 for none.
        private int _advanceUnits;

        // The units it kerns text in, a stretch at a time (ReportDefn.StretchKerningUnits); 0 for pair by pair.
        private int _stretchUnits;

        // The font to draw a line's kerned and unkerned parts in, each on its own; null to draw it whole:
        // it is one such part already, or not all in the one font, or not simply left to right.
        private TrueTypeFont StretchFont(string text, StyleInfo si)
        {
            if (_stretchUnits <= 0 || si.Unkerned || si.Direction == DirectionEnum.RTL || HasRightToLeftLetters(text))
                return null;
            var key = (si.FontFamily, si.IsFontBold(), si.FontStyle == FontStyleEnum.Italic);
            if (!_stretchFonts.TryGetValue(key, out var font))
                _stretchFonts[key] = font = DrawnFont(key.FontFamily, key.Item2, key.Item3);
            return font != null && Style.HasEveryCharacter(font, text) ? font : null;
        }

        private readonly Dictionary<(string FontFamily, bool, bool), TrueTypeFont> _stretchFonts =
            new Dictionary<(string, bool, bool), TrueTypeFont>();

        private TextStyle ResolveFont(StyleInfo si, bool kerning)
        {
            bool bold   = si.IsFontBold();
            bool italic = si.FontStyle == FontStyleEnum.Italic;
            bool rtl = si.Direction == DirectionEnum.RTL;
            bool bidiOverride = si.UnicodeBiDirectional == UnicodeBiDirectionalEnum.BiDi_Override;
            var key = (si.FontFamily ?? "", si.FontSize, (si.Color.R << 16) | (si.Color.G << 8) | si.Color.B, bold, italic,
                (rtl ? 1 : 0) | (bidiOverride ? 2 : 0) | (kerning ? 4 : 0));
            if (!_textStyles.TryGetValue(key, out var style))
            {
                style = BuildTextStyle(si, bold, italic);
                // Direction is the paragraph's base direction for the bidirectional algorithm;
                // Bidi-Override lays every character out in it. (Embed is Normal here: a text box
                // is a paragraph of its own, with nothing around it to embed in.)
                if (rtl) style = style.WithRightToLeft();
                if (bidiOverride) style = style.WithBidiOverride();
                if (kerning) style = style.WithKerning().WithUnkernedCharacters(_unkerned).WithStretchKerning(_stretchUnits);
                _textStyles[key] = style;
            }
            return style;
        }

        private TextStyle BuildTextStyle(StyleInfo si, bool bold, bool italic)
        {
            string face = NormalizeFace(si.FontFamily);

            var baseStyle = TextStyle.Default
                .WithSize(si.FontSize)
                .WithColor(PdfColor.FromRgb(si.Color.R, si.Color.G, si.Color.B))
                .WithBold(bold)
                .WithItalic(italic);

            // Try the registry first — handles embedding, variants, and fallback automatically
            string registryFamily = MapFaceToRegistryFamily(_fontRegistry, face);
            if (registryFamily != null)
                return baseStyle.WithFamily(registryFamily);

            // PDF/A requires every font to be embedded, and the standard Type-1 fonts below are not.
            if (base.Report().PdfConformance != PdfConformance.None)
                return baseStyle.WithFamily(EmbeddedStandIn(_fontRegistry, face));

			// Symbol and ZapfDingbats have no TTF equivalent — use standard Type-1, even when a
			// host font has the same family name as their glyphs may use a different encoding.
			if (face == "Symbol")       return baseStyle.WithStandardFont("Symbol");
			if (face == "ZapfDingbats" || face == "Wingdings") return baseStyle.WithStandardFont("ZapfDingbats");

            // Final fallback: standard Helvetica Type-1 (no embedding, WinAnsi only)
            string helvName = bold && italic ? "Helvetica-BoldOblique"
                            : bold           ? "Helvetica-Bold"
                            : italic         ? "Helvetica-Oblique"
                                             : "Helvetica";
            return baseStyle.WithFamily(helvName);
        }

        /// <summary>
        /// The registered family a face is drawn in under PDF/A where it would otherwise be drawn in
        /// a standard Type-1 font: the Symbol or dingbats font itself when it is installed, the
        /// bundled Liberation Sans (metric-compatible with Helvetica) for any other face.
        /// </summary>
        internal static string EmbeddedStandIn(FontRegistry registry, string face)
        {
            string[] candidates = face switch
            {
                "Symbol"       => new[] { "Symbol" },
                "ZapfDingbats" => new[] { "ZapfDingbats", "Zapf Dingbats", "ZapfDingbatsITC" },
                "Wingdings"    => new[] { "Wingdings" },
                _              => new[] { "LiberationSans", "Arial" },
            };
            foreach (string family in candidates)
                if (registry.Contains(family)) return family;

            // A symbol font's characters stand for its own pictures, so another font would draw
            // other text; and with no font found at all nothing can be embedded.
            throw new InvalidOperationException(
                $"Report.PdfConformance requires every font to be embedded, but no installed font can draw '{face}'" +
                (candidates[0] == "LiberationSans"
                    ? " (the bundled fonts were not found). "
                    : $": install the {face} font, or use another font in the report. ") +
                "Set Report.PdfConformance to None to draw it in a standard font that is not embedded.");
        }

        // ── private drawing helpers ───────────────────────────────────────────

        private void iAddFillRect(float x, float y, float width, float height, System.Drawing.Color c)
        {
            int rgb = (c.R << 16) | (c.G << 8) | c.B;
            if (!_fillStyles.TryGetValue(rgb, out var fill))
            {
                fill = ShapeStyle.Filled(PdfColor.FromRgb(c.R, c.G, c.B));
                _fillStyles[rgb] = fill;
            }
            _currentPage.DrawRectangle(x, y, width, height, fill);
        }

        private ShapeStyle BuildShapeStyle(StyleInfo si)
        {
            ShapeStyle style = ShapeStyle.Empty;
            if (!si.BackgroundColor.IsEmpty)
            {
                var bc = si.BackgroundColor;
                style = style.WithFill(PdfColor.FromRgb(bc.R, bc.G, bc.B));
            }
            if (si.BStyleTop != BorderStyleEnum.None && si.BWidthTop > 0)
            {
                var sc = si.BColorTop;
                style = style.WithStroke(PdfColor.FromRgb(sc.R, sc.G, sc.B), si.BWidthTop)
                             .WithLineStyle(ConvertLineStyle(si.BStyleTop));
                if (DashPatternOf(si.BWidthTop) is { } dashes)
                    style = style.WithDashPattern(dashes.Dash, dashes.Gap);
            }
            return style;
        }

        private void iAddBorder(StyleInfo si, float x, float y, float height, float width)
        {
            if (height <= 0 || width <= 0) return;
            float xr = x + width, yb = y + height;
            AddEdge(x,  y,  xr, y,  si.BWidthTop,    si.BColorTop,    si.BStyleTop);
            AddEdge(xr, y,  xr, yb, si.BWidthRight,  si.BColorRight,  si.BStyleRight);
            AddEdge(x,  y,  x,  yb, si.BWidthLeft,   si.BColorLeft,   si.BStyleLeft);
            // A report that sets its dashes has a bottom edge's start at the right (ReportDefn.DashPattern).
            AddEdge(x,  yb, xr, yb, si.BWidthBottom, si.BColorBottom, si.BStyleBottom,
                fromEnd: _dashPattern != null && si.BStyleBottom == BorderStyleEnum.Dashed);
        }

        // One edge of a border. Its line is centred on the edge and runs half its width past each
        // end, so that two edges meet in a square corner; stopped at the corner, each left half a
        // line's width of it open.
        private void AddEdge(float x, float y, float x2, float y2, float width, System.Drawing.Color c, BorderStyleEnum style,
            bool fromEnd = false)
        {
            if (style == BorderStyleEnum.None || width <= 0) return;
            float end = DoubleBorder.TrySplit(style, width, x, y, x2, y2, out float lineWidth, out _, out _)
                ? lineWidth / 2 : width / 2;
            if (y == y2) { x -= end; x2 += end; }
            else { y -= end; y2 += end; }
            if (fromEnd) AddLine(x2, y2, x, y, width, c, style);
            else AddLine(x, y, x2, y2, width, c, style);
        }

        private void AddAnnotations(float x, float y, float height, float width,
            string url, string tooltip)
        {
            // ToolTips are an interactive-HTML feature; SSRS drops them in PDF output, and a
            // Text annotation would show as a sticky-note icon on every tooltipped item.
            if (!string.IsNullOrEmpty(url))
                _currentPage.AddLink(x, y, width, height, url);
        }

        // The dash and gap lengths the report sets, and those for its hairlines (ReportDefn.DashPattern);
        // null for the PDF writer's own.
        private (float Dash, float Gap)? _dashPattern, _hairlineDashPattern;

        private (float Dash, float Gap)? DashPatternOf(float width) => width < 0.5f ? _hairlineDashPattern : _dashPattern;

        private static LineStyle ConvertLineStyle(BorderStyleEnum ls)
        {
            switch (ls)
            {
                case BorderStyleEnum.Dashed: return LineStyle.Dashed;
                case BorderStyleEnum.Dotted: return LineStyle.Dotted;
                default:                     return LineStyle.Solid;
            }
        }

        // ── OS helpers ────────────────────────────────────────────────────────

        private static bool IsOSX => System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(
            System.Runtime.InteropServices.OSPlatform.OSX);

        private static string FontFolder
        {
            get
            {
                // The browser has no system fonts; only the fonts bundled with Majorsilence.Forms.Drawing exist.
                if (OperatingSystem.IsBrowser())
                { _liberationFonts = true; return Majorsilence.Forms.Drawing.FontResourceLoader.GetFontDirectory(); }

                if (IsOSX) return "/System/Library/Fonts/Supplemental";

                if (_osPlatform == (int)PlatformID.Unix)
                {
                    if (Directory.Exists("/usr/share/fonts/truetype/msttcorefonts"))
                        return "/usr/share/fonts/truetype/msttcorefonts";
                    if (Directory.Exists("/usr/share/fonts/truetype/liberation"))
                    { _liberationFonts = true; return "/usr/share/fonts/truetype/liberation"; }
                    if (Directory.Exists("/usr/share/fonts/truetype/dejavu"))
                    { _dejavuFonts = true; return "/usr/share/fonts/truetype/dejavu"; }
                    _liberationFonts = true;
                    return Majorsilence.Forms.Drawing.FontResourceLoader.GetFontDirectory();
                }

                DirectoryInfo winDir = Directory.GetParent(
                    Environment.GetFolderPath(Environment.SpecialFolder.System));
                return Path.Combine(winDir.FullName, "Fonts");
            }
        }

        // ── image decoding ────────────────────────────────────────────────────

        private static byte[] DecodeToRgba(byte[] data, ref int samplesW, ref int samplesH)
        {
            try
            {
                using var ms  = new MemoryStream(data);
                using var img = new Majorsilence.Forms.Drawing.Bitmap(ms);
                samplesW = img.Width;
                samplesH = img.Height;
                var rgba = new byte[samplesW * samplesH * 4];
                int idx = 0;
                for (int row = 0; row < samplesH; row++)
                    for (int col = 0; col < samplesW; col++)
                    {
                        var px = img.GetPixel(col, row);
                        rgba[idx++] = px.R;
                        rgba[idx++] = px.G;
                        rgba[idx++] = px.B;
                        rgba[idx++] = px.A;
                    }
                return rgba;
            }
            catch
            {
                return null;
            }
        }
    }
}
