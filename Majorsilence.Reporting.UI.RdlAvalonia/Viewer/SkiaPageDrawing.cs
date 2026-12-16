using System;
using System.Collections.Generic;
using Majorsilence.Reporting.Rdl;
using Drawing = Majorsilence.Forms.Drawing;

namespace Majorsilence.Reporting.UI.RdlAvalonia.Viewer
{
    /// <summary>
    /// Renders report pages to SkiaSharp graphics surface
    /// </summary>
    public class SkiaPageDrawing
    {
        private readonly Pages _pages;
        private readonly float _zoom;

        public SkiaPageDrawing(Pages pages, float zoom = 1.0f)
        {
            _pages = pages;
            _zoom = zoom;
        }

        /// <summary>
        /// Converts a color from the RdlEngine (which may be System.System.Drawing.Color or Majorsilence.Forms.System.Drawing.Color
        /// depending on build configuration) to Majorsilence.Forms.System.Drawing.Color
        /// </summary>
        private static System.Drawing.Color ToDrawingColor(dynamic color)
        {
            return System.Drawing.Color.FromArgb(color.A, color.R, color.G, color.B);
        }
        
        /// <summary>
        /// Gets a default black color
        /// </summary>
        private static System.Drawing.Color DefaultBlack => System.Drawing.Color.Black;
        
        /// <summary>
        /// Gets a default empty/transparent color
        /// </summary>
        private static System.Drawing.Color DefaultEmpty => System.Drawing.Color.Empty;

        public void Draw(Majorsilence.Forms.Drawing.Graphics g, int pageIndex)
        {
            if (_pages == null || pageIndex < 0 || pageIndex >= _pages.PageCount)
            {
                return;
            }

            var page = _pages[pageIndex];
            ProcessPage(g, page);
        }

        private void ProcessPage(Drawing.Graphics g, Page page)
        {
            if (page == null)
            {
                return;
            }

            foreach (PageItem pi in page)
            {
                if (pi == null)
                {
                    continue;
                }

                if (pi is PageTextHtml)
                {
                    ProcessHtml(pi as PageTextHtml, g);
                    continue;
                }

                if (pi is PageLine)
                {
                    var pl = pi as PageLine;
                    DrawLine(pl, g);
                    continue;
                }

                var rect = new System.Drawing.Rectangle(
                    (int)ConvertXtoPixels(pi.X),
                    (int)ConvertYtoPixels(pi.Y),
                    (int)ConvertXtoPixels(pi.W),
                    (int)ConvertYtoPixels(pi.H)
                );

                if (pi is PageText)
                {
                    var pt = pi as PageText;
                    DrawRectBackground(pi.SI, g, rect);
                    DrawString(pt, g, rect);
                    DrawItemBorders(pi.SI, g, rect);
                }
                else if (pi is PageImage)
                {
                    var i = pi as PageImage;
                    DrawRectBackground(pi.SI, g, rect);
                    DrawImage(i, g, rect);
                    DrawItemBorders(pi.SI, g, rect);
                }
                else if (pi is PageRectangle)
                {
                    DrawRectBackground(pi.SI, g, rect);
                    DrawItemBorders(pi.SI, g, rect);
                }
                else if (pi is PageEllipse)
                {
                    var pe = pi as PageEllipse;
                    DrawEllipse(pe, g, rect);
                }
                else if (pi is PagePie)
                {
                    var pp = pi as PagePie;
                    DrawPie(pp, g, rect);
                }
                else if (pi is PagePolygon)
                {
                    var ppo = pi as PagePolygon;
                    DrawPolygon(ppo, g, rect);
                }
                else if (pi is PageCurve)
                {
                    var pc = pi as PageCurve;
                    DrawCurve(pc, g, rect);
                }
            }
        }

        private void DrawRectBackground(StyleInfo? si, Drawing.Graphics g, System.Drawing.Rectangle rect)
        {
            if (si == null)
                return;

            var bgColor = ToDrawingColor(si.BackgroundColor);
            if (bgColor != System.Drawing.Color.Empty)
            {
                using var brush = new Drawing.SolidBrush(bgColor);
                g.FillRectangle(brush, rect);
            }

            if (si.BackgroundImage != null)
                DrawImage(si.BackgroundImage, g, rect);
        }

        private void DrawItemBorders(StyleInfo? si, Drawing.Graphics g, System.Drawing.Rectangle rect)
        {
            if (si == null)
                return;

            DrawBorderLine(g, si.BStyleLeft,   ToDrawingColor(si.BColorLeft),   si.BWidthLeft,
                new System.Drawing.Point(rect.Left,  rect.Top),    new System.Drawing.Point(rect.Left,  rect.Bottom));
            DrawBorderLine(g, si.BStyleRight,  ToDrawingColor(si.BColorRight),  si.BWidthRight,
                new System.Drawing.Point(rect.Right, rect.Top),    new System.Drawing.Point(rect.Right, rect.Bottom));
            DrawBorderLine(g, si.BStyleTop,    ToDrawingColor(si.BColorTop),    si.BWidthTop,
                new System.Drawing.Point(rect.Left,  rect.Top),    new System.Drawing.Point(rect.Right, rect.Top));
            DrawBorderLine(g, si.BStyleBottom, ToDrawingColor(si.BColorBottom), si.BWidthBottom,
                new System.Drawing.Point(rect.Left,  rect.Bottom), new System.Drawing.Point(rect.Right, rect.Bottom));
        }

        private void DrawBorderLine(Drawing.Graphics g, BorderStyleEnum style, System.Drawing.Color color,
            float width, System.Drawing.Point from, System.Drawing.Point to)
        {
            if (style == BorderStyleEnum.None)
                return;

            // Default to black when the RDL omits an explicit border colour
            var effectiveColor = (color == System.Drawing.Color.Empty) ? System.Drawing.Color.Black : color;
            if (DoubleBorder.TrySplit(style, width, from.X, from.Y, to.X, to.Y, out float lineWidth, out float dx, out float dy))
            {
                using var line = CreatePen(effectiveColor, BorderStyleEnum.Solid, lineWidth);
                g.DrawLine(line!, from.X - dx, from.Y - dy, to.X - dx, to.Y - dy);
                g.DrawLine(line!, from.X + dx, from.Y + dy, to.X + dx, to.Y + dy);
                return;
            }
            var pen = CreatePen(effectiveColor, style, width);
            if (pen != null)
            {
                g.DrawLine(pen, from, to);
                pen.Dispose();
            }
        }

        private void ProcessHtml(PageTextHtml? pth, Drawing.Graphics g)
        {
            if (pth == null)
            {
                return;
            }

            // PageTextHtml contains nested PageItems that we can process
            // Draw the text content if available
            if (!string.IsNullOrEmpty(pth.Text))
            {
                var rect = new System.Drawing.Rectangle(
                    (int)ConvertXtoPixels(pth.X),
                    (int)ConvertYtoPixels(pth.Y),
                    (int)ConvertXtoPixels(pth.W),
                    (int)ConvertYtoPixels(pth.H)
                );
                
                var font = GetFont(pth);
                var brush = GetBrush(pth.SI != null ? ToDrawingColor(pth.SI.Color) : DefaultBlack);
                
                if (font != null && brush != null)
                {
                    var stringFormat = GetStringFormat(pth);
                    g.DrawString(pth.Text, font, brush, rect, stringFormat);
                    font.Dispose();
                    brush.Dispose();
                }
            }
        }

        private void DrawLine(PageLine? pl, Drawing.Graphics g)
        {
            if (pl == null || pl.SI == null)
            {
                return;
            }

            var pen = CreatePen(ToDrawingColor(pl.SI.BColorLeft), pl.SI.BStyleLeft, pl.SI.BWidthLeft);
            if (pen != null)
            {
                g.DrawLine(pen,
                    new System.Drawing.Point((int)ConvertXtoPixels(pl.X), (int)ConvertYtoPixels(pl.Y)),
                    new System.Drawing.Point((int)ConvertXtoPixels(pl.X2), (int)ConvertYtoPixels(pl.Y2)));
                pen.Dispose();
            }
        }

        private void DrawString(PageText? pt, Drawing.Graphics g, System.Drawing.Rectangle rect)
        {
            if (pt == null || string.IsNullOrEmpty(pt.Text))
            {
                return;
            }

            var font = GetFont(pt);
            var brush = GetBrush(pt.SI != null ? ToDrawingColor(pt.SI.Color) : DefaultBlack);

            if (font != null && brush != null)
            {
                var stringFormat = GetStringFormat(pt);
                var textRect = ApplyPadding(rect, pt.SI);
                if (pt.ToggleKey != null)
                {   // the text moves right past the +/- drawn before it
                    int space = (int)(PageItem.ToggleGlyphSpace * _zoom);
                    textRect = new System.Drawing.Rectangle(textRect.X + space, textRect.Y,
                        Math.Max(0, textRect.Width - space), textRect.Height);
                    DrawToggleGlyph(pt, g);
                }
                if (pt.UserSortKey != null)
                {   // the text keeps left of the sort glyph drawn after it
                    int space = (int)(PageItem.UserSortGlyphSpace * _zoom);
                    textRect = new System.Drawing.Rectangle(textRect.X, textRect.Y,
                        Math.Max(0, textRect.Width - space), textRect.Height);
                    DrawUserSortGlyph(pt, g);
                }
                g.DrawString(pt.Text, font, brush, textRect, stringFormat);
                font.Dispose();
                brush.Dispose();
            }
        }

        // The drill-down +/- of a toggle textbox: a small box before its text, with a plus when
        // what it toggles is hidden and a minus when it shows.
        private void DrawToggleGlyph(PageText pt, Drawing.Graphics g)
        {
            pt.GetToggleGlyphBounds(out float gx, out float gy, out float gsize);
            float x = ConvertXtoPixels(gx);
            float y = ConvertYtoPixels(gy);
            float size = Math.Max(5f, gsize * _zoom);
            float bar = Math.Max(1f, size / 7f);
            float inset = size / 4f;

            var ink = pt.SI != null ? ToDrawingColor(pt.SI.Color) : DefaultBlack;
            using var fill = new Drawing.SolidBrush(System.Drawing.Color.White);
            using var mark = new Drawing.SolidBrush(ink);
            g.FillRectangle(fill, new System.Drawing.RectangleF(x, y, size, size));
            var pen = new Drawing.Pen(ink, 1);
            g.DrawRectangle(pen, new System.Drawing.Rectangle((int)x, (int)y, (int)size, (int)size));
            g.FillRectangle(mark, new System.Drawing.RectangleF(x + inset, y + (size - bar) / 2, size - 2 * inset, bar));
            if (!pt.ToggleExpanded)     // vertical bar: the plus
                g.FillRectangle(mark, new System.Drawing.RectangleF(x + (size - bar) / 2, y + inset, bar, size - 2 * inset));
        }

        // The sort glyph of a sort header, after its text: an up triangle when the report is sorted
        // by it ascending, a down one when descending, and both, smaller, when it is not.
        private void DrawUserSortGlyph(PageText pt, Drawing.Graphics g)
        {
            pt.GetUserSortGlyphBounds(out float gx, out float gy, out float gsize);
            float size = Math.Max(5f, gsize * _zoom);
            float x = ConvertXtoPixels(gx) + (gsize * _zoom - size) / 2;
            float y = ConvertYtoPixels(gy) + (gsize * _zoom - size) / 2;

            var ink = pt.SI != null ? ToDrawingColor(pt.SI.Color) : DefaultBlack;
            using var mark = new Drawing.SolidBrush(ink);
            foreach (float[] t in PageItem.GetUserSortGlyphTriangles(pt.UserSortDirection, x, y, size))
                g.FillPolygon(mark, new[]
                {
                    new System.Drawing.PointF(t[0], t[1]), new System.Drawing.PointF(t[2], t[3]),
                    new System.Drawing.PointF(t[4], t[5]),
                });
        }

        private System.Drawing.Rectangle ApplyPadding(System.Drawing.Rectangle rect, StyleInfo? si)
        {
            if (si == null)
                return rect;

            int left   = (int)ConvertXtoPixels(si.PaddingLeft);
            int top    = (int)ConvertYtoPixels(si.PaddingTop);
            int right  = (int)ConvertXtoPixels(si.PaddingRight);
            int bottom = (int)ConvertYtoPixels(si.PaddingBottom);

            return new System.Drawing.Rectangle(
                rect.X + left,
                rect.Y + top,
                Math.Max(0, rect.Width  - left - right),
                Math.Max(0, rect.Height - top  - bottom));
        }

        private void DrawImage(PageImage? pi, Drawing.Graphics g, System.Drawing.Rectangle rect)
        {
            if (pi == null)
            {
                return;
            }

            try
            {
                // Request the image at the exact pixel dimensions of the display
                // rectangle so that custom report items (barcodes, QR codes, etc.)
                // are generated at the right size and not stretched or squashed when
                // rows have different heights.
                var imageData = pi.GetImageData(Math.Max(1, rect.Width), Math.Max(1, rect.Height));
                if (imageData != null && imageData.Length > 0)
                {
                    using var ms = new System.IO.MemoryStream(imageData);
                    using var bitmap = new Drawing.Bitmap(ms);
                    g.DrawImage(bitmap, rect);
                }
            }
            catch
            {
                // Silently ignore image drawing errors
            }
        }

        private void DrawEllipse(PageEllipse? pe, Drawing.Graphics g, System.Drawing.Rectangle rect)
        {
            if (pe == null || pe.SI == null)
            {
                return;
            }

            var brush = GetBrush(ToDrawingColor(pe.SI.BackgroundColor));
            if (brush != null)
            {
                g.FillEllipse(brush, rect);
                brush.Dispose();
            }

            var pen = CreatePen(ToDrawingColor(pe.SI.BColorLeft), pe.SI.BStyleLeft, pe.SI.BWidthLeft);
            if (pen != null)
            {
                g.DrawEllipse(pen, rect);
                pen.Dispose();
            }
        }

        private void DrawPie(PagePie? pp, Drawing.Graphics g, System.Drawing.Rectangle rect)
        {
            if (pp == null || pp.SI == null)
            {
                return;
            }

            var brush = GetBrush(ToDrawingColor(pp.SI.BackgroundColor));
            if (brush != null)
            {
                g.FillPie(brush, rect, pp.StartAngle, pp.SweepAngle);
                brush.Dispose();
            }

            var pen = CreatePen(ToDrawingColor(pp.SI.BColorLeft), pp.SI.BStyleLeft, pp.SI.BWidthLeft);
            if (pen != null)
            {
                g.DrawPie(pen, rect, pp.StartAngle, pp.SweepAngle);
                pen.Dispose();
            }
        }

        private void DrawPolygon(PagePolygon? ppo, Drawing.Graphics g, System.Drawing.Rectangle rect)
        {
            if (ppo == null || ppo.Points == null || ppo.Points.Length < 3)
            {
                return;
            }

            var points = new List<System.Drawing.PointF>();
            foreach (var pt in ppo.Points)
            {
                points.Add(new System.Drawing.PointF(
                    ConvertXtoPixels(pt.X),
                    ConvertYtoPixels(pt.Y)
                ));
            }

            var brush = GetBrush(ppo.SI != null ? ToDrawingColor(ppo.SI.BackgroundColor) : DefaultEmpty);
            if (brush != null)
            {
                g.FillPolygon(brush, points.ToArray());
                brush.Dispose();
            }

            var pen = CreatePen(ppo.SI != null ? ToDrawingColor(ppo.SI.BColorLeft) : DefaultBlack, ppo.SI?.BStyleLeft, ppo.SI?.BWidthLeft ?? 1f);
            if (pen != null)
            {
                g.DrawPolygon(pen, points.ToArray());
                pen.Dispose();
            }
        }

        private void DrawCurve(PageCurve? pc, Drawing.Graphics g, System.Drawing.Rectangle rect)
        {
            if (pc == null || pc.Points == null || pc.Points.Length < 2)
            {
                return;
            }

            var points = new List<System.Drawing.Point>();
            foreach (var pt in pc.Points)
            {
                points.Add(new System.Drawing.Point(
                    (int)ConvertXtoPixels(pt.X),
                    (int)ConvertYtoPixels(pt.Y)
                ));
            }

            var pen = CreatePen(pc.SI != null ? ToDrawingColor(pc.SI.BColorLeft) : DefaultBlack, pc.SI?.BStyleLeft, pc.SI?.BWidthLeft ?? 1f);
            if (pen != null)
            {
                g.DrawCurve(pen, points.ToArray(), 0.5f);
                pen.Dispose();
            }
        }

        private float ConvertXtoPixels(float x)
        {
            return x * _zoom;
        }

        private float ConvertYtoPixels(float y)
        {
            return y * _zoom;
        }

        private Drawing.Pen? CreatePen(System.Drawing.Color color, BorderStyleEnum? style, float width)
        {
            if (color == System.Drawing.Color.Empty)
            {
                return null;
            }

            // width is already in points
            float penWidth = width > 0 ? width : 1f;

            var pen = new Drawing.Pen(color, penWidth);

            switch (style)
            {
                case BorderStyleEnum.Dashed:
                    pen.DashStyle = Drawing.Drawing2D.DashStyle.Dash;
                    break;
                case BorderStyleEnum.Dotted:
                    pen.DashStyle = Drawing.Drawing2D.DashStyle.Dot;
                    break;
                default:
                    pen.DashStyle = Drawing.Drawing2D.DashStyle.Solid;
                    break;
            }

            return pen;
        }

        private Drawing.Brush? GetBrush(System.Drawing.Color color)
        {
            if (color == System.Drawing.Color.Empty)
            {
                return null;
            }

            return new Drawing.SolidBrush(color);
        }

        private Drawing.Font? GetFont(PageText? pt)
        {
            if (pt == null || pt.SI == null)
            {
                return null;
            }

            var fontFamily = new Drawing.FontFamily(pt.SI.FontFamily ?? "Arial");
            var fontSize = pt.SI.FontSize > 0 ? pt.SI.FontSize : 12f;
            var fontStyle = Drawing.FontStyle.Regular;

            if (pt.SI.FontWeight == FontWeightEnum.Bold)
            {
                fontStyle |= Drawing.FontStyle.Bold;
            }

            if (pt.SI.FontStyle == FontStyleEnum.Italic)
            {
                fontStyle |= Drawing.FontStyle.Italic;
            }

            switch (pt.SI.TextDecoration)
            {
                case TextDecorationEnum.Underline:
                    fontStyle |= Drawing.FontStyle.Underline;
                    break;
                case TextDecorationEnum.LineThrough:
                    fontStyle |= Drawing.FontStyle.Strikeout;
                    break;
            }

            return new Drawing.Font(fontFamily, fontSize, fontStyle);
        }

        private Drawing.StringFormat GetStringFormat(PageText pt)
        {
            var format = new Drawing.StringFormat();

            if (pt?.SI?.TextAlign != null)
            {
                switch (pt.SI.TextAlign.ToString().ToLower())
                {
                    case "right":
                        format.Alignment = Drawing.StringAlignment.Far;
                        break;
                    case "center":
                        format.Alignment = Drawing.StringAlignment.Center;
                        break;
                    case "left":
                    default:
                        format.Alignment = Drawing.StringAlignment.Near;
                        break;
                }
            }

            if (pt?.SI?.VerticalAlign != null)
            {
                switch (pt.SI.VerticalAlign.ToString().ToLower())
                {
                    case "bottom":
                        format.LineAlignment = Drawing.StringAlignment.Far;
                        break;
                    case "middle":
                        format.LineAlignment = Drawing.StringAlignment.Center;
                        break;
                    case "top":
                    default:
                        format.LineAlignment = Drawing.StringAlignment.Near;
                        break;
                }
            }


            return format;
        }
    }
}

