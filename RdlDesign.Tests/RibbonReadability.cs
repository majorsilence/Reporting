// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using Majorsilence.Reporting.RdlViewer.Shell;
using NUnit.Framework;
using SkiaSharp;
using Color = System.Drawing.Color;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;

namespace Majorsilence.Reporting.RdlDesign.Tests
{
    // Whether a ribbon can be read, measured on the pixels it draws: WCAG's 4.5 to 1 for text and 3 to 1
    // for pictures. The reader's tests compile this file too.
    internal static class RibbonReadability
    {
        private const int Scale = 2;    // at 1 the strokes are too thin to be drawn in their full colour

        // The window is showing, at a display scale of 2; the items are large ones of the active tab.
        public static void Check(Form window, Ribbon ribbon, ToolStripItem unchecked_, ToolStripItem checked_)
        {
            Assert.That(Application.UiScale, Is.EqualTo(Scale));
            Assert.That(checked_.Checked, Is.True);
            Assert.That(unchecked_.Checked, Is.False);
            Capture(window).Dispose();      // the ribbon places its items as it paints
            Point origin = window.PointToClient(ribbon.PointToScreen(Point.Empty));

            SKColor rest;
            using (SKBitmap picture = Capture(window))
            {
                rest = Fill(picture, unchecked_, origin);
                Readable(picture, unchecked_, origin, "at rest");
                Readable(picture, checked_, origin, "checked");
                Assert.That(Fill(picture, checked_, origin), Is.Not.EqualTo(rest), "a checked item has a fill of its own");

                foreach (RibbonItemGroup group in ribbon.TabPages[0].Groups)
                {
                    var caption = (Rectangle)typeof(RibbonItemGroup).GetProperty("CaptionBounds", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(group);
                    caption.Offset(origin);
                    caption.Inflate(-3, 0);     // clear of the divider
                    Assert.That(InkContrast(picture, caption), Is.GreaterThanOrEqualTo(4.5f), "the caption of " + group.Text);
                }
                Assert.That(InkContrast(picture, In(ribbon.ApplicationButton, origin)), Is.GreaterThanOrEqualTo(4.5f), "File");
            }

            using (SKBitmap picture = Hover(window, unchecked_, origin))
            {
                Assert.That(Fill(picture, unchecked_, origin), Is.Not.EqualTo(rest), "the pointer is over it");
                Readable(picture, unchecked_, origin, "under the pointer");
            }
            using (SKBitmap picture = Hover(window, checked_, origin))
                Readable(picture, checked_, origin, "checked, under the pointer");
            using (SKBitmap picture = Hover(window, ribbon.ApplicationButton, origin))
                Assert.That(InkContrast(picture, In(ribbon.ApplicationButton, origin)), Is.GreaterThanOrEqualTo(4.5f), "File under the pointer");
        }

        private static SKBitmap Capture(Form window) =>
            SKBitmap.Decode(HeadlessRenderer.CapturePng(window, 1400 * Scale, 700 * Scale));

        private static SKBitmap Hover(Form window, ToolStripItem item, Point origin)
        {
            Rectangle r = In(item, origin);
            HeadlessRenderer.MouseMove(window, r.Left + r.Width / 2, r.Top + r.Height / 2);
            return Capture(window);
        }

        private static Rectangle In(ToolStripItem item, Point origin)
        {
            Rectangle r = item.Bounds;
            r.Offset(origin);
            return r;
        }

        // A large item's picture and its label, each clear of the item's outline.
        private static void Readable(SKBitmap picture, ToolStripItem item, Point origin, string state)
        {
            Rectangle r = In(item, origin);
            Assert.That(InkContrast(picture, new Rectangle(r.Left + 3, r.Top + 40, r.Width - 6, r.Height - 43)), Is.GreaterThanOrEqualTo(4.5f), state + ": text");
            Assert.That(InkContrast(picture, new Rectangle(r.Left + 3, r.Top + 4, r.Width - 6, 34)), Is.GreaterThanOrEqualTo(3f), state + ": icon");
        }

        // The strongest contrast in a part of the window against the colour that fills most of it.
        internal static float InkContrast(SKBitmap picture, Rectangle logical)
        {
            var colours = new Dictionary<SKColor, int>();
            for (int y = logical.Top * Scale; y < logical.Bottom * Scale; y++)
            {
                for (int x = logical.Left * Scale; x < logical.Right * Scale; x++)
                {
                    SKColor c = picture.GetPixel(x, y);
                    colours[c] = colours.GetValueOrDefault(c) + 1;
                }
            }
            Color back = ToColor(colours.OrderByDescending(c => c.Value).First().Key);
            // a colour of a few pixels only is not what the ink looks like
            return colours.Where(c => c.Value >= 4).Max(c => ChromePalette.Contrast(ToColor(c.Key), back));
        }

        private static Color ToColor(SKColor c) => Color.FromArgb(c.Red, c.Green, c.Blue);

        // The colour just inside an item's top left corner.
        private static SKColor Fill(SKBitmap picture, ToolStripItem item, Point origin) =>
            picture.GetPixel((origin.X + item.Bounds.Left + 3) * Scale, (origin.Y + item.Bounds.Top + 3) * Scale);
    }
}
