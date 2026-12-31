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
            Assert.That(width, Is.GreaterThan(5.5f));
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
