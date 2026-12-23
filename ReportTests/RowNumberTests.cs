using System.Data;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// RowNumber is the row's position in its scope, however many times, or how few, an
    /// expression evaluates it. It was a running count of evaluations, so a RowNumber behind
    /// a condition fell behind: in Switch(RowNumber(Nothing) Mod 2 = 0, "even",
    /// RowNumber(Nothing) Mod 2 = 1, "odd") the second is evaluated only where the first is
    /// false, and every fourth row matched neither.
    /// </summary>
    [TestFixture]
    public class RowNumberTests
    {
        private const string Rdl2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";

        private static string Report (string sortDirection, string number = "RowNumber(Nothing)", string parity = null) => $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<Report xmlns=""{Rdl2005}"">
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>DS1</DataSourceName><CommandText>/* Local Query */</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>3in</Height><ReportItems>
    <Table Name=""T""><DataSetName>Data</DataSetName>
      <TableColumns><TableColumn><Width>1in</Width></TableColumn><TableColumn><Width>1in</Width></TableColumn><TableColumn><Width>1in</Width></TableColumn></TableColumns>
      <Details>
        <TableRows><TableRow><Height>0.25in</Height><TableCells>
          <TableCell><ReportItems><Textbox Name=""N""><Value>=Fields!Name.Value</Value></Textbox></ReportItems></TableCell>
          <TableCell><ReportItems><Textbox Name=""R""><Value>={number}</Value></Textbox></ReportItems></TableCell>
          <TableCell><ReportItems><Textbox Name=""P""><Value>={parity ?? @"Switch(RowNumber(Nothing) Mod 2 = 0, ""even"", RowNumber(Nothing) Mod 2 = 1, ""odd"")"}</Value></Textbox></ReportItems></TableCell>
        </TableCells></TableRow></TableRows>
        <Sorting><SortBy><SortExpression>=Fields!Name.Value</SortExpression><Direction>{sortDirection}</Direction></SortBy></Sorting>
      </Details>
    </Table>
  </ReportItems></Body>
  <Width>6in</Width>
</Report>";

        private static Task<string[][]> Rows (string sortDirection) => Render (Report (sortDirection));

        private static async Task<string[][]> Render (string rdl)
        {
            RdlEngineConfig.RdlEngineConfigInit ();
            var parser = new RDLParser (rdl) { SkipDatabaseSchemaValidation = true };
            using var report = await parser.Parse ();
            Assert.That (report.ErrorMaxSeverity, Is.LessThanOrEqualTo (4),
                string.Join (" | ", report.ErrorItems?.Cast<string> () ?? Enumerable.Empty<string> ()));
            var table = new DataTable ();
            table.Columns.Add ("Name", typeof (string));
            foreach (var n in new[] { "c", "a", "f", "b", "e", "d" })
                table.Rows.Add (n);
            await report.DataSets["Data"].SetData (table);
            await report.RunGetData (null);
            using var memory = new MemoryStreamGen ();
            await report.RunRender (memory, OutputPresentationType.HTML);
            return Regex.Matches (memory.GetText (), "<tr[^>]*>(.*?)</tr>", RegexOptions.Singleline)
                .Cast<Match> ()
                .Select (m => Regex.Matches (m.Groups[1].Value, "<t[dh][^>]*>(.*?)</t[dh]>", RegexOptions.Singleline)
                    .Cast<Match> ()
                    .Select (c => Regex.Replace (Regex.Replace (c.Groups[1].Value, "<[^>]+>", " "), @"\s+", " ").Trim ())
                    .ToArray ())
                .Where (r => r.Length == 3)
                .ToArray ();
        }

        [TestCase ("Ascending", new[] { "a", "b", "c", "d", "e", "f" })]
        [TestCase ("Descending", new[] { "f", "e", "d", "c", "b", "a" })]
        public async Task RowNumber_IsTheRowsPosition_InPrintedOrder (string direction, string[] names)
        {
            var rows = await Rows (direction);

            Assert.That (rows.Select (r => r[0]), Is.EqualTo (names));
            Assert.That (rows.Select (r => r[1]), Is.EqualTo (new[] { "1", "2", "3", "4", "5", "6" }));
        }

        [Test]
        public async Task RowNumber_BehindACondition_StillCountsEveryRow ()
        {
            var rows = await Rows ("Ascending");

            Assert.That (rows.Select (r => r[2]), Is.EqualTo (new[] { "odd", "even", "odd", "even", "odd", "even" }));
        }

        // SSRS takes the dataset's name as a scope; in a table over that dataset it means the
        // table's rows (#768). Numbering the dataset's own rows found none of the table's: 0.
        [Test]
        public async Task RowNumber_ScopedToTheDataSet_IsTheRowsPosition ()
        {
            var rows = await Render (Report ("Descending", @"RowNumber(""Data"")",
                @"IIf(RowNumber(""Data"") = CountRows(""Data""), ""last"", ""-"")"));

            Assert.That (rows.Select (r => r[1]), Is.EqualTo (new[] { "1", "2", "3", "4", "5", "6" }));
            Assert.That (rows.Select (r => r[2]), Is.EqualTo (new[] { "-", "-", "-", "-", "-", "last" }));
        }

        [Test]
        public async Task RunningValue_ScopedToTheDataSet_RunsDownTheTable ()
        {
            var rows = await Render (Report ("Descending", @"RunningValue(Fields!Name.Value, Count, ""Data"")",
                @"RunningValue(1, Sum, ""Data"")"));

            Assert.That (rows.Select (r => r[1]), Is.EqualTo (new[] { "1", "2", "3", "4", "5", "6" }));
            Assert.That (rows.Select (r => r[2]), Is.EqualTo (new[] { "1", "2", "3", "4", "5", "6" }));
        }

        // The reported shape: a Tablix, here filtered and grouped. The numbering runs across the
        // groups and counts only the rows the tablix keeps.
        [Test]
        public async Task RowNumber_ScopedToTheDataSet_InAFilteredGroupedTablix_RunsAcrossGroups ()
        {
            const string cell = @"<TablixCell><CellContents><Textbox Name=""{0}""><Paragraphs><Paragraph><TextRuns><TextRun><Value>{1}</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell>";
            var cells = string.Format (cell, "N", "=Fields!Name.Value")
                + string.Format (cell, "R", @"=RowNumber(""Data"")")
                + string.Format (cell, "V", @"=RunningValue(1, Sum, ""Data"")");
            var rows = await Render ($@"<?xml version=""1.0"" encoding=""UTF-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2010/01/reportdefinition"">
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>DS1</DataSourceName><CommandText>/* Local Query */</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field></Fields>
  </DataSet></DataSets>
  <ReportSections><ReportSection><Body><Height>3in</Height><ReportItems>
    <Tablix Name=""T1""><DataSetName>Data</DataSetName>
      <TablixBody>
        <TablixColumns><TablixColumn><Width>1in</Width></TablixColumn><TablixColumn><Width>1in</Width></TablixColumn><TablixColumn><Width>1in</Width></TablixColumn></TablixColumns>
        <TablixRows><TablixRow><Height>0.25in</Height><TablixCells>{cells}</TablixCells></TablixRow></TablixRows>
      </TablixBody>
      <TablixColumnHierarchy><TablixMembers><TablixMember /><TablixMember /><TablixMember /></TablixMembers></TablixColumnHierarchy>
      <TablixRowHierarchy><TablixMembers><TablixMember>
        <Group Name=""G""><GroupExpressions><GroupExpression>=Fields!Name.Value &lt; ""d""</GroupExpression></GroupExpressions></Group>
        <TablixMembers><TablixMember><Group Name=""T1Details"" /></TablixMember></TablixMembers>
      </TablixMember></TablixMembers></TablixRowHierarchy>
      <Filters><Filter><FilterExpression>=Fields!Name.Value</FilterExpression><Operator>NotEqual</Operator><FilterValues><FilterValue>a</FilterValue></FilterValues></Filter></Filters>
    </Tablix>
  </ReportItems></Body><Width>6in</Width><Page /></ReportSection></ReportSections>
</Report>");

            Assert.That (rows.Select (r => r[0]), Is.EquivalentTo (new[] { "b", "c", "d", "e", "f" }));
            Assert.That (rows.Select (r => r[1]), Is.EqualTo (new[] { "1", "2", "3", "4", "5" }));
            Assert.That (rows.Select (r => r[2]), Is.EqualTo (new[] { "1", "2", "3", "4", "5" }));
        }
    }
}
