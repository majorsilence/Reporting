using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// The rows of a footer are kept on a page together: when they do not all fit in what is left
    /// of the page, the footer starts the next one. A table with Custom KeepFooterRowsTogether
    /// false prints each row where it fits, and the first that does not fit starts the next page.
    /// </summary>
    [TestFixture]
    public class TableFooterRowsTogetherTests
    {
        [SetUp]
        public void SetUp() => RdlEngineConfig.RdlEngineConfigInit();

        // Both tables leave the last detail row where it fits, so that only the footer's own rows
        // are in question.
        private const string Together = "<Custom><KeepGroupFootersWithLastRow>false</KeepGroupFootersWithLastRow></Custom>";
        private const string Apart = "<Custom><KeepGroupFootersWithLastRow>false</KeepGroupFootersWithLastRow>"
            + "<KeepFooterRowsTogether>false</KeepFooterRowsTogether></Custom>";

        private static string Row(string name, string text, int height = 60) => $@"<TableRow><Height>{height}pt</Height><TableCells><TableCell><ReportItems>
          <Textbox Name=""{name}""><Value>{text}</Value></Textbox>
        </ReportItems></TableCell></TableCells></TableRow>";

        // A 200pt page with no margins: five 20pt details in one group, whose footer is two 60pt
        // rows. The details leave 100pt: room for one of the footer's rows, not for both.
        private static string Rdl(string tableCustom) => $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>200pt</Width>
  <PageHeight>200pt</PageHeight><PageWidth>300pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
  <DataSources><DataSource Name=""DS""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString/></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>DS</DataSourceName><CommandText>SELECT 1</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field><Field Name=""Dept""><DataField>Dept</DataField></Field></Fields></DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>
    <Table Name=""T"">
      {tableCustom}
      <DataSetName>Data</DataSetName>
      <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>
      <TableGroups><TableGroup>
        <Grouping Name=""G""><GroupExpressions><GroupExpression>=Fields!Dept.Value</GroupExpression></GroupExpressions></Grouping>
        <Footer><TableRows>{Row("GF1", "NOTES")}{Row("GF2", "SLIP")}</TableRows></Footer>
      </TableGroup></TableGroups>
      <Details><TableRows><TableRow><Height>20pt</Height><TableCells>
        <TableCell><ReportItems><Textbox Name=""D""><Value>=Fields!Name.Value</Value></Textbox></ReportItems></TableCell>
      </TableCells></TableRow></TableRows></Details>
    </Table>
  </ReportItems></Body>
</Report>";

        private static async Task<List<List<PageText>>> Printed(string rdl, int rows = 5)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4));
            var dt = new DataTable();
            dt.Columns.Add("Name", typeof(string));
            dt.Columns.Add("Dept", typeof(string));
            for (int i = 0; i < rows; i++) dt.Rows.Add($"A-{i}", "A");
            await report.DataSets["Data"].SetData(dt);
            await report.RunGetData(null);
            using var pages = await report.BuildPages();
            return pages.Cast<Page>().Select(p => p.Cast<PageItem>().OfType<PageText>().ToList()).ToList();
        }

        private static float Top(List<PageText> page, string text) => page.Single(t => t.Text == text).Y;

        [Test]
        public async Task AFooterThatDoesNotFit_StartsTheNextPageWhole()
        {
            var pages = await Printed(Rdl(Together));

            Assert.That(pages, Has.Count.EqualTo(2));
            Assert.That(pages[0].Select(t => t.Text), Does.Not.Contain("NOTES"));
            Assert.That(Top(pages[1], "NOTES"), Is.EqualTo(0f).Within(0.5f));
            Assert.That(Top(pages[1], "SLIP"), Is.EqualTo(60f).Within(0.5f));
        }

        [Test]
        public async Task WithRowsApart_EachFooterRowPrintsWhereItFits()
        {
            var pages = await Printed(Rdl(Apart));

            Assert.That(pages, Has.Count.EqualTo(2));
            Assert.That(Top(pages[0], "NOTES"), Is.EqualTo(100f).Within(0.5f));
            Assert.That(Top(pages[1], "SLIP"), Is.EqualTo(0f).Within(0.5f));
        }

        // The rows of the table's own Footer. A 200pt page with no margins: a 20pt header repeated on
        // each page, a 20pt group header repeated too, and 20pt details.
        private static string TableFooterRdl(string tableCustom, string footerRows) => $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>200pt</Width>
  <PageHeight>200pt</PageHeight><PageWidth>300pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
  <DataSources><DataSource Name=""DS""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString/></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>DS</DataSourceName><CommandText>SELECT 1</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field><Field Name=""Dept""><DataField>Dept</DataField></Field></Fields></DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>
    <Table Name=""T"">
      {tableCustom}
      <DataSetName>Data</DataSetName>
      <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>
      <Header><TableRows>{Row("H", "HEADER", 20)}</TableRows><RepeatOnNewPage>true</RepeatOnNewPage></Header>
      <TableGroups><TableGroup>
        <Grouping Name=""G""><GroupExpressions><GroupExpression>=Fields!Dept.Value</GroupExpression></GroupExpressions></Grouping>
        <Header><TableRows>{Row("GH", "GROUP", 20)}</TableRows><RepeatOnNewPage>true</RepeatOnNewPage></Header>
      </TableGroup></TableGroups>
      <Details><TableRows>{Row("D", "=Fields!Name.Value", 20)}</TableRows></Details>
      <Footer><TableRows>{footerRows}</TableRows></Footer>
    </Table>
  </ReportItems></Body>
</Report>";

        private static string TextOf(List<PageText> page) => string.Join(" ", page.OrderBy(t => t.Y)
            .Where(t => !string.IsNullOrEmpty(t.Text)).Select(t => t.Text));

        [Test]
        public async Task ATableFooterThatDoesNotFit_StartsTheNextPageWhole()
        {
            var pages = await Printed(TableFooterRdl(Together, Row("F1", "TOTAL") + Row("F2", "NOTES")));

            Assert.That(pages.Select(TextOf), Is.EqualTo(new[]
                { "HEADER GROUP A-0 A-1 A-2 A-3 A-4", "HEADER TOTAL NOTES" }));
        }

        [Test]
        public async Task WithRowsApart_EachTableFooterRowPrintsWhereItFits()
        {
            var pages = await Printed(TableFooterRdl(Apart, Row("F1", "TOTAL") + Row("F2", "NOTES")));

            Assert.That(pages.Select(TextOf), Is.EqualTo(new[]
                { "HEADER GROUP A-0 A-1 A-2 A-3 A-4 TOTAL", "HEADER NOTES" }));
            Assert.That(Top(pages[0], "TOTAL"), Is.EqualTo(140f).Within(0.5f));
            Assert.That(Top(pages[1], "NOTES"), Is.EqualTo(20f).Within(0.5f));
        }

        // A total above charts that together are taller than a page: the total stays under the last
        // record.
        [Test]
        public async Task WithRowsApart_ATotalStaysAboveChartsTallerThanAPage()
        {
            var pages = await Printed(TableFooterRdl(Apart,
                Row("F1", "TOTAL", 40) + Row("F2", "CHART", 150) + Row("F3", "PIE", 150)));

            Assert.That(pages.Select(TextOf), Is.EqualTo(new[]
                { "HEADER GROUP A-0 A-1 A-2 A-3 A-4 TOTAL", "HEADER CHART", "HEADER PIE" }));
        }

        // A total, and an empty row below it that does not fit: the page the empty row starts holds
        // the header alone.
        [Test]
        public async Task WithRowsApart_ATotalStaysAboveAnEmptyRowThatDoesNotFit()
        {
            var pages = await Printed(TableFooterRdl(Apart, Row("F1", "TOTAL", 20) + Row("F2", "", 50)));

            Assert.That(pages.Select(TextOf), Is.EqualTo(new[]
                { "HEADER GROUP A-0 A-1 A-2 A-3 A-4 TOTAL", "HEADER" }));
        }

        [Test]
        public async Task WithRowsApart_ATableFooterWhoseFirstRowDoesNotFit_StartsTheNextPage()
        {
            var pages = await Printed(TableFooterRdl(Apart, Row("F1", "TOTAL") + Row("F2", "NOTES")), 6);

            Assert.That(pages.Select(TextOf), Is.EqualTo(new[]
                { "HEADER GROUP A-0 A-1 A-2 A-3 A-4 A-5", "HEADER TOTAL NOTES" }));
        }

        [Test]
        public async Task WithRowsApart_ATableFooterThatFits_IsNotMoved()
        {
            var pages = await Printed(TableFooterRdl(Apart, Row("F1", "TOTAL") + Row("F2", "NOTES")), 2);

            Assert.That(pages.Select(TextOf), Is.EqualTo(new[] { "HEADER GROUP A-0 A-1 TOTAL NOTES" }));
        }

        // A footer taller than a page starts the next page where its rows are kept together, and
        // its rows run on from there.
        [Test]
        public async Task ATableFooterTallerThanAPage_StartsTheNextPage()
        {
            var pages = await Printed(TableFooterRdl(Together,
                Row("F1", "TOTAL", 40) + Row("F2", "NOTES", 100) + Row("F3", "SLIP", 100)));

            Assert.That(pages.Select(TextOf), Is.EqualTo(new[]
                { "HEADER GROUP A-0 A-1 A-2 A-3 A-4", "HEADER TOTAL NOTES", "HEADER SLIP" }));
        }

        // The rows at the foot of every page stay there, and the footer's other rows stop above them.
        [Test]
        public async Task WithRowsApart_RowsAtTheBottomOfThePageStayThere()
        {
            string custom = Apart.Replace("</Custom>", "<FooterRowsAtBottomOfPage>1</FooterRowsAtBottomOfPage></Custom>");
            var pages = await Printed(TableFooterRdl(custom,
                Row("F1", "TOTAL", 20) + Row("F2", "NOTES", 20) + Row("F3", "FOOT", 20)), 6);

            Assert.That(pages.Select(TextOf), Is.EqualTo(new[]
                { "HEADER GROUP A-0 A-1 A-2 A-3 A-4 A-5 TOTAL FOOT", "HEADER NOTES FOOT" }));
            Assert.That(Top(pages[0], "FOOT"), Is.EqualTo(180f).Within(0.5f));
            Assert.That(Top(pages[1], "FOOT"), Is.EqualTo(180f).Within(0.5f));
        }

        // With no rows the header and footer print alone, and the footer's rows break apart too.
        [TestCase(Together, "HEADER", "TOTAL NOTES")]
        [TestCase(Apart, "HEADER TOTAL", "HEADER NOTES")]
        public async Task WithNoRows_TheTableFooterDoesTheSame(string tableCustom, string first, string second)
        {
            var pages = await Printed(TableFooterRdl(tableCustom, Row("F1", "TOTAL", 100) + Row("F2", "NOTES", 100)), 0);

            Assert.That(pages.Select(TextOf), Is.EqualTo(new[] { first, second }));
        }
    }
}
