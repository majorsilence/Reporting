/* ====================================================================
   Copyright (C) 2008  samuelchoi - donated to RDL Project
   Copyright (C) 2004-2008  fyiReporting Software, LLC
   Copyright (C) 2011  Peter Gill <peter@majorsilence.com>  -- most of the drawing originally came from Viewer

   This file is part of the fyiReporting RDL project.

   Licensed under the Apache License, Version 2.0 (the "License");
   you may not use this file except in compliance with the License.
   You may obtain a copy of the License at

       http://www.apache.org/licenses/LICENSE-2.0

   Unless required by applicable law or agreed to in writing, software
   distributed under the License is distributed on an "AS IS" BASIS,
   WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
   See the License for the specific language governing permissions and
   limitations under the License.


   For additional information, email info@fyireporting.com or visit
   the website www.fyiReporting.com.
*/
using System;
using Majorsilence.Reporting.Rdl;
using System.IO;
using Majorsilence.Reporting.Rdl.Utility;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;

using Draw2 = Majorsilence.Forms.Drawing;

namespace Majorsilence.Reporting.Rdl
{

    ///<summary>
    /// Renders a report to TIF.   This is a page oriented formatting renderer.
    ///</summary>
    internal class RenderTif : IPresent
    {
        Report r;               // report
        Stream tw;               // where the output is going


        float DpiX = 200F;
        float DpiY = 200F;

        bool _RenderColor;

        public RenderTif(Report rep, IStreamGen sg)
        {
            r = rep;
            tw = sg.GetStream();
            _RenderColor = true;
        }

        /// <summary>
        /// Drawing only, with no output stream: RenderSvg draws its pages through this renderer's
        /// page drawing, so a page looks the same as an SVG as it does as a TIF. dpi is the
        /// resolution page coordinates (points) are converted at; 72 leaves them in points.
        /// </summary>
        internal RenderTif(Report rep, float dpi)
        {
            r = rep;
            DpiX = DpiY = dpi;
            _RenderColor = true;
        }

        /// <summary>Draws the items of one page onto g, which the caller has set up and owns.</summary>
        internal Task DrawPage(Draw2.Graphics g, Page p) => ProcessPage(g, p);

        public void Dispose() { }

        /// <summary>
        /// Set RenderColor to false if you want to create a fax compatible tiff in black and white
        /// </summary>
        internal bool RenderColor
        {
            get { return _RenderColor; }
            set { _RenderColor = value; }
        }

        public Report Report()
        {
            return r;
        }

        public bool IsPagingNeeded()
        {
            return true;
        }

        public void Start()
        {
        }

        public Task End()
        {
            return Task.CompletedTask;
        }

        public async Task RunPages(Pages pgs)   // this does all the work
        {
            int pageNo = 1;

            using var tiffWriter = new Majorsilence.Forms.Drawing.Imaging.TiffWriter(tw);
            foreach (Page p in pgs)
            {
                // Majorsilence.Forms.Drawing.Image keeps its backing SKBitmap internal, and
                // TiffWriter.WritePage wants one, so own the SKBitmap here and wrap it as the
                // Image that gets drawn onto - the implicit conversion wraps without copying.
                using var skBitmap = CreateObjectSkBitmap();
                Draw2.Image bm = skBitmap;
                using Draw2.Graphics g = Draw2.Graphics.FromImage(bm);
                g.PageUnit = Draw2.GraphicsUnit.Pixel;
                g.ScaleTransform(1, 1);

                g.FillRectangle(Draw2.Brushes.White, 0F, 0F, (float)bm.Width, (float)bm.Height);

                await ProcessPage(g, p).ConfigureAwait(false);

                tiffWriter.WritePage(skBitmap, _RenderColor, DpiX, DpiY);

                pageNo++;
            }
            tiffWriter.Finish();

            return;
        }

        private async Task ProcessPage(Draw2.Graphics g, IEnumerable p, bool insideClip = false)
        {
            foreach (PageItem pi in p)
            {
                if (!insideClip && pi.Page?.ClipAcrossOf(pi) is var clip && clip != null)
                {
                    var state = g.Save();
                    g.IntersectClip(new System.Drawing.RectangleF(PixelsX(clip.Value.X), 0, PixelsX(clip.Value.Width), PixelsY(r.PageHeightPoints)));
                    try
                    {
                        await ProcessItem(g, pi, true).ConfigureAwait(false);
                    }
                    finally
                    {
                        g.Restore(state);
                    }
                    continue;
                }
                await ProcessItem(g, pi, insideClip).ConfigureAwait(false);
            }
        }

        private async Task ProcessItem(Draw2.Graphics g, PageItem pi, bool insideClip = false)
        {
            if (pi is PageTextHtml)
            {   // PageTextHtml is actually a composite object (just like a page)
                await ProcessHtml(pi as PageTextHtml, g, insideClip).ConfigureAwait(false);
                return;
            }

            if (pi is PageLine)
            {
                PageLine pl = pi as PageLine;
                DrawLine(
                    pl.SI.BColorLeft, pl.SI.BStyleLeft, pl.SI.BWidthLeft,
                    g, PixelsX(pl.X), PixelsY(pl.Y), PixelsX(pl.X2), PixelsY(pl.Y2)
                );
                return;
            }

            System.Drawing.RectangleF rect = new System.Drawing.RectangleF(PixelsX(pi.X), PixelsY(pi.Y), PixelsX(pi.W), PixelsY(pi.H));

            if (pi.SI.BackgroundImage != null)
            {   // put out any background image, over the color
                if (pi is PageText || pi is PageRectangle)
                    DrawBackground(g, rect, pi.SI);
                DrawBackgroundImage(pi.SI, g, rect);
            }

            if (pi is PageText)
            {
                PageText pt = pi as PageText;
                DrawString(pt, g, rect);
            }
            else if (pi is PageImage)
            {
                PageImage i = pi as PageImage;
                DrawImage(i, g, rect);
            }
            else if (pi is PageRectangle)
            {
                if (pi.SI.BackgroundImage == null)      // otherwise painted already, under the image
                    this.DrawBackground(g, rect, pi.SI);
            }
            else if (pi is PageEllipse)
            {
                PageEllipse pe = pi as PageEllipse;
                DrawEllipse(pe, g, rect);
            }
            else if (pi is PagePie)
            {
                PagePie pp = pi as PagePie;
                DrawPie(pp, g, rect);
            }
            else if (pi is PagePolygon)
            {
                PagePolygon ppo = pi as PagePolygon;
                FillPolygon(ppo, g, rect);
            }
            else if (pi is PageCurve)
            {
                PageCurve pc = pi as PageCurve;
                DrawCurve(pc.SI.BColorLeft, pc.SI.BStyleLeft, pc.SI.BWidthLeft,
                    g, pc.Points, pc.Offset, pc.Tension);
            }

            DrawBorder(pi, g, rect);
        }

        private async Task ProcessHtml(PageTextHtml pth, Draw2.Graphics g, bool insideClip)
        {
            await pth.Build(g).ConfigureAwait(false);            // Builds the subobjects that make up the html
            await ProcessPage(g, pth, insideClip).ConfigureAwait(false);
        }

        private void DrawLine(System.Drawing.Color c, BorderStyleEnum bs, float w, Draw2.Graphics g, float x, float y, float x2, float y2)
        {
            if (bs == BorderStyleEnum.None || c.IsEmpty || w <= 0)   // nothing to draw
                return;

            if (DoubleBorder.TrySplit(bs, w, x, y, x2, y2, out float lineWidth, out float dx, out float dy))
            {
                DrawLine(c, BorderStyleEnum.Solid, lineWidth, g, x - dx, y - dy, x2 - dx, y2 - dy);
                DrawLine(c, BorderStyleEnum.Solid, lineWidth, g, x + dx, y + dy, x2 + dx, y2 + dy);
                return;
            }

            Draw2.Pen p = null;
            try
            {
                p = new Draw2.Pen(c, w);
                switch (bs)
                {
                    case BorderStyleEnum.Dashed:
                        p.DashStyle = Draw2.Drawing2D.DashStyle.Dash;
                        break;
                    case BorderStyleEnum.Dotted:
                        p.DashStyle = Draw2.Drawing2D.DashStyle.Dot;
                        break;
                    case BorderStyleEnum.Double:
                    case BorderStyleEnum.Groove:
                    case BorderStyleEnum.Inset:
                    case BorderStyleEnum.Solid:
                    case BorderStyleEnum.Outset:
                    case BorderStyleEnum.Ridge:
                    case BorderStyleEnum.WindowInset:
                    default:
                        p.DashStyle = Draw2.Drawing2D.DashStyle.Solid;
                        break;
                }

                g.DrawLine(p, x, y, x2, y2);
            }
            finally
            {
                if (p != null)
                    p.Dispose();
            }
        }

        private void DrawCurve(System.Drawing.Color c, BorderStyleEnum bs, float w, Draw2.Graphics g,
            System.Drawing.PointF[] points, int Offset, float Tension)
        {
            if (bs == BorderStyleEnum.None || c.IsEmpty || w <= 0)	// nothing to draw
                return;

            Draw2.Pen p = null;
            try
            {
                p = new Draw2.Pen(c, w);
                switch (bs)
                {
                    case BorderStyleEnum.Dashed:
                        p.DashStyle = Draw2.Drawing2D.DashStyle.Dash;
                        break;
                    case BorderStyleEnum.Dotted:
                        p.DashStyle = Draw2.Drawing2D.DashStyle.Dot;
                        break;
                    case BorderStyleEnum.Double:
                    case BorderStyleEnum.Groove:
                    case BorderStyleEnum.Inset:
                    case BorderStyleEnum.Solid:
                    case BorderStyleEnum.Outset:
                    case BorderStyleEnum.Ridge:
                    case BorderStyleEnum.WindowInset:
                    default:
                        p.DashStyle = Draw2.Drawing2D.DashStyle.Solid;
                        break;
                }
                System.Drawing.PointF[] tmp = new System.Drawing.PointF[points.Length];
                for (int i = 0; i < points.Length; i++)
                {

                    tmp[i].X = PixelsX(points[i].X);
                    tmp[i].Y = PixelsY(points[i].Y);
                }

                g.DrawCurve(p, tmp, Offset, tmp.Length - 1, Tension);
            }
            finally
            {
                if (p != null)
                    p.Dispose();
            }

        }

        private void DrawEllipse(PageEllipse pe, Draw2.Graphics g, System.Drawing.RectangleF r)
        {
            StyleInfo si = pe.SI;
            if (!si.BackgroundColor.IsEmpty)
            {
                g.FillEllipse(new Draw2.SolidBrush(si.BackgroundColor), r);
            }
            if (si.BStyleTop != BorderStyleEnum.None)
            {
                Draw2.Pen p = new Draw2.Pen(si.BColorTop, si.BWidthTop);
                switch (si.BStyleTop)
                {
                    case BorderStyleEnum.Dashed:
                        p.DashStyle = Draw2.Drawing2D.DashStyle.Dash;
                        break;
                    case BorderStyleEnum.Dotted:
                        p.DashStyle = Draw2.Drawing2D.DashStyle.Dot;
                        break;
                    case BorderStyleEnum.Double:
                    case BorderStyleEnum.Groove:
                    case BorderStyleEnum.Inset:
                    case BorderStyleEnum.Solid:
                    case BorderStyleEnum.Outset:
                    case BorderStyleEnum.Ridge:
                    case BorderStyleEnum.WindowInset:
                    default:
                        p.DashStyle = Draw2.Drawing2D.DashStyle.Solid;
                        break;
                }
                g.DrawEllipse(p, r);
            }
        }

        private void FillPolygon(PagePolygon pp, Draw2.Graphics g, System.Drawing.RectangleF r)
        {

            StyleInfo si = pp.SI;
            System.Drawing.PointF[] tmp = new System.Drawing.PointF[pp.Points.Length];
            if (!si.BackgroundColor.IsEmpty)
            {
                for (int i = 0; i < pp.Points.Length; i++)
                {
                    tmp[i].X = PixelsX(pp.Points[i].X);
                    tmp[i].Y = PixelsY(pp.Points[i].Y);
                }
                g.FillPolygon(new Draw2.SolidBrush(si.BackgroundColor), tmp);
            }
        }

        private void DrawPie(PagePie pp, Draw2.Graphics g, System.Drawing.RectangleF r)
        {
            StyleInfo si = pp.SI;
            if (!si.BackgroundColor.IsEmpty)
            {
                g.FillPie(new Draw2.SolidBrush(si.BackgroundColor), (int)r.X, (int)r.Y, (int)r.Width, (int)r.Height, (float)pp.StartAngle, (float)pp.SweepAngle);
            }

            if (si.BStyleTop != BorderStyleEnum.None)
            {
                Draw2.Pen p = new Draw2.Pen(si.BColorTop, si.BWidthTop);
                switch (si.BStyleTop)
                {
                    case BorderStyleEnum.Dashed:
                        p.DashStyle = Draw2.Drawing2D.DashStyle.Dash;
                        break;
                    case BorderStyleEnum.Dotted:
                        p.DashStyle = Draw2.Drawing2D.DashStyle.Dot;
                        break;
                    case BorderStyleEnum.Double:
                    case BorderStyleEnum.Groove:
                    case BorderStyleEnum.Inset:
                    case BorderStyleEnum.Solid:
                    case BorderStyleEnum.Outset:
                    case BorderStyleEnum.Ridge:
                    case BorderStyleEnum.WindowInset:
                    default:
                        p.DashStyle = Draw2.Drawing2D.DashStyle.Solid;
                        break;
                }
                g.DrawPie(p, r, pp.StartAngle, pp.SweepAngle);
            }
        }

        private void DrawString(PageText pt, Draw2.Graphics g, System.Drawing.RectangleF r)
        {
            StyleInfo si = pt.SI;
            string s = pt.Text;

            Draw2.Font drawFont = null;
            Draw2.StringFormat drawFormat = null;
            Draw2.Brush drawBrush = null;
            try
            {
                // STYLE
                Draw2.FontStyle fs = 0;
                if (si.FontStyle == FontStyleEnum.Italic)
                    fs |= Draw2.FontStyle.Italic;

                switch (si.TextDecoration)
                {
                    case TextDecorationEnum.Underline:
                        fs |= Draw2.FontStyle.Underline;
                        break;
                    case TextDecorationEnum.LineThrough:
                        fs |= Draw2.FontStyle.Strikeout;
                        break;
                    case TextDecorationEnum.Overline:
                    case TextDecorationEnum.None:
                        break;
                }

                // WEIGHT
                switch (si.FontWeight)
                {
                    case FontWeightEnum.Bold:
                    case FontWeightEnum.Bolder:
                    case FontWeightEnum.W500:
                    case FontWeightEnum.W600:
                    case FontWeightEnum.W700:
                    case FontWeightEnum.W800:
                    case FontWeightEnum.W900:
                        fs |= Draw2.FontStyle.Bold;
                        break;
                    default:
                        break;
                }
                try
                {
                    drawFont = new Draw2.Font(si.GetFontFamily(), si.FontSize, fs);   // si.FontSize is in points
                }
                catch (ArgumentException)
                {
                    drawFont = new Draw2.Font("Arial", si.FontSize, fs);   // if this fails we'll let the error pass thru
                }
                // ALIGNMENT
                drawFormat = new Draw2.StringFormat();
                switch (si.TextAlign)
                {
                    case TextAlignEnum.Right:
                        drawFormat.Alignment = Draw2.StringAlignment.Far;
                        break;
                    case TextAlignEnum.Center:
                        drawFormat.Alignment = Draw2.StringAlignment.Center;
                        break;
                    case TextAlignEnum.Left:
                    default:
                        drawFormat.Alignment = Draw2.StringAlignment.Near;
                        break;
                }
                if (pt.SI.WritingMode == WritingModeEnum.tb_rl)
                {
                    drawFormat.FormatFlags |= Draw2.StringFormatFlags.DirectionRightToLeft;
                    drawFormat.FormatFlags |= Draw2.StringFormatFlags.DirectionVertical;
                }
                switch (si.VerticalAlign)
                {
                    case VerticalAlignEnum.Bottom:
                        drawFormat.LineAlignment = Draw2.StringAlignment.Far;
                        break;
                    case VerticalAlignEnum.Middle:
                        drawFormat.LineAlignment = Draw2.StringAlignment.Center;
                        break;
                    case VerticalAlignEnum.Top:
                    default:
                        drawFormat.LineAlignment = Draw2.StringAlignment.Near;
                        break;
                }
                // draw the background, unless it is painted already, under the background image
                if (si.BackgroundImage == null)
                    DrawBackground(g, r, si);

                // adjust drawing rectangle based on padding
                System.Drawing.RectangleF r2 = new System.Drawing.RectangleF(r.Left + si.PaddingLeft,
                                               r.Top + si.PaddingTop,
                                               r.Width - si.PaddingLeft - si.PaddingRight,
                                               r.Height - si.PaddingTop - si.PaddingBottom);

                // rl-bt: the horizontal layout, turned half a revolution about the middle of the box
                var rotState = g.Save();
                if (si.WritingMode == WritingModeEnum.rl_bt)
                {
                    g.TranslateTransform(r.Left + r.Width / 2f, r.Top + r.Height / 2f);
                    g.RotateTransform(180);
                    g.TranslateTransform(-(r.Left + r.Width / 2f), -(r.Top + r.Height / 2f));
                }
                else if (si.WritingMode == WritingModeEnum.tb_lr)
                {
                    // read upward: lay the text out in a box with width and height swapped, then
                    // stand it up a quarter turn counter-clockwise about the middle of the real box
                    float cx = r.Left + r.Width / 2f, cy = r.Top + r.Height / 2f;
                    float k = 1f;
                    r2 = new System.Drawing.RectangleF(cx - r.Height / 2f + si.PaddingBottom * k, cy - r.Width / 2f + si.PaddingLeft * k,
                        r.Height - (si.PaddingTop + si.PaddingBottom) * k, r.Width - (si.PaddingLeft + si.PaddingRight) * k);
                    g.TranslateTransform(cx, cy);
                    g.RotateTransform(270);
                    g.TranslateTransform(-cx, -cy);
                }
                drawBrush = new Draw2.SolidBrush(si.Color);
                bool drewLines = false;
                if (si.WritingMode == WritingModeEnum.lr_tb && !pt.NoClip)
                {
                    float pointsPerUnitX = 72f / DpiX;
                    float pointsPerUnitY = 72f / DpiY;
                    float wrapPoints = pt.NoWrap ? 0f : (r2.Width * pointsPerUnitX) - pt.WrapInset;
                    var lines = TextLineLayout.Lines(pt.Text, wrapPoints, si, g, drawFont, pt.NoWrap,
                        this.r?.ReportDefinition?.Kerning ?? false, this.r?.ReportDefinition?.UnkernedCharacters, pointsPerUnitX,
                        this.r?.ReportDefinition?.StretchKerningUnits ?? 0);
                    if (lines.Count > 1)
                    {
                        float pitch = TextLineLayout.PitchPoints(si) / pointsPerUnitY;
                        float total = lines.Count * pitch;
                        float top = r2.Top;
                        bool overflow = pt.CanGrow || pt.AllowOverflow;
                        if (si.VerticalAlign == VerticalAlignEnum.Middle)
                            top += Math.Max(0f, (r2.Height - total) / 2f);
                        else if (si.VerticalAlign == VerticalAlignEnum.Bottom)
                            top += Math.Max(0f, r2.Height - total);
                        drawFormat.LineAlignment = Draw2.StringAlignment.Near;
                        drawFormat.FormatFlags |= Draw2.StringFormatFlags.NoWrap;
                        for (int i = 0; i < lines.Count; i++)
                        {
                            float y = top + i * pitch;
                            if (!overflow && y >= r2.Bottom)
                                break;
                            float height = overflow ? Math.Max(pitch, r2.Bottom - y) : r2.Bottom - y;
                            g.DrawString(lines[i], drawFont, drawBrush,
                                new System.Drawing.RectangleF(r2.Left, y, r2.Width, height), drawFormat);
                        }
                        drewLines = true;
                    }
                }
                if (!drewLines && pt.NoClip)   // request not to clip text
                {
                    g.DrawString(pt.Text, drawFont, drawBrush, new System.Drawing.PointF(r.Left, r.Top), drawFormat);
                }
                else if (!drewLines)
                {
                    g.DrawString(pt.Text, drawFont, drawBrush, r2, drawFormat);
                }
                g.Restore(rotState);

            }
            finally
            {
                if (drawFont != null)
                    drawFont.Dispose();
                if (drawFormat != null)
                    drawFont.Dispose();
                if (drawBrush != null)
                    drawBrush.Dispose();
            }
        }

        private void DrawImage(PageImage pi, Draw2.Graphics g, System.Drawing.RectangleF r)
        {
            Stream strm = null;
            Draw2.Image im = null;
            try
            {
                strm = new MemoryStream(pi.GetImageData((int)r.Width, (int)r.Height));
                im = Draw2.Image.FromStream(strm);
                DrawImageSized(pi, im, g, r);
            }
            finally
            {
                if (strm != null)
                    strm.Close();
                if (im != null)
                    im.Dispose();
            }

        }

        // A background image is drawn at its own size, 96 of its pixels to the inch, as many whole
        // times as fit in the item where it repeats, and cut off at the item's padding.
        private void DrawBackgroundImage(StyleInfo si, Draw2.Graphics g, System.Drawing.RectangleF r)
        {
            PageImage pi = si.BackgroundImage;
            byte[] data = pi.GetImageData();
            var box = new System.Drawing.RectangleF(r.Left + PixelsX(si.PaddingLeft),
                r.Top + PixelsY(si.PaddingTop),
                r.Width - PixelsX(si.PaddingLeft + si.PaddingRight),
                r.Height - PixelsY(si.PaddingTop + si.PaddingBottom));
            if (data == null || data.Length == 0 || pi.SamplesW <= 0 || pi.SamplesH <= 0 || box.Width <= 0 || box.Height <= 0)
                return;

            float width = PixelsX(Measurement.PointsFromPixels(pi.SamplesW, Measurement.STANDARD_DPI_X));
            float height = PixelsY(Measurement.PointsFromPixels(pi.SamplesH, Measurement.STANDARD_DPI_Y));
            int across = 1, down = 1;
            if (pi.Repeat == ImageRepeat.Repeat || pi.Repeat == ImageRepeat.RepeatX)
                across = Math.Max(1, (int)Math.Floor(box.Width / width));
            if (pi.Repeat == ImageRepeat.Repeat || pi.Repeat == ImageRepeat.RepeatY)
                down = Math.Max(1, (int)Math.Floor(box.Height / height));

            using var stream = new MemoryStream(data);
            using Draw2.Image im = Draw2.Image.FromStream(stream);
            var clipState = g.Save();
            g.IntersectClip(box);
            for (int i = 0; i < across; i++)
            {
                for (int j = 0; j < down; j++)
                    g.DrawImage(im, new System.Drawing.RectangleF(box.X + i * width, box.Y + j * height, width, height));
            }
            g.Restore(clipState);
        }

        private void DrawImageSized(PageImage pi, Draw2.Image im, Draw2.Graphics g, System.Drawing.RectangleF r)
        {
            float height, width;      // some work variables
            StyleInfo si = pi.SI;

            // adjust drawing rectangle based on padding
            System.Drawing.RectangleF r2 = new System.Drawing.RectangleF(r.Left + PixelsX(si.PaddingLeft),
                r.Top + PixelsY(si.PaddingTop),
                r.Width - PixelsX(si.PaddingLeft + si.PaddingRight),
                r.Height - PixelsY(si.PaddingTop + si.PaddingBottom));

            System.Drawing.Rectangle ir;   // int work rectangle
            switch (pi.Sizing)
            {
                case ImageSizingEnum.AutoSize:
                    if (DpiX == im.HorizontalResolution &&
                        DpiY == im.VerticalResolution)
                    {
                        ir = new System.Drawing.Rectangle(Convert.ToInt32(r2.Left), Convert.ToInt32(r2.Top),
                                                        im.Width, im.Height);
                    }
                    else
                        ir = new System.Drawing.Rectangle(Convert.ToInt32(r2.Left), Convert.ToInt32(r2.Top),
                                           Convert.ToInt32(r2.Width), Convert.ToInt32(r2.Height));
                    g.DrawImage(im, ir);
                    break;
                case ImageSizingEnum.Clip:
                    var clipState = g.Save();
                    g.IntersectClip(r2);
                    if (DpiX == im.HorizontalResolution && DpiY == im.VerticalResolution)
                        ir = new System.Drawing.Rectangle(Convert.ToInt32(r2.Left), Convert.ToInt32(r2.Top), im.Width, im.Height);
                    else
                        ir = new System.Drawing.Rectangle(Convert.ToInt32(r2.Left), Convert.ToInt32(r2.Top), Convert.ToInt32(r2.Width), Convert.ToInt32(r2.Height));
                    g.DrawImage(im, ir);
                    g.Restore(clipState);
                    break;
                case ImageSizingEnum.FitProportional:
                    float ratioIm = (float)im.Height / (float)im.Width;
                    float ratioR = r2.Height / r2.Width;
                    height = r2.Height;
                    width = r2.Width;
                    if (ratioIm > ratioR)
                    {   // this means the rectangle width must be corrected
                        width = height * (1 / ratioIm);
                    }
                    else if (ratioIm < ratioR)
                    {   // this means the ractangle height must be corrected
                        height = width * ratioIm;
                    }
                    r2 = new System.Drawing.RectangleF(r2.X, r2.Y, width, height);
                    g.DrawImage(im, r2);
                    break;
                case ImageSizingEnum.Fit:
                default:
                    g.DrawImage(im, r2);
                    break;
            }
            return;
        }

        private void DrawBackground(Draw2.Graphics g, System.Drawing.RectangleF rect, StyleInfo si)
        {
            Draw2.Drawing2D.LinearGradientBrush linGrBrush = null;
            Draw2.SolidBrush sb = null;
            try
            {
                if (si.BackgroundGradientType != BackgroundGradientTypeEnum.None &&
                    !si.BackgroundGradientEndColor.IsEmpty &&
                    !si.BackgroundColor.IsEmpty)
                {
                    System.Drawing.Color c = si.BackgroundColor;
                    System.Drawing.Color ec = si.BackgroundGradientEndColor;

                    switch (si.BackgroundGradientType)
                    {
                        case BackgroundGradientTypeEnum.LeftRight:
                            linGrBrush = new Draw2.Drawing2D.LinearGradientBrush(rect, c, ec, Draw2.Drawing2D.LinearGradientMode.Horizontal);
                            break;
                        case BackgroundGradientTypeEnum.TopBottom:
                            linGrBrush = new Draw2.Drawing2D.LinearGradientBrush(rect, c, ec, Draw2.Drawing2D.LinearGradientMode.Vertical);
                            break;
                        case BackgroundGradientTypeEnum.Center:
                            linGrBrush = new Draw2.Drawing2D.LinearGradientBrush(rect, c, ec, Draw2.Drawing2D.LinearGradientMode.Horizontal);
                            break;
                        case BackgroundGradientTypeEnum.DiagonalLeft:
                            linGrBrush = new Draw2.Drawing2D.LinearGradientBrush(rect, c, ec, Draw2.Drawing2D.LinearGradientMode.ForwardDiagonal);
                            break;
                        case BackgroundGradientTypeEnum.DiagonalRight:
                            linGrBrush = new Draw2.Drawing2D.LinearGradientBrush(rect, c, ec, Draw2.Drawing2D.LinearGradientMode.BackwardDiagonal);
                            break;
                        case BackgroundGradientTypeEnum.HorizontalCenter:
                            linGrBrush = new Draw2.Drawing2D.LinearGradientBrush(rect, c, ec, Draw2.Drawing2D.LinearGradientMode.Horizontal);
                            break;
                        case BackgroundGradientTypeEnum.VerticalCenter:
                            linGrBrush = new Draw2.Drawing2D.LinearGradientBrush(rect, c, ec, Draw2.Drawing2D.LinearGradientMode.Vertical);
                            break;
                        default:
                            break;
                    }
                }

                if (linGrBrush != null)
                {
                    g.FillRectangle(linGrBrush, rect);
                    linGrBrush.Dispose();
                }
                else if (!si.BackgroundColor.IsEmpty)
                {
                    sb = new Draw2.SolidBrush(si.BackgroundColor);
                    g.FillRectangle(sb, rect);
                    sb.Dispose();
                }
            }
            finally
            {
                if (linGrBrush != null)
                    linGrBrush.Dispose();
                if (sb != null)
                    sb.Dispose();
            }
            return;
        }

        private void DrawBorder(PageItem pi, Draw2.Graphics g, System.Drawing.RectangleF r)
        {
            if (r.Height <= 0 || r.Width <= 0)      // no bounding box to use
                return;

            StyleInfo si = pi.SI;

            DrawLine(si.BColorTop, si.BStyleTop, si.BWidthTop, g, r.X, r.Y, r.Right, r.Y);

            DrawLine(si.BColorRight, si.BStyleRight, si.BWidthRight, g, r.Right, r.Y, r.Right, r.Bottom);

            DrawLine(si.BColorLeft, si.BStyleLeft, si.BWidthLeft, g, r.X, r.Y, r.X, r.Bottom);

            DrawLine(si.BColorBottom, si.BStyleBottom, si.BWidthBottom, g, r.X, r.Bottom, r.Right, r.Bottom);

            return;

        }

        #region TIFF image handler
        private SkiaSharp.SKBitmap CreateObjectSkBitmap()
        {
            return new SkiaSharp.SKBitmap(
                Convert.ToInt32(r.ReportDefinition.PageWidth.Size / 2540F * DpiX),
                Convert.ToInt32(r.ReportDefinition.PageHeight.Size / 2540F * DpiY)
            );
        }

        #endregion

        internal float PixelsX(float x)
        {
            return (x * DpiX / 72.0f);
        }

        internal float PixelsY(float y)
        {
            return (y * DpiY / 72.0f);
        }

        // Body: main container for the report
        public void BodyStart(Body b)
        {
        }

        public void BodyEnd(Body b)
        {
        }

        public void PageHeaderStart(PageHeader ph)
        {
        }

        public void PageHeaderEnd(PageHeader ph)
        {
        }

        public void PageFooterStart(PageFooter pf)
        {
        }

        public void PageFooterEnd(PageFooter pf)
        {
        }

        public Task Textbox(Textbox tb, string t, Row row)
        {
            return Task.CompletedTask;
        }

        public Task DataRegionNoRows(DataRegion d, string noRowsMsg)
        {
            return Task.CompletedTask;
        }

        // Lists
        public Task<bool> ListStart(List l, Row r)
        {
            return Task.FromResult(true);
        }

        public Task ListEnd(List l, Row r)
        {
            return Task.CompletedTask;
        }

        public Task ListEntryBegin(List l, Row r)
        {
            return Task.CompletedTask;
        }

        public void ListEntryEnd(List l, Row r)
        {
        }

        // Tables               // Report item table
        public Task<bool> TableStart(Table t, Row row)
        {
            return Task.FromResult(true);
        }

        public Task TableEnd(Table t, Row row)
        {
            return Task.CompletedTask;
        }

        public void TableBodyStart(Table t, Row row)
        {
        }

        public void TableBodyEnd(Table t, Row row)
        {
        }

        public void TableFooterStart(Footer f, Row row)
        {
        }

        public void TableFooterEnd(Footer f, Row row)
        {
        }

        public void TableHeaderStart(Header h, Row row)
        {
        }

        public void TableHeaderEnd(Header h, Row row)
        {
        }

        public Task TableRowStart(TableRow tr, Row row)
        {
            return Task.CompletedTask;
        }

        public void TableRowEnd(TableRow tr, Row row)
        {
        }

        public Task TableCellStart(TableCell t, Row row)
        {
            return Task.CompletedTask;
        }

        public void TableCellEnd(TableCell t, Row row)
        {
            return;
        }

        public Task<bool> MatrixStart(Matrix m, MatrixCellEntry[,] matrix, Row r, int headerRows, int maxRows, int maxCols)            // called first
        {
            return Task.FromResult(true);
        }

        public void MatrixColumns(Matrix m, MatrixColumns mc)   // called just after MatrixStart
        {
        }

        public Task MatrixCellStart(Matrix m, ReportItem ri, int row, int column, Row r, float h, float w, int colSpan)
        {
            return Task.CompletedTask;
        }

        public Task MatrixCellEnd(Matrix m, ReportItem ri, int row, int column, Row r)
        {
            return Task.CompletedTask;
        }

        public void MatrixRowStart(Matrix m, int row, Row r)
        {
        }

        public void MatrixRowEnd(Matrix m, int row, Row r)
        {
        }

        public Task MatrixEnd(Matrix m, Row r)            // called last
        {
            return Task.CompletedTask;
        }

        public Task Chart(Chart c, Row r, ChartBase cb)
        {
            return Task.CompletedTask;
        }

        public Task Image(Rdl.Image i, Row r, string mimeType, Stream ior)
        {
            return Task.CompletedTask;
        }

        public Task Line(Line l, Row r)
        {
            return Task.CompletedTask;
        }

        public Task<bool> RectangleStart(Rdl.Rectangle rect, Row r)
        {
            return Task.FromResult(true);
        }

        public Task RectangleEnd(Rdl.Rectangle rect, Row r)
        {
            return Task.CompletedTask;
        }

        public Task Subreport(Subreport s, Row r)
        {
            return Task.CompletedTask;
        }

        public void GroupingStart(Grouping g)         // called at start of grouping
        {
        }
        public void GroupingInstanceStart(Grouping g)   // called at start for each grouping instance
        {
        }
        public void GroupingInstanceEnd(Grouping g)   // called at start for each grouping instance
        {
        }
        public void GroupingEnd(Grouping g)         // called at end of grouping
        {
        }
    }
}
