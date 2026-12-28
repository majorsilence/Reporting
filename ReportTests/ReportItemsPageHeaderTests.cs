#if NET8_0_OR_GREATER
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A page header that names a textbox in the body prints the value of that textbox's
    /// instance on the page being printed: nothing on a page it is not on, and the value on
    /// the page it is on. A hidden textbox still counts as being on its page.
    /// </summary>
    [TestFixture(false)]
    [TestFixture(true)]
    public class ReportItemsPageHeaderTests
    {
        private readonly bool _native;
        public ReportItemsPageHeaderTests(bool native) { _native = native; }

        private sealed record Item(int Page, string Text);

        private static string Rdl(bool hidden)
        {
            string header = hidden ? "=ReportItems!B.Value" : "=&quot;H: &quot; &amp; ReportItems!B.Value";
            return $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2010/01/reportdefinition"">
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>DS1</DataSourceName><CommandText>/* Local Query */</CommandText></Query><Fields>
    <Field Name=""Name""><DataField>Name</DataField></Field>
  </Fields></DataSet></DataSets>
  <ReportSections><ReportSection><Body><ReportItems>
    <Textbox Name=""A""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>ONE</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>6cm</Width><Style /></Textbox>
    <Textbox Name=""B""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>TWO</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Top>30cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>6cm</Width>{(hidden ? "<Visibility><Hidden>true</Hidden></Visibility>" : "")}<Style /></Textbox>
    <Textbox Name=""C""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>THREE</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Top>31cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>6cm</Width><Style /></Textbox>
  </ReportItems><Height>33cm</Height></Body><Width>18cm</Width>
  <Page><PageHeader><Height>1cm</Height><PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage><ReportItems>
    <Textbox Name=""H""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{header}</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>6cm</Width><Style /></Textbox>
  </ReportItems></PageHeader><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth><LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin><TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin></Page></ReportSection></ReportSections>
  <Language>en-US</Language>
</Report>";
        }

        private async Task<List<Item>> Print(bool hidden)
        {
            RdlEngineConfig.RdlEngineConfigInit();
            using var report = await new RDLParser(Rdl(hidden)) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            report.ErrorReset();
            var data = new DataTable();
            data.Columns.Add("Name", typeof(string));
            data.Rows.Add("a");
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>().OfType<PageText>()
                .Where(t => !string.IsNullOrEmpty(t.Text))
                .Select(t => new Item(p.PageNumber, t.Text))).ToList();
        }

        [Test]
        public async Task AReportItemInAHeader_IsTheOneOnThatPage()
        {
            var items = await Print(hidden: false);

            Assert.That(items.Where(i => i.Text == "H: TWO").Select(i => i.Page), Is.EqualTo(new[] { 2 }), string.Join(", ", items));
        }

        [Test]
        public async Task AHiddenReportItemInAHeader_CountsAsOnItsPage()
        {
            var items = await Print(hidden: true);

            Assert.That(items.Where(i => i.Text == "TWO").Select(i => i.Page), Is.EqualTo(new[] { 2 }), string.Join(", ", items));
        }
    }
}
#endif
