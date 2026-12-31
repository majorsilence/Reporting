#if NET8_0_OR_GREATER
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using ReportTests.Utils;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace ReportTests
{
    /// <summary>
    /// A Textbox that omits CanGrow clips like an explicit false by default; the Custom flag
    /// OmittedCanGrowOverflow lets it wrap its value and draw every line, as the Windows renderer
    /// did for some existing reports.
    /// </summary>
    [TestFixture]
    public class LastWrappedWordTests
    {
        [SetUp]
        public void Prepare() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Rdl(string textbox, string year = "2010") => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/{year}/01/reportdefinition"">
  <PageWidth>8.5in</PageWidth>
  <PageHeight>11in</PageHeight>
  <LeftMargin>0.5in</LeftMargin>
  <RightMargin>0.5in</RightMargin>
  <TopMargin>0.5in</TopMargin>
  <BottomMargin>0.5in</BottomMargin>
  <Width>7.5in</Width>
  <Body>
    <Height>2in</Height>
    <ReportItems>
      {textbox}
    </ReportItems>
  </Body>
</Report>";

        private const string Overflow = "<Custom><OmittedCanGrowOverflow>true</OmittedCanGrowOverflow></Custom>";

        private static string Box(string name, string top, string canGrow, string value, string custom = "") => $@"
      <Textbox Name=""{name}"">
        <Top>{top}</Top>
        <Left>0.25in</Left>
        <Width>0.75in</Width>
        <Height>0.5cm</Height>
        {canGrow}
        {custom}
        <Value>{value}</Value>
        <Style>
          <FontFamily>Tahoma</FontFamily>
          <FontSize>8pt</FontSize>
          <PaddingLeft>2pt</PaddingLeft>
          <PaddingRight>2pt</PaddingRight>
          <PaddingTop>2pt</PaddingTop>
          <PaddingBottom>2pt</PaddingBottom>
        </Style>
      </Textbox>";

        private static async Task<(Letter[] letters, string[] words)> Render(string rdl)
        {
            var outputFolder = GeneralUtils.OutputTestsFolder();
            Directory.CreateDirectory(outputFolder.LocalPath);
            string output = Path.Combine(outputFolder.LocalPath, "LastWrappedWord_" + Guid.NewGuid().ToString("N") + ".pdf");
            using (var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse())
            {
                report.Folder = outputFolder.LocalPath;
                await report.RunGetData(null);
                using var sg = new OneFileStreamGen(output, true);
                await report.RunRender(sg, OutputPresentationType.PDF);
            }
            using var pdf = PdfDocument.Open(output);
            var page = pdf.GetPages().Single();
            var letters = page.Letters.ToArray();
            var words = page.GetWords().Select(w => w.Text).ToArray();
            File.Delete(output);
            return (letters, words);
        }

        private static async Task<string> RenderSvg(string rdl)
        {
            var outputFolder = GeneralUtils.OutputTestsFolder();
            Directory.CreateDirectory(outputFolder.LocalPath);
            string output = Path.Combine(outputFolder.LocalPath, "LastWrappedWord_" + Guid.NewGuid().ToString("N") + ".svg");
            using (var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse())
            {
                report.Folder = outputFolder.LocalPath;
                await report.RunGetData(null);
                using var sg = new OneFileStreamGen(output, true);
                await report.RunRender(sg, OutputPresentationType.SVG);
            }
            string svg = File.ReadAllText(output);
            File.Delete(output);
            return svg;
        }

        [Test]
        public async Task OmittedCanGrow_WithoutOptIn_ClipsTheWrappedLastWord()
        {
            string rdl = Rdl(
                Box("A", "0.25in", "", "Blue Midi Shirt") +
                Box("B", "0.5in", "", "Example"));

            var (_, words) = await Render(rdl);

            Assert.That(words, Does.Contain("Blue").And.Contain("Midi").And.Not.Contain("Shirt"));
            Assert.That(words, Does.Contain("Example"));
        }

        [Test]
        public async Task OmittedCanGrow_SvgDrawsTheWrappedLastLine()
        {
            string svg = await RenderSvg(Rdl(Box("A", "0.25in", "", "Blue Midi Shirt", Overflow)));
            Assert.That(svg, Does.Contain("Shirt"));
        }

        [Test]
        public async Task OmittedCanGrow_DrawsTheWrappedLastWord()
        {
            string rdl = Rdl(
                Box("A", "0.25in", "", "Blue Midi Shirt", Overflow) +
                Box("B", "0.5in", "", "Example"));

            var (letters, words) = await Render(rdl);

            Assert.Multiple(() =>
            {
                Assert.That(words, Does.Contain("Blue").And.Contain("Midi").And.Contain("Shirt"));
                Assert.That(words, Does.Contain("Example"));
                Letter first = letters.First(l => l.Value == "B");
                Letter last = letters.First(l => l.Value == "S");
                Letter below = letters.First(l => l.Value == "E");
                Assert.That(last.StartBaseLine.Y, Is.LessThan(first.StartBaseLine.Y), "Shirt is on the next line");
                Assert.That(below.StartBaseLine.Y, Is.LessThan(last.StartBaseLine.Y), "the box below is not moved");
            });
        }

        [Test]
        public async Task OmittedCanGrow_InA2005Report_StillClipsTheWrappedLastWord()
        {
            string rdl = Rdl(
                Box("A", "0.25in", "", "Blue Midi Shirt") +
                Box("B", "0.5in", "", "Example"), "2005");

            var (_, words) = await Render(rdl);

            Assert.That(words, Does.Contain("Blue").And.Contain("Midi").And.Not.Contain("Shirt"));
            Assert.That(words, Does.Contain("Example"));
        }

        [Test]
        public async Task ExplicitCanGrowFalse_StillClipsTheWrappedLastWord()
        {
            string rdl = Rdl(
                Box("A", "0.25in", "<CanGrow>false</CanGrow>", "Blue Midi Shirt", Overflow) +
                Box("B", "0.5in", "<CanGrow>false</CanGrow>", "Example"));

            var (_, words) = await Render(rdl);

            Assert.That(words, Does.Contain("Blue").And.Contain("Midi").And.Not.Contain("Shirt"));
            Assert.That(words, Does.Contain("Example"));
        }
    }
}
#endif
