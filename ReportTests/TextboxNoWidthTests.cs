#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UglyToad.PdfPig;

namespace ReportTests
{
    /// <summary>
    /// A textbox with no Width in a page header reaches the page's right margin. It used the
    /// report body's width instead, so a box left of it began past its end and printed one letter
    /// per line (ENG-08a).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class TextboxNoWidthTests
    {
        private const string Ns = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";
        private readonly bool _native;

        public TextboxNoWidthTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Report(string width = "2.75cm", string headerLeft = "14.75cm") => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns}"">
  <Width>{width}</Width>
  <Body><Height>10cm</Height><ReportItems>
    <Textbox Name=""B""><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>1cm</Width>
      <Paragraphs><Paragraph><TextRuns><TextRun><Value>BODY</Value></TextRun></TextRuns></Paragraph></Paragraphs><Style /></Textbox>
  </ReportItems></Body>
  <Page><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth>
    <LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin>
    <TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin>
    <PageHeader><Height>1cm</Height>
      <PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage>
      <ReportItems>
        <Textbox Name=""A""><CanGrow>true</CanGrow>
          <Paragraphs><Paragraph><TextRuns><TextRun><Value>=""Jan 15 26, 09:30""</Value>
            <Style><FontFamily>Arial</FontFamily><FontSize>8pt</FontSize></Style></TextRun></TextRuns>
            <Style><TextAlign>Right</TextAlign></Style></Paragraph></Paragraphs>
          <Top>0cm</Top><Left>{headerLeft}</Left><Height>0.75cm</Height><Style /></Textbox>
      </ReportItems></PageHeader>
  </Page>
  <Language>en-US</Language>
</Report>";

        [Test]
        public Task AHeaderTextboxWithNoWidth_ReachesTheRightMargin() =>
            AssertRightEdgeOfHeaderText(Report());

        [Test]
        public Task AHeaderTextboxWithNoWidth_UsesThePagePrintableWidth() =>
            AssertRightEdgeOfHeaderText(Report("18cm", "0cm"));

        private async Task AssertRightEdgeOfHeaderText(string rdl)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            await report.RunGetData(null);
            using var _ = report;
            using var memory = new MemoryStreamGen();
            await report.RunRender(memory, OutputPresentationType.PDF);
            using var pdf = PdfDocument.Open(((MemoryStream)memory.GetStream()).ToArray());
            var words = pdf.GetPage(1).GetWords();
            Assert.That(words.Select(w => w.Text), Is.SupersetOf(new[] { "Jan", "15", "26,", "09:30" }));
            var last = words.Single(w => w.Text == "09:30").Letters.Last();
            Assert.That(last.GlyphRectangle.Right, Is.EqualTo(566.9).Within(1.0));
        }
    }
}
#endif
