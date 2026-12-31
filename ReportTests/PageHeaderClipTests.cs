#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A page header and footer have a fixed height. An item pushed below that height is not
    /// printed; a header with no limit printed it over the body or off the page (ENG-25).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class PageHeaderClipTests
    {
        private const string Ns = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";
        private readonly bool _native;

        public PageHeaderClipTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Textbox(string name, string value, string top, string height, bool grow = false) => $@"
          <Textbox Name=""{name}""><CanGrow>{(grow ? "true" : "false")}</CanGrow>
            <Paragraphs><Paragraph><TextRuns><TextRun><Value>{value}</Value></TextRun></TextRuns></Paragraph></Paragraphs>
            <Top>{top}</Top><Left>0cm</Left><Height>{height}</Height><Width>6cm</Width><Style /></Textbox>";

        private const string Grown = "G1&#10;G2&#10;G3&#10;G4&#10;G5&#10;G6";

        private static string Report(string header, string footer) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns}"">
  <Width>18cm</Width>
  <Body><Height>10cm</Height><ReportItems>{Textbox("B", "BODY", "0cm", "0.6cm")}</ReportItems></Body>
  <Page><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth>
    <LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin>
    <TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin>
    {header}{footer}
  </Page>
  <Language>en-US</Language>
</Report>";

        private static string Header() => $@"<PageHeader><Height>2cm</Height>
          <PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage>
          <ReportItems>
            {Textbox("H", Grown, "0cm", "0.5cm", grow: true)}
            {Textbox("L", "PUSHED", "0.8cm", "0.6cm")}
          </ReportItems></PageHeader>";

        private static string Footer() => $@"<PageFooter><Height>1cm</Height>
          <PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage>
          <ReportItems>
            {Textbox("F", Grown, "0cm", "0.2cm", grow: true)}
            {Textbox("LF", "PUSHEDF", "0.4cm", "0.6cm")}
          </ReportItems></PageFooter>";

        private async Task<string[]> Texts(string rdl)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            await report.RunGetData(null);
            using var _ = report;
            var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>()
                .Select(t => t.Text).Where(t => !string.IsNullOrEmpty(t)).ToArray();
        }

        [Test]
        public async Task AHeaderItemPushedBelowTheHeader_IsNotPrinted()
        {
            var texts = await Texts(Report(Header(), ""));

            Assert.That(texts, Has.Some.Contains("BODY"));
            Assert.That(texts.Any(t => t.Contains("G1")), Is.True);
            Assert.That(texts.Any(t => t.Contains("PUSHED")), Is.False);
        }

        [Test]
        public async Task AHeaderSeparatorOnTheHeaderBottom_IsKept()
        {
            string header = @"<PageHeader><Height>2cm</Height>
          <PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage>
          <ReportItems>
            <Line Name=""Sep""><Top>2cm</Top><Left>0cm</Left><Width>6cm</Width><Height>0cm</Height><Style /></Line>
          </ReportItems></PageHeader>";
            using var report = await new RDLParser(Report(header, "")) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            await report.RunGetData(null);
            var pages = await report.BuildPages();

            Assert.That(pages[0].Cast<PageItem>().OfType<PageLine>().Count(), Is.EqualTo(1));
        }

        [Test]
        public async Task AFooterItemPushedBelowTheFooter_IsNotPrinted()
        {
            var texts = await Texts(Report("", Footer()));

            Assert.That(texts, Has.Some.Contains("BODY"));
            Assert.That(texts.Any(t => t.Contains("G1")), Is.True);
            Assert.That(texts.Any(t => t.Contains("PUSHEDF")), Is.False);
        }
    }
}
#endif
