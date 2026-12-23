using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// The rows of a group's header are kept on a page together: when they do not all fit in what
    /// is left of the page, the header starts the next one. A table with Custom
    /// KeepGroupHeaderRowsTogether false prints each row where it fits, and the first that does
    /// not fit starts the next page.
    /// </summary>
    [TestFixture]
    public class TableGroupHeaderRowsTogetherTests
    {
        [SetUp]
        public void SetUp() => RdlEngineConfig.RdlEngineConfigInit();

        private const string Apart = "<Custom><KeepGroupHeaderRowsTogether>false</KeepGroupHeaderRowsTogether></Custom>";

        private static string Row(string name, string label) => $@"<TableRow><Height>60pt</Height><TableCells><TableCell><ReportItems>
          <Textbox Name=""{name}""><Value>=""{label}-"" &amp; Fields!Dept.Value</Value></Textbox>
        </ReportItems></TableCell></TableCells></TableRow>";

        // A 200pt page with no margins: two groups of one 20pt detail each, under a header of two
        // 60pt rows. The first group takes 140pt: room for the second group's first header row,
        // not for both.
        private static string Rdl(string tableCustom, string moreHeaderRows = "") => $@"<?xml version=""1.0"" encoding=""UTF-8""?>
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
        <Header><TableRows>{Row("GH1", "STUB")}{Row("GH2", "BODY")}{moreHeaderRows}</TableRows></Header>
      </TableGroup></TableGroups>
      <Details><TableRows><TableRow><Height>20pt</Height><TableCells>
        <TableCell><ReportItems><Textbox Name=""D""><Value>=Fields!Name.Value</Value></Textbox></ReportItems></TableCell>
      </TableCells></TableRow></TableRows></Details>
    </Table>
  </ReportItems></Body>
</Report>";

        private static async Task<List<List<PageText>>> Printed(string rdl)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4));
            var dt = new DataTable();
            dt.Columns.Add("Name", typeof(string));
            dt.Columns.Add("Dept", typeof(string));
            dt.Rows.Add("A-0", "A");
            dt.Rows.Add("B-0", "B");
            await report.DataSets["Data"].SetData(dt);
            await report.RunGetData(null);
            using var pages = await report.BuildPages();
            return pages.Cast<Page>().Select(p => p.Cast<PageItem>().OfType<PageText>().ToList()).ToList();
        }

        private static float Top(List<PageText> page, string text) => page.Single(t => t.Text == text).Y;

        [Test]
        public async Task AHeaderThatDoesNotFit_StartsTheNextPageWhole()
        {
            var pages = await Printed(Rdl(""));

            Assert.That(pages, Has.Count.EqualTo(2));
            Assert.That(pages[0].Select(t => t.Text), Does.Not.Contain("STUB-B"));
            Assert.That(Top(pages[1], "STUB-B"), Is.EqualTo(0f).Within(0.5f));
            Assert.That(Top(pages[1], "BODY-B"), Is.EqualTo(60f).Within(0.5f));
        }

        [Test]
        public async Task WithRowsApart_EachHeaderRowPrintsWhereItFits()
        {
            var pages = await Printed(Rdl(Apart));

            Assert.That(pages, Has.Count.EqualTo(2));
            Assert.That(Top(pages[0], "STUB-B"), Is.EqualTo(140f).Within(0.5f));
            Assert.That(Top(pages[1], "BODY-B"), Is.EqualTo(0f).Within(0.5f));
            Assert.That(Top(pages[1], "B-0"), Is.EqualTo(60f).Within(0.5f));
        }

        // Four 60pt rows on a 200pt page: the header starts on a page with nothing on it, the
        // report's first or one it has just moved to, and its fourth row does not fit there.
        [Test]
        public async Task WithRowsApart_AHeaderLongerThanAPageGoesOnToTheNext()
        {
            var pages = await Printed(Rdl(Apart, Row("GH3", "NOTE") + Row("GH4", "TOTAL")));

            Assert.That(Top(pages[0], "STUB-A"), Is.EqualTo(0f).Within(0.5f));
            Assert.That(Top(pages[0], "NOTE-A"), Is.EqualTo(120f).Within(0.5f));
            Assert.That(pages[0].Select(t => t.Text), Does.Not.Contain("TOTAL-A"));
            Assert.That(Top(pages[1], "TOTAL-A"), Is.EqualTo(0f).Within(0.5f));
            Assert.That(Top(pages[1], "A-0"), Is.EqualTo(60f).Within(0.5f));
        }
    }
}
