using System.IO;
using Majorsilence.Pdf;
using NUnit.Framework;
using UglyToad.PdfPig;

namespace Majorsilence.Pdf.Tests
{
    [TestFixture]
    public class Pr845PdfTests
    {
        private static string Bundled(string name)
        {
            string path = Path.Combine(Majorsilence.Forms.Drawing.FontResourceLoader.GetFontDirectory(), name);
            Assume.That(File.Exists(path), Is.True, name + " is not bundled");
            return path;
        }

        [Test]
        public void StandardCourierNewAlias_MeasuresAsCourier()
        {
            var doc = PdfDocument.Create();
            var canvas = doc.AddPage(PageSizes.A4);
            // Courier is 600/1000 em per glyph; the unresolved default was 500.
            float width = canvas.MeasureTextWidth("iiii", TextStyle.Default.WithStandardFont("Courier New").WithSize(10));
            Assert.That(width, Is.EqualTo(24f).Within(0.01f));
        }

        [Test]
        public void StandardSymbol_HasItsOwnWidths()
        {
            var doc = PdfDocument.Create();
            var canvas = doc.AddPage(PageSizes.A4);
            float width = canvas.MeasureTextWidth("A", TextStyle.Default.WithStandardFont("Symbol").WithSize(10));
            Assert.That(width, Is.EqualTo(7.22f).Within(0.01f));
            Assert.That(canvas.MeasureTextWidth("H", TextStyle.Default.WithStandardFont("Symbol").WithSize(10)), Is.EqualTo(7.22f).Within(0.01f));
            Assert.That(canvas.MeasureTextWidth("G", TextStyle.Default.WithStandardFont("Symbol").WithSize(10)), Is.EqualTo(6.03f).Within(0.01f));
            Assert.That(canvas.MeasureTextWidth("M", TextStyle.Default.WithStandardFont("Symbol").WithSize(10)), Is.EqualTo(8.89f).Within(0.01f));
        }

        [Test]
        public void StandardZapfDingbats_UsesItsOwnWidths()
        {
            var canvas = PdfDocument.Create().AddPage(PageSizes.A4);
            float width = canvas.MeasureTextWidth("!!", TextStyle.Default.WithStandardFont("ZapfDingbats").WithSize(10));
            Assert.That(width, Is.EqualTo(19.48f).Within(0.01f));
        }

        [Test]
        public void StandardSymbolFontObject_UsesBuiltInEncoding()
        {
            var style = TextStyle.Default.WithStandardFont("Symbol").WithSize(10);
            byte[] bytes = PdfDocument.Create().AddPage(PageSizes.A4, c => c.DrawText("A", 100, 100, style)).ToBytes();
            string pdf = System.Text.Encoding.Latin1.GetString(bytes);
            Assert.That(pdf, Does.Contain("/BaseFont /Symbol"));
            Assert.That(pdf, Does.Not.Contain("/Encoding /WinAnsiEncoding"));
        }

        [Test]
        public void StandardSymbol_RegisteredFont_UsesComplexLayoutWhenMeasuring()
        {
            string font = Bundled("NotoSansSymbols-Regular.ttf");
            var registry = new FontRegistry().AddFamily("Symbol", regular: font);
            var canvas = PdfDocument.Create().WithFontRegistry(registry).AddPage(PageSizes.A4);
            var style = TextStyle.Default.WithStandardFont("Symbol").WithSize(10);
            float plain = canvas.MeasureTextWidth("\u2197 \u2197", style);
            float spaced = canvas.MeasureTextWidth("\u2197 \u2197", style.WithWordSpacing(10));
            Assert.That(spaced - plain, Is.EqualTo(10f).Within(0.01f));
        }

        [Test]
        public void BreakLines_RegisteredSymbolFont_UsesCompleteRunFont()
        {
            string font = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory,
                "..", "..", "..", "..", "ReportTests", "Fonts", "NotoSansDevanagari-Regular.ttf"));
            Assume.That(File.Exists(font), Is.True, font + " is not present");
            var registry = new FontRegistry().AddFamily("Symbol", regular: font);
            var canvas = PdfDocument.Create().WithFontRegistry(registry).AddPage(PageSizes.A4);
            var style = TextStyle.Default.WithStandardFont("Symbol").WithSize(10);
            var lines = canvas.BreakLines("\u0915 \u0915", 17.9f, style);
            Assert.That(lines.Count, Is.EqualTo(1));
        }

        [Test]
        public void BreakLines_ReturnedLineCarriesResolvedStyle()
        {
            string font = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory,
                "..", "..", "..", "..", "ReportTests", "Fonts", "NotoSansDevanagari-Regular.ttf"));
            Assume.That(File.Exists(font), Is.True, font + " is not present");
            var registry = new FontRegistry().AddFamily("Symbol", regular: font);
            var canvas = PdfDocument.Create().WithFontRegistry(registry).AddPage(PageSizes.A4);
            var style = TextStyle.Default.WithStandardFont("Symbol").WithSize(10);
            var lines = canvas.BreakLines("111 \u0915", 20f, style);
            Assert.That(lines[0].Text, Is.EqualTo("111"));
            Assert.That(lines[0].Style, Is.Not.Null);
            Assert.That(lines[0].Style!.StandardOnly, Is.False);
            Assert.That(lines[0].Width, Is.EqualTo(canvas.MeasureTextWidth("111", lines[0].Style)).Within(0.01f));
        }

        [Test]
        public void StandardSymbol_UnmappableCharacter_UsesRegisteredSymbolFont()
        {
            string font = Bundled("NotoSansSymbols-Regular.ttf");
            var registry = new FontRegistry().AddFamily("Symbol", regular: font);
            var style = TextStyle.Default.WithStandardFont("Symbol").WithSize(14);
            byte[] bytes = PdfDocument.Create().WithFontRegistry(registry)
                .AddPage(PageSizes.A4, c => c.DrawText("\u2197", 100, 100, style)).ToBytes();
            using var doc = UglyToad.PdfPig.PdfDocument.Open(bytes);
            Assert.That(doc.GetPage(1).Letters, Is.Not.Empty);
        }
    }
}
