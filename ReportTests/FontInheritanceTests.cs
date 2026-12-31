#if NET8_0_OR_GREATER
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using ReportTests.Utils;
using UglyToad.PdfPig;

namespace ReportTests
{
    /// <summary>
    /// ENG-15: a text run with no FontFamily takes the textbox's or paragraph's family, and a
    /// run in Symbol is drawn in the Symbol font rather than in a fallback text font.
    /// </summary>
    [TestFixture]
    public class FontInheritanceTests
    {
        [SetUp]
        public void Prepare() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Report(string textbox) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2010/01/reportdefinition"">
  <ReportSections><ReportSection><Body><ReportItems>
    {textbox}
  </ReportItems><Height>10cm</Height></Body><Width>18cm</Width>
  <Page><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth><LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin><TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin></Page></ReportSection></ReportSections>
  <Language>en-US</Language>
</Report>";

        private static string Run(string value, string style = "") =>
            $"<TextRun><Value>{System.Security.SecurityElement.Escape(value)}</Value><Style>{style}</Style></TextRun>";

        private static async Task<UglyToad.PdfPig.Content.Page> Render(string textbox, string name)
        {
            var outputFolder = GeneralUtils.OutputTestsFolder();
            Directory.CreateDirectory(outputFolder.LocalPath);
            string output = Path.Combine(outputFolder.LocalPath, name + "_" + Guid.NewGuid().ToString("N") + ".pdf");
            using (var report = await new RDLParser(Report(textbox)) { SkipDatabaseSchemaValidation = true }.Parse())
            {
                Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4));
                await report.RunGetData(null);
                report.Folder = outputFolder.LocalPath;
                using var sg = new OneFileStreamGen(output, true);
                await report.RunRender(sg, OutputPresentationType.PDF);
            }
            using var pdf = PdfDocument.Open(output);
            var pages = pdf.GetPages().ToArray();
            File.Delete(output);
            return pages.Single();
        }

        [Test]
        public async Task ATextRunWithoutAFamily_InheritsTheBoxFamily()
        {
            string box = @"<Textbox Name=""A""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns>" +
                Run("Box", "<FontFamily>Arial</FontFamily><FontSize>10pt</FontSize>") +
                Run(" Inherited", "<FontSize>10pt</FontSize>") +
                @"</TextRuns></Paragraph></Paragraphs><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>14cm</Width>
                <Style><FontFamily>Courier New</FontFamily></Style></Textbox>";

            var page = await Render(box, "FontInheritanceBox");
            var words = page.GetWords().ToArray();
            string boxFont = words.Single(w => w.Text == "Box").Letters[0].FontName;
            string inheritedFont = words.Single(w => w.Text == "Inherited").Letters[0].FontName;

            Assert.That(inheritedFont, Is.EqualTo("CourierNewPSMT").IgnoreCase.Or.Contain("Courier").Or.Contain("LiberationMono"));
            Assert.That(boxFont, Does.Not.Contain("Courier"));
        }

        [Test]
        public async Task ATextRunWithoutAFamily_InheritsTheParagraphFamily()
        {
            string box = @"<Textbox Name=""A""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns>" +
                Run("Para", "<FontSize>10pt</FontSize>") +
                @"</TextRuns><Style><FontFamily>Courier New</FontFamily></Style></Paragraph></Paragraphs><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>14cm</Width>
                <Style><FontFamily>Times New Roman</FontFamily></Style></Textbox>";

            var page = await Render(box, "FontInheritanceParagraph");
            string font = page.GetWords().Single(w => w.Text == "Para").Letters[0].FontName;

            Assert.That(font, Is.EqualTo("CourierNewPSMT").IgnoreCase.Or.Contain("Courier").Or.Contain("LiberationMono"));
        }

        [Test]
        public async Task ASymbolRun_IsDrawnInTheSymbolFont()
        {
            string box = @"<Textbox Name=""A""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns>" +
                Run("·", "<FontFamily>Symbol</FontFamily><FontSize>8pt</FontSize>") +
                Run(" after", "<FontFamily>Times New Roman</FontFamily><FontSize>8pt</FontSize>") +
                @"</TextRuns></Paragraph></Paragraphs><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>14cm</Width>
                <Style /></Textbox>";

            var page = await Render(box, "SymbolRun");
            var words = page.GetWords().ToArray();
            string symbolFont = page.Letters.Single(l => l.FontName.Contains("Symbol", StringComparison.OrdinalIgnoreCase)).FontName;
            string textFont = words.Single(w => w.Text == "after").Letters[0].FontName;

            Assert.That(symbolFont, Does.StartWith("Symbol").IgnoreCase);
            Assert.That(textFont, Does.Not.Contain("Noto").IgnoreCase);
        }
    }
}
#endif
