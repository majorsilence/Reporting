#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// The groups of a pivot that have no sort print in the order of their values, as a table's do:
    /// 1, 2, 9, 10 and not 1, 10, 2, 9. For the row groups and the column groups of a 2005 Matrix and of a
    /// 2008 Tablix, both where the engine runs the Tablix itself and where it is rewritten into a Matrix.
    /// </summary>
    [TestFixture(Pivot.Matrix)]
    [TestFixture(Pivot.NativeTablix)]
    [TestFixture(Pivot.RewrittenTablix)]
    public class PivotGroupOrderTests
    {
        public enum Pivot { Matrix, NativeTablix, RewrittenTablix }
        public enum Axis { Rows, Columns }

        private readonly Pivot _pivot;

        public PivotGroupOrderTests(Pivot pivot) => _pivot = pivot;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        #region RDL

        internal static string Report(string year, string typeA, string typeB, string item) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/{year}/01/reportdefinition"">
  <Width>1000pt</Width>
  <PageHeight>1000pt</PageHeight><PageWidth>1000pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      <Field Name=""A""><DataField>A</DataField><TypeName>{typeA}</TypeName></Field>
      <Field Name=""B""><DataField>B</DataField><TypeName>{typeB}</TypeName></Field>
      <Field Name=""Id""><DataField>Id</DataField><TypeName>String</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>{item}</ReportItems></Body>
</Report>";

        internal static string Text(string name, string value) => $@"<Textbox Name=""{name}""><Value>{value}</Value></Textbox>";

        private static string Group(string element, string name, string[] by) =>
            $@"<{element} Name=""{name}""><GroupExpressions>{string.Concat(by.Select(e => $"<GroupExpression>{e}</GroupExpression>"))}</GroupExpressions></{element}>";

        // Each group is labelled with its first record's Id; the cells and the other axis are labelled "-".
        internal static string Matrix(Axis axis, string sort, params string[][] groups)
        {
            string Groupings(Axis a, string grouping, string dynamic, string size)
            {
                string[][] on = a == axis ? groups : new[] { new[] { "=1" } };
                return $"<{grouping}s>" + string.Concat(on.Select((by, i) =>
                    $@"<{grouping}><{size}>40pt</{size}><{dynamic}>{Group("Grouping", $"{a}{i}", by)}
                       {(a == axis && sort != null ? $"<Sorting><SortBy><SortExpression>{sort}</SortExpression><Direction>Ascending</Direction></SortBy></Sorting>" : "")}
                       <ReportItems>{Text($"{a}Label{i}", a == axis ? $"=&quot;{i}&quot; &amp; Fields!Id.Value" : "-")}</ReportItems></{dynamic}></{grouping}>")) + $"</{grouping}s>";
            }
            return $@"<Matrix Name=""M""><DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left>
                {Groupings(Axis.Columns, "ColumnGrouping", "DynamicColumns", "Height")}{Groupings(Axis.Rows, "RowGrouping", "DynamicRows", "Width")}
                <MatrixColumns><MatrixColumn><Width>40pt</Width></MatrixColumn></MatrixColumns>
                <MatrixRows><MatrixRow><Height>20pt</Height><MatrixCells><MatrixCell><ReportItems>{Text("Cell", "-")}</ReportItems></MatrixCell></MatrixCells></MatrixRow></MatrixRows>
              </Matrix>";
        }

        internal static string Tablix(Axis axis, string sort, params string[][] groups)
        {
            string Members(Axis a, int level)
            {
                string[][] on = a == axis ? groups : new[] { new[] { "=1" } };
                if (level == on.Length)
                    return "";
                string sorted = a == axis && sort != null ? $"<SortExpressions><SortExpression><Value>{sort}</Value></SortExpression></SortExpressions>" : "";
                string label = Text($"{a}Label{level}", a == axis ? $"=&quot;{level}&quot; &amp; Fields!Id.Value" : "-");
                return $@"<TablixMembers><TablixMember>{Group("Group", $"{a}{level}", on[level])}{sorted}
                    <TablixHeader><Size>40pt</Size><CellContents>{label}</CellContents></TablixHeader>{Members(a, level + 1)}</TablixMember></TablixMembers>";
            }
            return $@"<Tablix Name=""M"">
                <TablixBody>
                  <TablixColumns><TablixColumn><Width>40pt</Width></TablixColumn></TablixColumns>
                  <TablixRows><TablixRow><Height>20pt</Height><TablixCells><TablixCell><CellContents>{Text("Cell", "-")}</CellContents></TablixCell></TablixCells></TablixRow></TablixRows>
                </TablixBody>
                <TablixColumnHierarchy>{Members(Axis.Columns, 0)}</TablixColumnHierarchy>
                <TablixRowHierarchy>{Members(Axis.Rows, 0)}</TablixRowHierarchy>
                <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Height>40pt</Height><Width>80pt</Width>
              </Tablix>";
        }

        internal static string Table(string[] by) => $@"<Table Name=""M"">
              <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>40pt</Width><Height>20pt</Height>
              <TableColumns><TableColumn><Width>40pt</Width></TableColumn></TableColumns>
              <TableGroups><TableGroup>{Group("Grouping", "G", by)}
                <Header><TableRows><TableRow><Height>20pt</Height><TableCells><TableCell><ReportItems>{Text("Label", "=&quot;0&quot; &amp; Fields!Id.Value")}</ReportItems></TableCell></TableCells></TableRow></TableRows></Header>
              </TableGroup></TableGroups>
            </Table>";

        #endregion

        private const string A = "=Fields!A.Value";
        private const string B = "=Fields!B.Value";

        // A record's Id names it: "10" for the value 10.
        internal sealed record Record(object A, object B, string Id);

        private static Record[] Of(params object[] values) =>
            values.Select(v => new Record(v, null, v == null ? "null" : FormattableString.Invariant($"{v}"))).ToArray();

        private string Pivoted(Axis axis, string typeA, string typeB, string sort, params string[][] groups) =>
            _pivot == Pivot.Matrix ? Report("2005", typeA, typeB, Matrix(axis, sort, groups)) : Report("2008", typeA, typeB, Tablix(axis, sort, groups));

        /// <summary>The labels of the groups in the order they print in, each led by the level of its group.</summary>
        internal static async Task<string[]> Labels(string rdl, bool native, Type region, Axis axis, IEnumerable<Record> records)
        {
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4));
            Assert.That(report.ReportDefinition.Body.ReportItems.Items.Single(), Is.TypeOf(region));

            var table = new DataTable();
            table.Columns.Add("A", typeof(object));
            table.Columns.Add("B", typeof(object));
            table.Columns.Add("Id", typeof(string));
            foreach (Record r in records)
                table.Rows.Add(r.A ?? DBNull.Value, r.B ?? DBNull.Value, r.Id);
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);

            var texts = (await report.BuildPages()).Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>().Where(t => t.Text != "-" && !string.IsNullOrEmpty(t.Text));
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4));
            return texts.OrderBy(t => axis == Axis.Rows ? t.Y : t.X).ThenBy(t => axis == Axis.Rows ? t.X : t.Y).Select(t => t.Text).ToArray();
        }

        private Task<string[]> PivotLabels(Axis axis, string rdl, IEnumerable<Record> records) =>
            Labels(rdl, _pivot != Pivot.RewrittenTablix, _pivot == Pivot.NativeTablix ? typeof(TablixPivot) : typeof(Matrix), axis, records);

        private static string[] First(params string[] ids) => ids.Select(id => "0" + id).ToArray();

        private static IEnumerable<TestCaseData> Values()
        {
            var cases = new List<TestCaseData>();
            void Case(string name, string type, object[] values, params string[] expected)
            {
                foreach (Axis axis in Enum.GetValues<Axis>())
                    cases.Add(new TestCaseData(axis, type, Of(values), First(expected)).SetArgDisplayNames(axis.ToString(), name));
            }

            Case("whole numbers", "Int32", new object[] { 2, 10, 9, 1, 10 }, "1", "2", "9", "10");
            Case("negative numbers", "Int32", new object[] { 3, -2, -10, 0, -9 }, "-10", "-9", "-2", "0", "3");
            Case("long numbers", "Int64", new object[] { 5000000000, 60L, 7L }, "7", "60", "5000000000");
            Case("decimals", "Decimal", new object[] { 10.5m, 9.25m, 100m, -1.5m }, "-1.5", "9.25", "10.5", "100");
            Case("doubles", "Double", new object[] { 10.5, 9.25, 1e20, 100.0 }, "9.25", "10.5", "100", "1E+20");
            Case("numbers and a null", "Int32", new object[] { 10, null, 9, -1 }, "null", "-1", "9", "10");
            Case("text where one value starts another", "String", new object[] { "g10", "g2", "g1", "g11", "g" }, "g", "g1", "g10", "g11", "g2");
            Case("text and a null", "String", new object[] { "b", "a1", null, "a" }, "null", "a", "a1", "b");
            Case("numbers held as text", "String", new object[] { "2", "10", "1", "9" }, "1", "10", "2", "9");
            Case("booleans", "Boolean", new object[] { true, false }, "False", "True");
            return cases;
        }

        [TestCaseSource(nameof(Values))]
        public async Task Groups_PrintInTheOrderOfTheirValues_AsATablesDo(Axis axis, string type, object records, string[] expected)
        {
            var data = (Record[])records;
            Assert.That(await Labels(Report("2005", type, "String", Table(new[] { A })), false, typeof(Table), Axis.Rows, data), Is.EqualTo(expected), "the table");
            Assert.That(await PivotLabels(axis, Pivoted(axis, type, "String", null, new[] { A }), data), Is.EqualTo(expected), "the pivot");
        }

        [Test, SetCulture("en-US")]
        public async Task Dates_PrintInTheOrderOfTheirValues([Values] Axis axis)
        {
            var data = new[] { "2026-02-01", "2025-12-31", "2026-10-01", "2026-01-15" }.Select(d => new Record(DateTime.Parse(d), null, d));

            Assert.That(await PivotLabels(axis, Pivoted(axis, "DateTime", "String", null, new[] { A }), data),
                Is.EqualTo(First("2025-12-31", "2026-01-15", "2026-02-01", "2026-10-01")));
        }

        [Test]
        public async Task AGroupOnSeveralExpressions_ComparesThemInTurn([Values] Axis axis)
        {
            var data = new[] { new Record("g10", 1, "g10/1"), new Record("g1", 10, "g1/10"), new Record("g1", 9, "g1/9"), new Record("g1", null, "g1/null"), new Record(null, 2, "null/2") };

            Assert.That(await PivotLabels(axis, Pivoted(axis, "String", "Int32", null, new[] { A, B }), data),
                Is.EqualTo(First("null/2", "g1/null", "g1/9", "g1/10", "g10/1")));
            Assert.That(await PivotLabels(axis, Pivoted(axis, "String", "Int32", null, new[] { B, A }), data),
                Is.EqualTo(First("g1/null", "g10/1", "null/2", "g1/9", "g1/10")));
        }

        [Test]
        public async Task AGroupInsideAGroup_IsOrderedInEach([Values] Axis axis)
        {
            var data = new[] { (10, "g10"), (9, "g10"), (10, "g1"), (9, "g2"), (9, "g1") }.Select(r => new Record(r.Item1, r.Item2, $"{r.Item1}/{r.Item2}"));

            string[] labels = await PivotLabels(axis, Pivoted(axis, "Int32", "String", null, new[] { A }, new[] { B }), data);

            Assert.That(labels.Where(l => l[0] == '0').ToArray(), Is.EqualTo(First("9/g10", "10/g10")));
            Assert.That(labels.Where(l => l[0] == '1').ToArray(), Is.EqualTo(new[] { "19/g1", "19/g10", "19/g2", "110/g1", "110/g10" }));
        }

        [Test]
        public async Task WholeNumbersAndFractionsInOneField_AreAllNumbers([Values] Axis axis)
        {
            // A JSON column holds longs where the number is whole and doubles where it is not.
            Assert.That(await PivotLabels(axis, Pivoted(axis, "Double", "String", null, new[] { A }), Of(10L, 9.5, 100.25, 9L)),
                Is.EqualTo(First("9", "9.5", "10", "100.25")));
        }

        [Test]
        public async Task ValuesThatCannotBeCompared_AreOrderedAsText([Values] Axis axis)
        {
            Assert.That(await PivotLabels(axis, Pivoted(axis, "Object", "String", null, new[] { A }), Of("x", 9, "a", 10, null)),
                Is.EqualTo(First("null", "10", "9", "a", "x")));
        }

        [Test]
        public async Task ASort_StillDecides([Values] Axis axis)
        {
            var data = new[] { new Record(2, 3, "2"), new Record(10, 1, "10"), new Record(9, 2, "9") };

            Assert.That(await PivotLabels(axis, Pivoted(axis, "Int32", "Int32", B, new[] { A }), data), Is.EqualTo(First("10", "9", "2")));
        }

        [Test]
        public async Task GroupsThatSortAlike([Values] Axis axis)
        {
            var data = new[] { new Record(2, 1, "2"), new Record(10, 1, "10"), new Record(9, 1, "9"), new Record(11, 0, "11") };

            // The pivot puts them in the order of their values; a Matrix has always left them as they were met.
            Assert.That(await PivotLabels(axis, Pivoted(axis, "Int32", "Int32", B, new[] { A }), data),
                Is.EqualTo(_pivot == Pivot.NativeTablix ? First("11", "2", "9", "10") : First("11", "2", "10", "9")));
        }
    }
}
#endif
