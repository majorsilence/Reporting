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

        private static async Task<Report> Load (string rdl)
        {
            RdlEngineConfig.RdlEngineConfigInit ();
            var parser = new RDLParser (rdl) { SkipDatabaseSchemaValidation = true };
            var report = await parser.Parse ();
            Assert.That (report.ErrorMaxSeverity, Is.LessThanOrEqualTo (4),
                string.Join (" | ", report.ErrorItems?.Cast<string> () ?? Enumerable.Empty<string> ()));
            var table = new DataTable ();
            table.Columns.Add ("Name", typeof (string));
            foreach (var n in new[] { "c", "a", "f", "b", "e", "d" })
                table.Rows.Add (n);
            await report.DataSets["Data"].SetData (table);
            await report.RunGetData (null);
            return report;
        }

        private static async Task<string[][]> Render (string rdl)
        {
            using var report = await Load (rdl);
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

        private const string Filter = @"<Filters><Filter><FilterExpression>=Fields!Name.Value</FilterExpression><Operator>NotEqual</Operator><FilterValues><FilterValue>a</FilterValue></FilterValues></Filter></Filters>";

        private static string Cell (string name, string value, string weight = "Normal") =>
            $@"<TablixCell><CellContents><Textbox Name=""{name}""><Paragraphs><Paragraph><TextRuns><TextRun><Value>{value}</Value><Style><FontWeight>{weight}</FontWeight></Style></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell>";

        // A tablix T1 of three cells over the dataset Data, its rows grouped in two.
        private static string Tablix (string filters, params string[] cells) => SortedTablix (filters, "", cells);

        private static string SortedTablix (string filters, string groupSort, params string[] cells) => $@"<?xml version=""1.0"" encoding=""UTF-8""?>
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
        <TablixRows><TablixRow><Height>0.25in</Height><TablixCells>{string.Concat (cells)}</TablixCells></TablixRow></TablixRows>
      </TablixBody>
      <TablixColumnHierarchy><TablixMembers><TablixMember /><TablixMember /><TablixMember /></TablixMembers></TablixColumnHierarchy>
      <TablixRowHierarchy><TablixMembers><TablixMember>
        <Group Name=""G""><GroupExpressions><GroupExpression>=Fields!Name.Value &lt; ""d""</GroupExpression></GroupExpressions></Group>{groupSort}
        <TablixMembers><TablixMember><Group Name=""T1Details"" /></TablixMember></TablixMembers>
      </TablixMember></TablixMembers></TablixRowHierarchy>
      {filters}
    </Tablix>
  </ReportItems></Body><Width>6in</Width><Page /></ReportSection></ReportSections>
</Report>";

        // The reported shape: a Tablix, here filtered and grouped. The numbering runs across the
        // groups and counts only the rows the tablix keeps.
        [Test]
        public async Task RowNumber_ScopedToTheDataSet_InAFilteredGroupedTablix_RunsAcrossGroups ()
        {
            var rows = await Render (Tablix (Filter, Cell ("N", "=Fields!Name.Value"),
                Cell ("R", @"=RowNumber(""Data"")"), Cell ("V", @"=RunningValue(1, Sum, ""Data"")")));

            Assert.That (rows.Select (r => r[0]), Is.EquivalentTo (new[] { "b", "c", "d", "e", "f" }));
            Assert.That (rows.Select (r => r[1]), Is.EqualTo (new[] { "1", "2", "3", "4", "5" }));
            Assert.That (rows.Select (r => r[2]), Is.EqualTo (new[] { "1", "2", "3", "4", "5" }));
        }

        // The dataset's count is of all its rows, the tablix's of those its filter keeps: the
        // last row's number is the tablix's count.
        [Test]
        public async Task CountRows_InAFilteredTablix_CountsTheDataSetOrTheTablix_ByItsScope ()
        {
            var rows = await Render (Tablix (Filter, Cell ("N", "=Fields!Name.Value"),
                Cell ("D", @"=CountRows(""Data"")"), Cell ("T", @"=CountRows(""T1"")")));

            Assert.That (rows.Select (r => r[1]), Is.EqualTo (Enumerable.Repeat ("6", 5)));
            Assert.That (rows.Select (r => r[2]), Is.EqualTo (Enumerable.Repeat ("5", 5)));
        }

        // The report's own use: the last row bold. Filtered, only the tablix's count finds it.
        [TestCase ("Data", false, "6")]
        [TestCase ("T1", false, "6")]
        [TestCase ("T1", true, "5")]
        [TestCase ("Data", true, null)]
        public async Task RowNumberEqualToCountRows_BoldsTheLastRow (string countScope, bool filtered, string bold)
        {
            var weight = $@"=IIF(RowNumber(""Data"") = CountRows(""{countScope}""), ""Bold"", ""Normal"")";
            using var report = await Load (Tablix (filtered ? Filter : "", Cell ("N", "x"),
                Cell ("R", @"=RowNumber(""Data"")", weight), Cell ("V", "y")));

            var pages = await report.BuildPages ();
            var numbers = pages.Cast<Page> ().SelectMany (p => p.Cast<PageItem> ()).OfType<PageText> ()
                .Where (t => t.Text != "x" && t.Text != "y").ToArray ();

            Assert.That (numbers.Select (t => t.Text),
                Is.EqualTo (Enumerable.Range (1, filtered ? 5 : 6).Select (n => n.ToString ())));
            Assert.That (numbers.Where (t => t.SI.FontWeight == FontWeightEnum.Bold).Select (t => t.Text),
                Is.EqualTo (bold == null ? new string[0] : new[] { bold }));
        }

        // Groups sorted by an aggregate are put in order as groups, after their rows are sorted;
        // the numbering has to follow the order they print in, whichever way the scope is named.
        [TestCase ("Ascending", "Data", "cabfed")]
        [TestCase ("Descending", "Data", "fedcab")]
        [TestCase ("Ascending", "T1", "cabfed")]
        [TestCase ("Descending", "T1", "fedcab")]
        public async Task GroupsSortedByAnAggregate_AreNumberedInPrintedOrder (string direction, string scope, string names)
        {
            var sort = $@"<SortExpressions><SortExpression><Value>=Max(Fields!Name.Value)</Value><Direction>{direction}</Direction></SortExpression></SortExpressions>";
            var rows = await Render (SortedTablix ("", sort, Cell ("N", "=Fields!Name.Value"),
                Cell ("R", $@"=RowNumber(""{scope}"")"), Cell ("V", $@"=RunningValue(1, Sum, ""{scope}"")")));

            Assert.That (string.Concat (rows.Select (r => r[0])), Is.EqualTo (names));
            Assert.That (rows.Select (r => r[1]), Is.EqualTo (new[] { "1", "2", "3", "4", "5", "6" }));
            Assert.That (rows.Select (r => r[2]), Is.EqualTo (new[] { "1", "2", "3", "4", "5", "6" }));
        }

        // An expression inside an HTML textbox's text is parsed as the row prints.
        [Test]
        public async Task RowNumber_ScopedToTheDataSet_InAnHtmlExpression_IsTheRowsPosition ()
        {
            var rdl = Report ("Descending", @"""&lt;expr&gt;=RowNumber(""""Data"""")&lt;/expr&gt;""")
                .Replace (@"</Value></Textbox></ReportItems></TableCell>
          <TableCell><ReportItems><Textbox Name=""P"">", @"</Value><Style><Format>html</Format></Style></Textbox></ReportItems></TableCell>
          <TableCell><ReportItems><Textbox Name=""P"">");
            Assert.That (rdl, Does.Contain ("<Format>html</Format>"));

            var rows = await Render (rdl);

            Assert.That (rows.Select (r => r[1]), Is.EqualTo (new[] { "1", "2", "3", "4", "5", "6" }));
        }
    }
}
