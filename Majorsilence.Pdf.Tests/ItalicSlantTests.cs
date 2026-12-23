// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Majorsilence.Pdf;
using NUnit.Framework;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Graphics.Operations.TextPositioning;
using PdfPig = UglyToad.PdfPig.PdfDocument;

namespace Majorsilence.Pdf.Tests
{
    // Italic text in an embedded font with no italic face is drawn slanted, as Windows draws it:
    // sheared about its baseline by a third of its height, at the upright face's own widths.
    [TestFixture]
    public class ItalicSlantTests
    {
        private static string Bundled(string name)
        {
            string path = Path.Combine(Majorsilence.Forms.Drawing.FontResourceLoader.GetFontDirectory(), name);
            Assume.That(File.Exists(path), Is.True, name + " is not bundled");
            return path;
        }

        // A family with no italic face, one with all four, and one whose italic slots hold upright fonts.
        private static FontRegistry Fonts()
        {
            string regular = Bundled("LiberationSans-Regular.ttf"), bold = Bundled("LiberationSans-Bold.ttf");
            return new FontRegistry()
                .AddFamily("Upright", regular: regular, bold: bold)
                .AddFamily("Full", regular: regular, bold: bold,
                    italic: Bundled("LiberationSans-Italic.ttf"), boldItalic: Bundled("LiberationSans-BoldItalic.ttf"))
                .AddFamily("Filled", regular: regular, bold: bold, italic: regular, boldItalic: bold)
                .AddFamily("Symbols", regular: Bundled("NotoSansSymbols-Regular.ttf"))
                .AddFamily("Hebrew", regular: Bundled("NotoSansHebrew-Regular.ttf"));
        }

        private static (List<double[]> Matrices, List<Letter> Letters) Draw(string text, TextStyle style, FontRegistry? fonts = null)
        {
            byte[] pdf = PdfDocument.Create().WithFontRegistry(fonts ?? Fonts())
                .AddPage(PageSizes.A4, c => c.DrawText(text, 100, 100, style)).ToBytes();
            using var doc = PdfPig.Open(pdf);
            var page = doc.GetPage(1);
            return (page.Operations.OfType<SetTextMatrix>().Select(m => m.Value.Select(v => (double)v).ToArray()).ToList(),
                page.Letters.ToList());
        }

        private static TextStyle Style(string family) => TextStyle.Default.WithFamily(family).WithSize(20);

        private static void AssertSlantedAt(double[] matrix, double x, double y)
        {
            Assert.That(matrix.Take(4), Is.EqualTo(new[] { 1, 0, 1 / 3.0, 1 }).Within(0.001));
            Assert.That(matrix[4], Is.EqualTo(x).Within(0.01));
            Assert.That(matrix[5], Is.EqualTo(y).Within(0.01));
        }

        private static readonly double Baseline = PageSizes.A4.Height - 100;

        [TestCase(false)]
        [TestCase(true)]
        public void AFamilyWithNoItalicFace_IsSlantedAboutTheBaseline_AtItsOwnWidths(bool bold)
        {
            var upright = Draw("Total Due", Style("Upright").WithBold(bold));
            var italic = Draw("Total Due", Style("Upright").WithBold(bold).WithItalic());

            Assert.That(upright.Matrices, Is.Empty);
            Assert.That(italic.Matrices, Has.Count.EqualTo(1));
            AssertSlantedAt(italic.Matrices[0], 100, Baseline);
            Assert.That(italic.Letters.Select(l => l.StartBaseLine.X),
                Is.EqualTo(upright.Letters.Select(l => l.StartBaseLine.X)).Within(0.01));
        }

        [Test]
        public void KernedText_IsSlanted_AndStillKerned()
        {
            var style = Style("Upright").WithKerning();
            var upright = Draw("Taxes", style);
            var italic = Draw("Taxes", style.WithItalic());

            AssertSlantedAt(italic.Matrices.Single(), 100, Baseline);
            Assert.That(italic.Letters.Select(l => l.StartBaseLine.X),
                Is.EqualTo(upright.Letters.Select(l => l.StartBaseLine.X)).Within(0.01));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AFamilyWithAnItalicFace_IsNotSlanted(bool bold) =>
            Assert.That(Draw("Total", Style("Full").WithBold(bold).WithItalic()).Matrices, Is.Empty);

        // The font decides, not the slot it was registered in.
        [TestCase(false)]
        [TestCase(true)]
        public void AnUprightFontRegisteredAsTheItalic_IsSlanted(bool bold) =>
            AssertSlantedAt(Draw("Total", Style("Filled").WithBold(bold).WithItalic()).Matrices.Single(), 100, Baseline);

        [Test]
        public void AFontFile_IsSlantedOnlyWhenItIsUpright()
        {
            var style = TextStyle.Default.WithSize(20).WithItalic();
            AssertSlantedAt(Draw("Total", style.WithFontFile(Bundled("LiberationSans-Regular.ttf"))).Matrices.Single(), 100, Baseline);
            Assert.That(Draw("Total", style.WithFontFile(Bundled("LiberationSans-Italic.ttf"))).Matrices, Is.Empty);
        }

        [Test]
        public void AStandardFont_KeepsItsOwnOblique() =>
            Assert.That(Draw("Total", Style("Helvetica").WithItalic()).Matrices, Is.Empty);

        // The rotation places the origin, so the slant is in the rotated text's own axes.
        [Test]
        public void VerticalText_IsSlantedAlongItsOwnBaseline()
        {
            AssertSlantedAt(Draw("Total", Style("Upright").WithItalic().WithVertical()).Matrices.Single(), 0, 0);
            AssertSlantedAt(Draw("Total", Style("Upright").WithItalic().WithVerticalDown()).Matrices.Single(), 0, 0);
        }

        // Each font of a line counts on its own, and one after another starts where the last ended.
        [TestCase(false)]
        [TestCase(true)]
        public void AFallbackFontWithNoItalic_IsSlanted_TheItalicTextAroundItIsNot(bool vertical)
        {
            const string arrow = "\u2197";
            var full = new TrueTypeFont(Bundled("LiberationSans-Italic.ttf"));
            var symbols = new TrueTypeFont(Bundled("NotoSansSymbols-Regular.ttf"));
            Assume.That(full.GetGlyphId(0x2197), Is.Zero);
            Assume.That(symbols.GetGlyphId(0x2197), Is.Not.Zero);

            var (matrices, _) = Draw("ab" + arrow + "cd", Style("Full").WithItalic().WithVertical(vertical),
                Fonts().AddFallback("Symbols"));

            double x = vertical ? 0 : 100, y = vertical ? 0 : Baseline;
            double first = full.GetWidthPoint("ab", 20f), second = symbols.GetWidthPoint(arrow, 20f);
            Assert.That(matrices, Has.Count.EqualTo(2));
            AssertSlantedAt(matrices[0], x + first, y);
            Assert.That(matrices[1], Is.EqualTo(new[] { 1, 0, 0, 1, x + first + second, y }).Within(0.01));
        }

        [Test]
        public void RightToLeftText_IsSlanted_AndTheItalicTextBesideItIsNot()
        {
            const string shalom = "\u05E9\u05DC\u05D5\u05DD";
            var hebrew = new TrueTypeFont(Bundled("NotoSansHebrew-Regular.ttf"));
            Assume.That(hebrew.GetGlyphId('a'), Is.Zero);

            var alone = Draw(shalom, Style("Hebrew").WithItalic());
            AssertSlantedAt(alone.Matrices.Single(), 100, Baseline);

            var mixed = Draw(shalom + "ab", Style("Hebrew").WithItalic(), Fonts().AddFallback("Full"));
            Assert.That(mixed.Matrices, Has.Count.EqualTo(2));
            AssertSlantedAt(mixed.Matrices[0], 100, Baseline);
            Assert.That(mixed.Matrices[1],
                Is.EqualTo(new[] { 1, 0, 0, 1, 100 + hebrew.GetWidthPoint(shalom, 20f), Baseline }).Within(0.01));
        }
    }
}
