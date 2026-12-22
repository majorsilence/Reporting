// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Majorsilence.Reporting.RdlDesign.Icons;
using Majorsilence.Reporting.RdlViewer.Icons;
using NUnit.Framework;
using Bitmap = Majorsilence.Forms.Drawing.Bitmap;
using Color = System.Drawing.Color;

namespace Majorsilence.Reporting.RdlDesign.Tests
{
    // The designer window's icons are Lucide's SVG line drawings, embedded and drawn by a small
    // reader of their subset of SVG.
    [TestFixture]
    public class LucideIconTests
    {
        private static readonly Color Ink = Color.FromArgb(0x20, 0x40, 0x60);

        private static int OpaquePixels(Bitmap bitmap)
        {
            int count = 0;
            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = 0; x < bitmap.Width; x++)
                {
                    if (bitmap.GetPixel(x, y).A > 128)
                        count++;
                }
            }
            return count;
        }

        // ── The icons the window uses ────────────────────────────────────────────

        [Test]
        public void EveryIconOfTheTable_IsEmbedded_AndDrawsAtItsSize_AtOneAndTwoTimesTheScale()
        {
            Assert.Multiple(() =>
            {
                foreach (string name in DesignerIcons.AllLucideNames())
                {
                    Assert.That(LucideIcons.Exists(name), Is.True, $"{name}.svg is not embedded");

                    foreach (var (size, scale, pixels) in new[] { (16, 1f, 16), (16, 2f, 32), (32, 1f, 32), (32, 2f, 64) })
                    {
                        Bitmap icon = LucideIcons.Render(name, size, scale, Ink);
                        Assert.That(icon, Is.Not.Null, $"{name} at {size}px x{scale}");
                        if (icon == null)
                            continue;
                        Assert.That(icon.Width, Is.EqualTo(pixels), $"{name} at {size}px x{scale}");
                        Assert.That(icon.Height, Is.EqualTo(pixels), $"{name} at {size}px x{scale}");
                        Assert.That(OpaquePixels(icon), Is.GreaterThan(pixels / 2), $"{name} at {size}px x{scale} draws nothing");
                    }
                }
            });
        }

        [Test]
        public void EveryEmbeddedIcon_IsInTheTable_SoNoneIsShippedForNothing()
        {
            var embedded = new HashSet<string>(LucideIcons.EmbeddedNames());
            var used = new HashSet<string>(DesignerIcons.AllLucideNames());

            // the ones the viewer shows too are the viewer's, not shipped a second time here
            var viewers = new HashSet<string>(ViewerIcons.Set.EmbeddedNames());

            Assert.That(embedded.Except(used), Is.Empty, "embedded but not in DesignerIcons");
            Assert.That(used.Except(embedded).Except(viewers), Is.Empty, "in DesignerIcons but not embedded");
            Assert.That(embedded.Intersect(viewers), Is.Empty, "embedded here and in the viewer");
        }

        [Test]
        public void LucidesLicence_IsEmbeddedBesideTheIcons()
        {
            using Stream stream = typeof(LucideIcons).Assembly.GetManifestResourceStream(LucideIcons.ResourcePrefix + "LICENSE");
            Assert.That(stream, Is.Not.Null);
            string licence = new StreamReader(stream!).ReadToEnd();
            Assert.That(licence, Does.StartWith("ISC License"));
            Assert.That(licence, Does.Contain("Feather"), "the MIT notice of the icons derived from Feather");
        }

        [Test]
        public void TheSameRequest_GivesTheSameBitmap_AndAnotherColourAnother()
        {
            Bitmap once = LucideIcons.Render("save", 16, 1, Ink);
            Bitmap again = LucideIcons.Render("save", 16, 1, Ink);
            Bitmap red = LucideIcons.Render("save", 16, 1, Color.Red);

            Assert.That(again, Is.SameAs(once));
            Assert.That(red, Is.Not.SameAs(once));
        }

        [Test]
        public void TheIcon_IsDrawnInTheColourItIsAskedFor()
        {
            Bitmap icon = LucideIcons.Render("square", 24, 1, Ink);

            // the square's left edge: x = 3, from y = 5 to 19
            Color edge = icon.GetPixel(3, 12);
            Assert.That(edge.A, Is.EqualTo(255));
            Assert.That(Color.FromArgb(edge.R, edge.G, edge.B).ToArgb(), Is.EqualTo(Ink.ToArgb()));
        }

        // ── The reader, one element at a time ────────────────────────────────────

        // Drawn 24 pixels square, so a pixel is a unit of the view box: the 2-unit stroke of a line at
        // y = 12 covers the pixel rows 11 and 12.
        private static Bitmap Draw(string elements, Color? color = null) =>
            LucideIcons.RenderSvg(
                "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"24\" height=\"24\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" " +
                "stroke-width=\"2\" stroke-linecap=\"round\" stroke-linejoin=\"round\">" + elements + "</svg>",
                24, color ?? Ink);

        private static void AssertInk(Bitmap icon, params (int X, int Y)[] pixels)
        {
            foreach (var (x, y) in pixels)
                Assert.That(icon.GetPixel(x, y).A, Is.GreaterThan(200), $"no stroke at ({x}, {y})");
        }

        private static void AssertClear(Bitmap icon, params (int X, int Y)[] pixels)
        {
            foreach (var (x, y) in pixels)
                Assert.That(icon.GetPixel(x, y).A, Is.LessThan(30), $"something drawn at ({x}, {y})");
        }

        [Test]
        public void Path()
        {
            Bitmap icon = Draw("<path d=\"M4 12h16\" />");
            Assert.That(icon, Is.Not.Null);
            AssertInk(icon, (12, 11), (12, 12), (4, 12), (19, 12));
            AssertClear(icon, (12, 4), (12, 20), (1, 12), (22, 12));
        }

        [Test]
        public void Circle_IsStrokedNotFilled()
        {
            Bitmap icon = Draw("<circle cx=\"12\" cy=\"12\" r=\"8\" />");
            Assert.That(icon, Is.Not.Null);
            AssertInk(icon, (12, 4), (12, 19), (4, 12), (19, 12));
            AssertClear(icon, (12, 12), (1, 1), (9, 9));
        }

        [Test]
        public void Rect_AndItsRoundedCorners()
        {
            Bitmap square = Draw("<rect x=\"4\" y=\"4\" width=\"16\" height=\"16\" />");
            Assert.That(square, Is.Not.Null);
            AssertInk(square, (4, 4), (12, 4), (4, 12), (19, 19));
            AssertClear(square, (12, 12), (1, 1));

            // rx alone rounds both ways: the corner itself is cut off
            Bitmap rounded = Draw("<rect x=\"4\" y=\"4\" width=\"16\" height=\"16\" rx=\"8\" />");
            Assert.That(rounded, Is.Not.Null);
            AssertInk(rounded, (12, 4), (4, 12));
            AssertClear(rounded, (4, 4), (19, 19), (12, 12));
        }

        [Test]
        public void Line()
        {
            Bitmap icon = Draw("<line x1=\"4\" y1=\"20\" x2=\"20\" y2=\"4\" />");
            Assert.That(icon, Is.Not.Null);
            AssertInk(icon, (12, 11), (11, 12));
            AssertClear(icon, (4, 4), (19, 19));
        }

        [Test]
        public void Polyline_IsOpen_AndPolygon_IsClosed()
        {
            Bitmap open = Draw("<polyline points=\"4,4 12,20 20,4\" />");
            Bitmap closed = Draw("<polygon points=\"4 4 12 20 20 4\" />");
            Assert.That(open, Is.Not.Null);
            Assert.That(closed, Is.Not.Null);

            AssertInk(open, (8, 12), (15, 12));
            AssertClear(open, (12, 4), (12, 10));
            AssertInk(closed, (8, 12), (15, 12), (12, 4));
            AssertClear(closed, (12, 10));
        }

        [Test]
        public void Ellipse()
        {
            Bitmap icon = Draw("<ellipse cx=\"12\" cy=\"12\" rx=\"8\" ry=\"4\" />");
            Assert.That(icon, Is.Not.Null);
            AssertInk(icon, (12, 8), (12, 15), (4, 12), (19, 12));
            AssertClear(icon, (12, 4), (12, 12), (12, 19));
        }

        [Test]
        public void AnElementsOwnFillAndStroke_AreHonoured()
        {
            // a dot filled in the current colour, as Lucide draws some: its middle is ink
            Bitmap dot = Draw("<circle cx=\"12\" cy=\"12\" r=\"4\" fill=\"currentColor\" />");
            Assert.That(dot, Is.Not.Null);
            AssertInk(dot, (12, 12));

            // a colour given outright, and an element that is not stroked at all
            Bitmap red = Draw("<path d=\"M4 12h16\" stroke=\"#FF0000\" /><path d=\"M4 4h16\" stroke=\"none\" />");
            Assert.That(red, Is.Not.Null);
            Color pixel = red.GetPixel(12, 12);
            Assert.That((pixel.A, pixel.R, pixel.G, pixel.B), Is.EqualTo((255, 255, 0, 0)));
            AssertClear(red, (12, 4));
        }

        [Test]
        public void SomethingThatIsNotAnIconItCanDraw_GivesNoImage_AndNoException()
        {
            Assert.Multiple(() =>
            {
                foreach (string svg in new[]
                {
                    "",
                    "not xml at all",
                    "<svg viewBox=\"0 0 24 24\"><path d=\"M4 12h16\"",                          // not closed
                    "<html><path d=\"M4 12h16\" /></html>",                                  // not an svg
                    "<svg viewBox=\"0 0 24 24\"><path d=\"this is not path data\" /></svg>",
                    "<svg viewBox=\"0 0 24 24\"><text x=\"4\" y=\"12\">A</text></svg>",       // not in the subset
                    "<svg viewBox=\"0 0 24\"><path d=\"M4 12h16\" /></svg>",                 // a view box of three numbers
                    "<svg viewBox=\"0 0 24 24\"><circle cx=\"12\" cy=\"twelve\" r=\"4\" /></svg>",
                    "<svg viewBox=\"0 0 24 24\"><polyline points=\"4 4 12\" /></svg>",
                    "<svg viewBox=\"0 0 24 24\"><path d=\"M4 12h16\" stroke=\"url(#gradient)\" /></svg>",
                    "<svg viewBox=\"0 0 24 24\"></svg>",                                     // nothing to draw
                    "<!DOCTYPE svg [<!ENTITY e \"x\">]><svg viewBox=\"0 0 24 24\"><path d=\"M4 12h16\" /></svg>",
                })
                {
                    Bitmap icon = null;
                    Assert.DoesNotThrow(() => icon = LucideIcons.RenderSvg(svg, 16, Ink), svg);
                    Assert.That(icon, Is.Null, svg);
                }

                Assert.DoesNotThrow(() => Assert.That(LucideIcons.Render("no-such-icon", 16, 1, Ink), Is.Null));
                Assert.That(DesignerIcons.LucideName("No.Such.Command"), Is.Null);
            });
        }
    }
}
