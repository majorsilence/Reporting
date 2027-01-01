#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A one-page report prints its page header and footer. Page one is also the last page, and
    /// the last-page test dropped them unless PrintOnLastPage was set (ENG-24).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class PageHeaderSinglePageTests
    {
        private const string Ns = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";
        private readonly bool _native;

        public PageHeaderSinglePageTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Textbox(string name, string value, string top) => $@"
          <Textbox Name=""{name}""><CanGrow>true</CanGrow>
            <Paragraphs><Paragraph><TextRuns><TextRun><Value>{value}</Value></TextRun></TextRuns></Paragraph></Paragraphs>
            <Top>{top}</Top><Left>0cm</Left><Height>0.6cm</Height><Width>6cm</Width><Style /></Textbox>";

        private static string Report() => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns}"">
  <Width>18cm</Width>
  <Body><Height>10cm</Height><ReportItems>{Textbox("B", "BODY", "0cm")}</ReportItems></Body>
  <Page><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth>
    <LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin>
    <TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin>
    <PageHeader><Height>1cm</Height><PrintOnFirstPage>true</PrintOnFirstPage>
      <ReportItems>{Textbox("H", "HEAD", "0cm")}</ReportItems></PageHeader>
    <PageFooter><Height>1cm</Height><PrintOnFirstPage>true</PrintOnFirstPage>
      <ReportItems>{Textbox("F", "FOOT", "0cm")}</ReportItems></PageFooter>
  </Page>
  <Language>en-US</Language>
</Report>";

        [Test]
        public async Task AOnePageReport_PrintsItsHeaderAndFooter()
        {
            var report = await new RDLParser(Report()) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            await report.RunGetData(null);
            using var _ = report;
            var pages = await report.BuildPages();
            var texts = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>()
                .OrderBy(t => t.Y).ThenBy(t => t.X)
                .Select(t => t.Text).Where(t => !string.IsNullOrEmpty(t)).ToArray();

            Assert.That(texts, Is.EqualTo(new[] { "HEAD", "BODY", "FOOT" }));
        }

        [Test]
        public async Task AOnePageReport_WithPrintOnFirstPageFalse_PrintsNoHeaderOrFooter()
        {
            string rdl = Report().Replace("<PrintOnFirstPage>true</PrintOnFirstPage>", "<PrintOnFirstPage>false</PrintOnFirstPage>");
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            await report.RunGetData(null);
            using var _ = report;
            var pages = await report.BuildPages();
            var texts = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>()
                .OrderBy(t => t.Y).ThenBy(t => t.X)
                .Select(t => t.Text).Where(t => !string.IsNullOrEmpty(t)).ToArray();

            Assert.That(texts, Is.EqualTo(new[] { "BODY" }));
        }
    }
}
#endif
