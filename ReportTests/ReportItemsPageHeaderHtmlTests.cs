#if NET8_0_OR_GREATER
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using ReportTests.Utils;

namespace ReportTests
{
    /// <summary>
    /// A page header or footer that names a ReportItems! textbox works in a renderer that does not
    /// page the report (HTML, Excel, CSV, RTF, DOCX): there is no current page, so the textbox's
    /// own value is used.
    /// </summary>
    [TestFixture]
    public class ReportItemsPageHeaderHtmlTests
    {
        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private const string Rdl = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2010/01/reportdefinition"">
  <ReportSections><ReportSection><Body><ReportItems>
    <Textbox Name=""Title""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>Report Title</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Top>2cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>6cm</Width><Style /></Textbox>
  </ReportItems><Height>10cm</Height></Body><Width>18cm</Width>
  <Page><PageHeader><Height>1cm</Height><PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage><ReportItems>
    <Textbox Name=""H""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>=&quot;HEADER:&quot; &amp; ReportItems!Title.Value</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>10cm</Width><Style /></Textbox>
  </ReportItems></PageHeader><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth><LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin><TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin></Page></ReportSection></ReportSections>
  <Language>en-US</Language>
</Report>";

        [Test]
        public async Task ReportItemsInAHeader_IsEvaluatedInHtmlOutput()
        {
            using var report = await new RDLParser(Rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            report.ErrorReset();
            await report.RunGetData(null);
            using var ms = new MemoryStreamGen();
            await report.RunRender(ms, OutputPresentationType.HTML);

            Assert.That(ms.GetText(), Does.Contain("HEADER:Report Title"));
        }

        [Test]
        public async Task ReportItemsInAHeader_IsEvaluatedInHtmlOutput_AfterBuildPages()
        {
            using var report = await new RDLParser(Rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            report.ErrorReset();
            await report.RunGetData(null);
            await report.BuildPages();
            using var ms = new MemoryStreamGen();
            await report.RunRender(ms, OutputPresentationType.HTML);

            Assert.That(ms.GetText(), Does.Contain("HEADER:Report Title"));
        }
    }
}
#endif
