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
    /// Page-header and page-footer aggregates over ReportItems! see every instance of the item on
    /// the page: First, Last and Sum are evaluated once per row of the page, not always against
    /// the first row.
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class ReportItemsPageHeaderAggregateTests
    {
        private const string Ns = "http://schemas.microsoft.com/sqlserver/reporting/2010/01/reportdefinition";
        private readonly bool _native;
        public ReportItemsPageHeaderAggregateTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string HeaderBox(string name, string expression, string left, string top = "0cm") =>
            $@"<Textbox Name=""{name}""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{expression}</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Top>{top}</Top><Left>{left}</Left><Height>0.6cm</Height><Width>5cm</Width><Style /></Textbox>";

        private static string Rdl(bool standalone = false)
        {
            string title = standalone ? @"<Textbox Name=""Title""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>TITLE</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>5cm</Width><Style /></Textbox>" : "";
            string extraHeader = standalone ? HeaderBox("HMix", "=&quot;M:&quot; &amp; ReportItems!Title.Value &amp; &quot;/&quot; &amp; First(ReportItems!N.Value)", "0cm", "1cm") + HeaderBox("HSum2", "=&quot;S2:&quot; &amp; Sum(ReportItems!Amt.Value)", "5cm", "1cm") : "";
            string headerHeight = "3cm";
            string tablixTop = standalone ? "2cm" : "0cm";
            return $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns}"">
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>DS1</DataSourceName><CommandText>/* Local Query */</CommandText></Query><Fields>
    <Field Name=""Name""><DataField>Name</DataField><TypeName>System.String</TypeName></Field>
    <Field Name=""Amount""><DataField>Amount</DataField><TypeName>System.Decimal</TypeName></Field>
  </Fields></DataSet></DataSets>
  <ReportSections><ReportSection><Body><ReportItems>
    {title}
    <Tablix Name=""T""><TablixBody><TablixColumns><TablixColumn><Width>5cm</Width></TablixColumn><TablixColumn><Width>5cm</Width></TablixColumn></TablixColumns>
      <TablixRows><TablixRow><Height>1cm</Height><TablixCells>
        <TablixCell><CellContents><Textbox Name=""N""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>=Fields!Name.Value</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Style /></Textbox></CellContents></TablixCell>
        <TablixCell><CellContents><Textbox Name=""Amt""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>=Fields!Amount.Value</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Style /></Textbox></CellContents></TablixCell>
      </TablixCells></TablixRow></TablixRows>
    </TablixBody>
    <TablixColumnHierarchy><TablixMembers><TablixMember /><TablixMember /></TablixMembers></TablixColumnHierarchy>
    <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""D"" /></TablixMember></TablixMembers></TablixRowHierarchy>
    <DataSetName>Data</DataSetName><Top>{tablixTop}</Top><Left>0cm</Left><Height>3cm</Height><Width>10cm</Width></Tablix>
  </ReportItems><Height>10cm</Height></Body><Width>18cm</Width>
  <Page><PageHeader><Height>{headerHeight}</Height><PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage><ReportItems>
    {HeaderBox("HFirst", "=&quot;F:&quot; &amp; First(ReportItems!N.Value)", "0cm")}
    {HeaderBox("HLast", "=&quot;L:&quot; &amp; Last(ReportItems!N.Value)", "5cm")}
    {HeaderBox("HSum", "=&quot;S:&quot; &amp; Sum(ReportItems!Amt.Value)", "10cm")}
    {HeaderBox("HCombine", "=&quot;C:&quot; &amp; Last(ReportItems!N.Value) &amp; &quot;/&quot; &amp; First(ReportItems!Amt.Value)", "10cm", "1cm")}
    {HeaderBox("HBoth", "=&quot;B:&quot; &amp; Sum(ReportItems!Amt.Value) &amp; &quot;/&quot; &amp; Count(ReportItems!N.Value)", "0cm", "2cm")}
    {extraHeader}
  </ReportItems></PageHeader>
  <PageFooter><Height>1cm</Height><PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage><ReportItems>
    {HeaderBox("FSum", "=&quot;FS:&quot; &amp; Sum(ReportItems!Amt.Value)", "0cm")}
  </ReportItems></PageFooter>
  <PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth><LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin><TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin></Page></ReportSection></ReportSections>
  <Language>en-US</Language>
</Report>";
        }

        [Test]
        public async Task PageHeaderAndFooterAggregates_SeeEveryRowOnThePage()
        {
            using var report = await new RDLParser(Rdl()) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            report.ErrorReset();
            var data = new DataTable();
            data.Columns.Add("Name", typeof(string));
            data.Columns.Add("Amount", typeof(decimal));
            data.Rows.Add("a", 1m);
            data.Rows.Add("b", 2m);
            data.Rows.Add("c", 3m);
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var texts = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>().OfType<PageText>())
                .Where(t => !string.IsNullOrEmpty(t.Text)).Select(t => t.Text).ToList();

            Assert.That(texts, Does.Contain("F:a"));
            Assert.That(texts, Does.Contain("L:c"));
            Assert.That(texts, Does.Contain("S:6"));
            Assert.That(texts, Does.Contain("C:c/1"));
            Assert.That(texts, Does.Contain("B:6/3"));
            Assert.That(texts, Does.Contain("FS:6"));
        }

        [Test]
        public async Task StandaloneTitleBeforeTable_DoesNotHideTableOrAggregateValues()
        {
            using var report = await new RDLParser(Rdl(standalone: true)) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            report.ErrorReset();
            var data = new DataTable();
            data.Columns.Add("Name", typeof(string));
            data.Columns.Add("Amount", typeof(decimal));
            data.Rows.Add("a", 1m);
            data.Rows.Add("b", 2m);
            data.Rows.Add("c", 3m);
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var texts = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>().OfType<PageText>())
                .Where(t => !string.IsNullOrEmpty(t.Text)).Select(t => t.Text).ToList();

            Assert.That(texts, Does.Contain("M:TITLE/a"));
            Assert.That(texts, Does.Contain("S2:6"));
        }
    }
}
#endif
