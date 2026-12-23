using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using UglyToad.PdfPig.Graphics.Operations.TextPositioning;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;

namespace ReportTests
{
    /// <summary>
    /// A report's italic text in a family with no italic face is slanted in its PDF; the same text
    /// set upright is not.
    /// </summary>
    [TestFixture]
    [NonParallelizable]     // PdfFonts registrations are process-wide
    public class ItalicSlantTests
    {
        [SetUp]
        public void SetUp()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            PdfFonts.Reset();
        }

        [TearDown]
        public void TearDown() => PdfFonts.Reset();

        [TestCase("Normal", 0)]
        [TestCase("Italic", 1)]
        public async Task ItalicTextInAFamilyWithNoItalicFace_IsSlanted(string fontStyle, int slanted)
        {
            string font = Path.Combine(Majorsilence.Forms.Drawing.FontResourceLoader.GetFontDirectory(), "LiberationSans-Bold.ttf");
            Assume.That(File.Exists(font), Is.True, "bundled fonts not available");
            PdfFonts.RegisterFont("Upright Only", regular: font);

            string rdl = $"""
                <?xml version="1.0" encoding="utf-8"?>
                <Report xmlns="http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition">
                  <PageWidth>8.5in</PageWidth><PageHeight>11in</PageHeight><Width>6.5in</Width>
                  <Body>
                    <Height>2in</Height>
                    <ReportItems>
                      <Textbox Name="T">
                        <Top>0in</Top><Left>0in</Left><Width>3in</Width><Height>12pt</Height>
                        <Value>Amount Due</Value>
                        <Style><FontFamily>Upright Only</FontFamily><FontSize>10pt</FontSize>
                          <FontStyle>{fontStyle}</FontStyle><FontWeight>Bold</FontWeight></Style>
                      </Textbox>
                    </ReportItems>
                  </Body>
                </Report>
                """;
            using var report = await new RDLParser(rdl).Parse();
            await report.RunGetData(null);
            using var sg = new MemoryStreamGen();
            await report.RunRender(sg, OutputPresentationType.PDF);

            using var pdf = PdfPigDocument.Open(((MemoryStream)sg.GetStream()).ToArray());
            var page = pdf.GetPage(1);
            Assert.That(page.Operations.OfType<SetTextMatrix>().Count(m => Math.Abs((double)m.Value[2] - 1 / 3.0) < 0.001),
                Is.EqualTo(slanted));
            Assert.That(string.Concat(page.Letters.Select(l => l.Value)), Is.EqualTo("Amount Due"));
        }
    }
}
