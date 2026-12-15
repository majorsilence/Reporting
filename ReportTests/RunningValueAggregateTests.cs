#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// RunningValue(expr, Aggregate, scope) is the values of expr in the scope from its first row
    /// up to the current one, in order, as Aggregate gives all of them: Join turns it into a
    /// list that grows down the rows.
    /// </summary>
    [TestFixture]
    public class RunningValueAggregateTests
    {
        private static string Rdl(string detail, string footer) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>400pt</Width>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      <Field Name=""K""><DataField>K</DataField></Field>
      <Field Name=""C""><DataField>C</DataField></Field>
      <Field Name=""SoFar""><Value>=Join(RunningValue(Fields!C.Value, Aggregate, ""G""), ""-"")</Value></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>300pt</Height><ReportItems>
    <Table Name=""T"">
      <DataSetName>Data</DataSetName>
      <TableColumns><TableColumn><Width>300pt</Width></TableColumn></TableColumns>
      <TableGroups><TableGroup>
        <Grouping Name=""G""><GroupExpressions><GroupExpression>=Fields!K.Value</GroupExpression></GroupExpressions></Grouping>
        <Footer><TableRows><TableRow><Height>14pt</Height><TableCells><TableCell><ReportItems>
          <Textbox Name=""Foot""><Value>={footer}</Value></Textbox>
        </ReportItems></TableCell></TableCells></TableRow></TableRows></Footer>
      </TableGroup></TableGroups>
      <Details><TableRows><TableRow><Height>14pt</Height><TableCells><TableCell><ReportItems>
        <Textbox Name=""Line""><Value>={detail}</Value></Textbox>
      </ReportItems></TableCell></TableCells></TableRow></TableRows></Details>
    </Table>
  </ReportItems></Body>
  <PageHeight>800pt</PageHeight><PageWidth>500pt</PageWidth>
</Report>";

        private static async Task<string[]> Lines(string detail, string footer)
        {
            RdlEngineConfig.RdlEngineConfigInit();
            using var report = await new RDLParser(Rdl(detail, footer)) { SkipDatabaseSchemaValidation = true }.Parse();
            var table = new DataTable();
            table.Columns.Add("K", typeof(string));
            table.Columns.Add("C", typeof(string));
            foreach (var (k, c) in new[] { ("a", "x"), ("a", "y"), ("a", "x"), ("b", "x"), ("b", "z"), ("c", null), ("c", "y") })
                table.Rows.Add(k, c);
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>()
                .OrderBy(t => t.Y).Select(t => t.Text).ToArray();
        }

        [Test]
        public async Task InADetailRow_OverTheWholeReport_ItListsEveryValueSoFar()
        {
            var lines = await Lines("Join(RunningValue(Fields!C.Value, Aggregate, Nothing), \"-\")", "\"F\"");
            Assert.That(lines, Is.EqualTo(new[] { "x", "x-y", "x-y-x", "F", "x-y-x-x", "x-y-x-x-z", "F",
                "x-y-x-x-z-", "x-y-x-x-z--y", "F" }));
        }

        [Test]
        public async Task InADetailRow_WithinTheGroup_ItStartsAgainEachGroup()
        {
            var lines = await Lines("Join(RunningValue(Fields!C.Value, Aggregate, \"G\"), \"-\")", "\"F\"");
            Assert.That(lines, Is.EqualTo(new[] { "x", "x-y", "x-y-x", "F", "x", "x-z", "F", "", "-y", "F" }));
        }

        // A footer reads the group's last row: the whole group's list, the same as Aggregate's,
        // after the details have read every row before it.
        [Test]
        public async Task InAGroupFooter_WithinTheGroup_ItIsTheWholeGroupsList()
        {
            var lines = await Lines("Join(RunningValue(Fields!C.Value, Aggregate, \"G\"), \"-\")",
                "Join(RunningValue(Fields!C.Value, Aggregate, \"G\"), \"-\") &amp; \"/\" &amp; Join(Aggregate(Fields!C.Value, \"G\"), \"-\")");
            Assert.That(lines, Is.EqualTo(new[] { "x", "x-y", "x-y-x", "x-y-x/x-y-x", "x", "x-z", "x-z/x-z", "", "-y", "-y/-y" }));
        }

        [Test]
        public async Task InACalculatedField_ItIsTheListUpToThatRow()
        {
            var lines = await Lines("Fields!SoFar.Value", "\"F\"");
            Assert.That(lines, Is.EqualTo(new[] { "x", "x-y", "x-y-x", "F", "x", "x-z", "F", "", "-y", "F" }));
        }

        // The value is a string where a string is wanted, so it can be added to one.
        [Test]
        public async Task AddedToAString_ItIsTheValuesRunTogether()
        {
            var lines = await Lines("\"[\" + RunningValue(Fields!C.Value, Aggregate, \"G\") + \"]\"", "\"F\"");
            Assert.That(lines, Is.EqualTo(new[] { "[x]", "[xy]", "[xyx]", "F", "[x]", "[xz]", "F", "[]", "[y]", "F" }));
        }
    }
}
#endif
