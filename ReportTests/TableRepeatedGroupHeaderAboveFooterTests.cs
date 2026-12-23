using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A group header with RepeatOnNewPage repeats on every page its group reaches. A table with
    /// Custom RepeatGroupHeaderAboveFooter false leaves it out on a page the group's own footer
    /// starts, and still repeats it where a record does, and the headers of the groups around it.
    /// </summary>
    [TestFixture]
    public class TableRepeatedGroupHeaderAboveFooterTests
    {
        [SetUp]
        public void SetUp() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Custom(bool footerRowsTogether) => "<Custom><KeepGroupFootersWithLastRow>false</KeepGroupFootersWithLastRow>"
            + (footerRowsTogether ? "" : "<KeepFooterRowsTogether>false</KeepFooterRowsTogether>")
            + "<RepeatGroupHeaderAboveFooter>false</RepeatGroupHeaderAboveFooter></Custom>";

        private const string Default = "<Custom><KeepGroupFootersWithLastRow>false</KeepGroupFootersWithLastRow></Custom>";

        private static string Row(string text, int height) => $@"<TableRow><Height>{height}pt</Height><TableCells><TableCell><ReportItems>
          <Textbox Name=""{text}""><Value>{text}</Value></Textbox>
        </ReportItems></TableCell></TableCells></TableRow>";

        private static string Header(string text) =>
            $"<Header><TableRows>{Row(text, 20)}</TableRows><RepeatOnNewPage>true</RepeatOnNewPage></Header>";

        private const string Details = @"<Details><TableRows><TableRow><Height>20pt</Height><TableCells>
        <TableCell><ReportItems><Textbox Name=""D""><Value>=Fields!Name.Value</Value></Textbox></ReportItems></TableCell>
      </TableCells></TableRow></TableRows></Details>";

        // A 200pt page with no margins: 20pt records in a group, itself in one more, each group
        // under a 20pt header that repeats. The inner group's footer is two 60pt rows.
        private static string Rdl(string tableCustom, bool details = true) => $@"<?xml version=""1.0"" encoding=""UTF-8""?>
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
      <TableGroups>
        <TableGroup>
          <Grouping Name=""Outer""><GroupExpressions><GroupExpression>=Fields!Dept.Value</GroupExpression></GroupExpressions></Grouping>
          {Header("OUTER")}
        </TableGroup>
        <TableGroup>
          <Grouping Name=""Inner""><GroupExpressions><GroupExpression>=Fields!Dept.Value</GroupExpression></GroupExpressions></Grouping>
          {Header("INNER")}
          <Footer><TableRows>{Row("NOTES", 60)}{Row("SLIP", 60)}</TableRows></Footer>
        </TableGroup>
      </TableGroups>
      {(details ? Details : "")}
    </Table>
  </ReportItems></Body>
</Report>";

        private static async Task<List<string[]>> Printed(string tableCustom, int records, bool details = true)
        {
            var report = await new RDLParser(Rdl(tableCustom, details)) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4));
            var dt = new DataTable();
            dt.Columns.Add("Name", typeof(string));
            dt.Columns.Add("Dept", typeof(string));
            for (int i = 0; i < records; i++) dt.Rows.Add($"A-{i}", details ? "A" : $"{i}");
            await report.DataSets["Data"].SetData(dt);
            await report.RunGetData(null);
            using var pages = await report.BuildPages();
            return pages.Cast<Page>().Select(p => p.Cast<PageItem>().OfType<PageText>()
                .OrderBy(t => t.Y).Select(t => $"{t.Text}@{t.Y:0}").ToArray()).ToList();
        }

        [Test]
        public async Task ByDefault_TheHeaderRepeatsAboveItsGroupsFooter()
        {
            var pages = await Printed(Default, 5);

            Assert.That(pages, Has.Count.EqualTo(2));
            Assert.That(pages[1], Is.EqualTo(new[] { "OUTER@0", "INNER@20", "NOTES@40", "SLIP@100" }));
        }

        [Test]
        public async Task WithFalse_APageTheFooterStartsHasOnlyTheOuterHeader()
        {
            var pages = await Printed(Custom(footerRowsTogether: true), 5);

            Assert.That(pages, Has.Count.EqualTo(2));
            Assert.That(pages[1], Is.EqualTo(new[] { "OUTER@0", "NOTES@20", "SLIP@80" }));
        }

        [Test]
        public async Task WithFalse_APageARowOfTheFooterStartsHasOnlyTheOuterHeader()
        {
            var pages = await Printed(Custom(footerRowsTogether: false), 5);

            Assert.That(pages, Has.Count.EqualTo(2));
            Assert.That(pages[0], Does.Contain("NOTES@140"));
            Assert.That(pages[1], Is.EqualTo(new[] { "OUTER@0", "SLIP@20" }));
        }

        [Test]
        public async Task WithFalse_TheHeaderStillRepeatsAboveARecord()
        {
            var pages = await Printed(Custom(footerRowsTogether: true), 9);

            Assert.That(pages, Has.Count.EqualTo(2));
            Assert.That(pages[1], Is.EqualTo(new[] { "OUTER@0", "INNER@20", "A-8@40", "NOTES@60", "SLIP@120" }));
        }

        [Test]
        public async Task WithFalse_InATableWithNoDetails_TheFooterAlsoStartsAPageWithoutIt()
        {
            // Two groups of 160pt: the second one's headers fit under the first, its footer does not.
            var pages = await Printed(Custom(footerRowsTogether: true), 2, details: false);

            Assert.That(pages, Has.Count.EqualTo(2));
            Assert.That(pages[0], Is.EqualTo(new[] { "OUTER@0", "INNER@20", "NOTES@40", "SLIP@100", "OUTER@160", "INNER@180" }));
            Assert.That(pages[1], Is.EqualTo(new[] { "OUTER@0", "NOTES@20", "SLIP@80" }));
        }
    }
}
