#if NET8_0_OR_GREATER
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Forms.Drawing;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using ReportTests.Utils;
using UglyToad.PdfPig;

namespace ReportTests
{
    /// <summary>
    /// Without an explicit LineHeight, lines sit the font's ascent and descent apart, with no
    /// line gap, and a growing box is its lines at that height to the point rather than rounded
    /// up to a whole pixel. The engine previously used the TrueType line gap (Arial 10pt at
    /// 11.50pt instead of 11.17pt) and rounded box heights up in whole pixels.
    /// </summary>
    [TestFixture]
    public class LinePitchTests
    {
        private const float ArialPerPoint = 2288f / 2048f; // hhea ascent + descent

        [SetUp]
        public void Prepare() => RdlEngineConfig.RdlEngineConfigInit();

        private static string PlainRdl() => @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <PageWidth>21cm</PageWidth><PageHeight>29.7cm</PageHeight>
  <LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin>
  <TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin>
  <Width>18cm</Width>
  <Body><Height>10cm</Height><ReportItems>
    <Textbox Name=""T"">
      <Top>0cm</Top><Left>0cm</Left><Width>6cm</Width><Height>0.6cm</Height>
      <CanGrow>true</CanGrow>
      <Value>L1&#10;L2&#10;L3&#10;L4&#10;L5</Value>
      <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style>
    </Textbox>
  </ReportItems></Body>
</Report>";

        [Test]
        public async Task PdfBaselines_AreTheFontsAscentAndDescentApart()
        {
            var outputFolder = GeneralUtils.OutputTestsFolder();
            Directory.CreateDirectory(outputFolder.LocalPath);
            string rdlPath = Path.Combine(outputFolder.LocalPath, "LinePitch_arial10.rdl");
            File.WriteAllText(rdlPath, PlainRdl());

            Report report = await RdlUtils.GetReport(new Uri(rdlPath));
            report.Folder = outputFolder.LocalPath;
            await report.RunGetData(null);

            string output = Path.Combine(outputFolder.LocalPath, "LinePitch_arial10.pdf");
            using (var sg = new OneFileStreamGen(output, true))
            {
                await report.RunRender(sg, OutputPresentationType.PDF);
            }

            using var pdf = PdfDocument.Open(output);
            double[] baselines = pdf.GetPages().Single().Letters
                .Where(l => l.Value.Trim().Length > 0)
                .Select(l => Math.Round(l.StartBaseLine.Y, 2))
                .Distinct().OrderByDescending(y => y).ToArray();

            Assert.That(baselines.Length, Is.EqualTo(5));
            float expected = 10f * ArialPerPoint;
            for (int i = 0; i < baselines.Length - 1; i++)
                Assert.That(baselines[i] - baselines[i + 1], Is.EqualTo(expected).Within(0.03),
                    $"lines {i + 1} and {i + 2}");
        }

        [Test]
        public async Task GrowingBox_IsItsLinesAtTheFontsAscentAndDescent()
        {
            string rdlPath = Path.Combine(GeneralUtils.OutputTestsFolder().LocalPath, "LinePitch_grow.rdl");
            Directory.CreateDirectory(Path.GetDirectoryName(rdlPath));
            File.WriteAllText(rdlPath, PlainRdl());
            Report report = await RdlUtils.GetReport(new Uri(rdlPath));
            await report.RunGetData(null);

            var box = report.ReportDefinition.Body.ReportItems.Items.OfType<Textbox>().Single();
            using var bitmap = new Bitmap(10, 10);
            using var g = Graphics.FromImage(bitmap);
            float height = await box.RunTextCalcHeight(report, g, null);

            Assert.That(height, Is.EqualTo(5f * 10f * ArialPerPoint).Within(0.05));
        }

        private static string HtmlRdl() => @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>400pt</Width>
  <Body><Height>300pt</Height><ReportItems>
    <Textbox Name=""Rich"">
      <Top>0pt</Top><Left>0pt</Left><Width>400pt</Width><Height>12pt</Height>
      <Value>One&lt;br/&gt;Two&lt;br/&gt;Three</Value>
      <CanGrow>true</CanGrow>
      <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><Format>html</Format>
        <PaddingLeft>0pt</PaddingLeft><PaddingRight>0pt</PaddingRight><PaddingTop>0pt</PaddingTop><PaddingBottom>0pt</PaddingBottom>
      </Style>
    </Textbox>
  </ReportItems></Body>
  <PageHeight>400pt</PageHeight><PageWidth>500pt</PageWidth>
</Report>";

        [Test]
        public async Task HtmlLines_AreTheFontsAscentAndDescentApart()
        {
            using var report = await new RDLParser(HtmlRdl()) { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            var runs = html.Cast<PageItem>().OfType<PageText>().Skip(1).Where(t => t.Text.Trim().Length > 0).ToArray();

            Assert.That(runs.Select(r => r.Text.Trim()), Is.EqualTo(new[] { "One", "Two", "Three" }));
            float expected = 10f * ArialPerPoint;
            Assert.That(runs[1].Y - runs[0].Y, Is.EqualTo(expected).Within(0.03));
            Assert.That(runs[2].Y - runs[1].Y, Is.EqualTo(expected).Within(0.03));
        }

        [Test]
        public async Task HtmlGrowingBox_IsItsLinesAtTheFontsAscentAndDescent()
        {
            using var report = await new RDLParser(HtmlRdl()) { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            var box = report.ReportDefinition.Body.ReportItems.Items.OfType<Textbox>().Single();
            using var bitmap = new Bitmap(10, 10);
            using var g = Graphics.FromImage(bitmap);
            float height = await box.RunTextCalcHeight(report, g, null);

            Assert.That(height, Is.EqualTo(3f * 10f * ArialPerPoint).Within(0.05));
        }
    }
}
#endif
