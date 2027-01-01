#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// Two numbers of different types are compared by their values wherever a report compares: operators, filters,
    /// sorts, groups, Max and Min, and Lookup. The right one used to be converted to the type of the left one, so
    /// that an Int32 11 was not more than 10.6.
    /// </summary>
    [TestFixture(false), SetCulture("en-US")]
    [TestFixture(true)]
    public class CompareMixedNumbersTests
    {
        private readonly bool _native;

        public CompareMixedNumbersTests(bool native) => _native = native;

        #region RDL

        private const string N = "=Fields!N.Value";
        private const string M = "=Fields!M.Value";

        private static string Textbox(string name, string expression) =>
            $@"<Textbox Name=""{name}""><Paragraphs><Paragraph><TextRuns><TextRun><Value>{SecurityElement.Escape(expression)}</Value></TextRun></TextRuns></Paragraph></Paragraphs><Height>0.25in</Height><Width>5in</Width></Textbox>";

        // One row for each record, or for each instance of the group
        private static string Table(string value, string group = "", string sort = "", bool descending = false, string filter = "") =>
            $@"<Tablix Name=""T""><TablixBody><TablixColumns><TablixColumn><Width>5in</Width></TablixColumn></TablixColumns>
<TablixRows><TablixRow><Height>0.25in</Height><TablixCells><TablixCell><CellContents>{Textbox("Line", value)}</CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody>
<TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
<TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""G"">{(group == "" ? "" : $"<GroupExpressions><GroupExpression>{group}</GroupExpression></GroupExpressions>")}</Group>{(sort == "" ? "" : $"<SortExpressions><SortExpression><Value>{sort}</Value><Direction>{(descending ? "Descending" : "Ascending")}</Direction></SortExpression></SortExpressions>")}</TablixMember></TablixMembers></TablixRowHierarchy>
<DataSetName>D</DataSetName>{filter}<Height>0.25in</Height><Width>5in</Width></Tablix>";

        // The instances of the group down the side, each with a heading that prints nothing, by one column group
        private static string Matrix(string value, string group) =>
            $@"<Tablix Name=""T""><TablixBody><TablixColumns><TablixColumn><Width>3in</Width></TablixColumn></TablixColumns>
<TablixRows><TablixRow><Height>0.25in</Height><TablixCells><TablixCell><CellContents>{Textbox("Line", value)}</CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody>
<TablixColumnHierarchy><TablixMembers><TablixMember><Group Name=""C""><GroupExpressions><GroupExpression>=1</GroupExpression></GroupExpressions></Group><TablixHeader><Size>0.25in</Size><CellContents>{Textbox("Top", "")}</CellContents></TablixHeader></TablixMember></TablixMembers></TablixColumnHierarchy>
<TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""G""><GroupExpressions><GroupExpression>{group}</GroupExpression></GroupExpressions></Group><TablixHeader><Size>1in</Size><CellContents>{Textbox("Side", "")}</CellContents></TablixHeader></TablixMember></TablixMembers></TablixRowHierarchy>
<DataSetName>D</DataSetName><Height>0.5in</Height><Width>4in</Width></Tablix>";

        private static string Filter(string left, string op, params string[] values) =>
            $@"<Filters><Filter><FilterExpression>{left}</FilterExpression><Operator>{op}</Operator><FilterValues>{string.Concat(values.Select(v => $"<FilterValue>{v}</FilterValue>"))}</FilterValues></Filter></Filters>";

        private static readonly string[] Operators = { "=", "<>", "<", "<=", ">", ">=" };

        // The operators that hold for two expressions, such as "= <= >="
        private static string Holding(string left, string right) =>
            "=" + string.Join(" & ", Operators.Select(o => $"IIf({left} {o} {right}, \"{o} \", \"\")"));

        /// <summary>The texts a report prints for records of N and M, whose columns may hold values of any type.</summary>
        private async Task<string[]> Print(string body, object[][] rows, string typeOfN = "", string typeOfM = "", string dataFilter = "")
        {
            string Field(string name, string type) => $@"<Field Name=""{name}""><DataField>{name}</DataField>{(type == "" ? "" : $"<TypeName>{type}</TypeName>")}</Field>";
            string rdl = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2016/01/reportdefinition"">
  <DataSources><DataSource Name=""S""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""D""><Query><DataSourceName>S</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>{Field("N", typeOfN)}{Field("M", typeOfM)}</Fields>{dataFilter}</DataSet></DataSets>
  <ReportSections><ReportSection>
    <Body><Height>2in</Height><ReportItems>{body}</ReportItems></Body><Width>6in</Width>
    <Page><PageHeight>11in</PageHeight><PageWidth>8.5in</PageWidth></Page>
  </ReportSection></ReportSections>
</Report>";
            RdlEngineConfig.RdlEngineConfigInit();
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            string Errors() => string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>());
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), Errors());

            var table = new DataTable();
            table.Columns.Add("N", typeof(object));
            table.Columns.Add("M", typeof(object));
            foreach (object[] row in rows)
                table.Rows.Add(row[0] ?? DBNull.Value, (row.Length > 1 ? row[1] : null) ?? DBNull.Value);
            await report.DataSets["D"].SetData(table);
            await report.RunGetData(null);
            string[] texts = (await report.BuildPages()).Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>()
                .OrderBy(t => t.Y).Select(t => t.Text.Trim()).Where(t => t != "").ToArray();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), Errors());
            return texts;
        }

        private static object[][] Column(params object[] values) => values.Select(v => new[] { v }).ToArray();

        #endregion

        private const string Equal = "= <= >=", Less = "<> < <=", Greater = "<> > >=";

        private static IEnumerable<TestCaseData> Pairs()
        {
            TestCaseData Case(object left, object right, string expected) =>
                new TestCaseData(left, right, expected).SetArgDisplayNames($"{left.GetType().Name} {left}", $"{right.GetType().Name} {right}");

            // Every type of integer with every type that has fractions
            foreach (object eleven in new object[] { 11, 11L, (short)11, (byte)11, (sbyte)11, 11u, 11ul, (ushort)11 })
                foreach (object[] f in new[] { new object[] { 10.6, 11.4, 11.0 }, new object[] { 10.6m, 11.4m, 11.0m }, new object[] { 10.6f, 11.4f, 11f } })
                {
                    yield return Case(eleven, f[0], Greater);
                    yield return Case(eleven, f[1], Less);
                    yield return Case(eleven, f[2], Equal);
                }
            yield return Case(-3, -3.4, Greater);
            yield return Case(0, 0.5, Less);
            yield return Case(0, -0.5m, Greater);

            // Integers beyond the other's type
            yield return Case(1, 5000000000L, Less);
            yield return Case((byte)1, -1, Greater);
            yield return Case(-1L, ulong.MaxValue, Less);
            yield return Case(long.MaxValue, 9223372036854775808ul, Less);
            yield return Case(7, 7L, Equal);

            // Digits a Double or a Single does not hold
            yield return Case(9007199254740993L, 9007199254740992d, Greater);
            yield return Case(-9007199254740993L, -9007199254740992d, Less);
            yield return Case(9007199254740992L, 9007199254740992d, Equal);
            yield return Case(long.MaxValue, 9223372036854775808d, Less);
            yield return Case(ulong.MaxValue, 18446744073709551616d, Less);
            yield return Case(9007199254740993L, 9007199254740992.5m, Greater);
            yield return Case(9007199254740992.5m, 9007199254740992d, Greater);
            yield return Case(1234567890123456789012m, 1234567890123456774144d, Greater);
            yield return Case(16777217, 16777216f, Greater);
            yield return Case(16777216.5, 16777216f, Greater);
            yield return Case(16777216.5m, 16777216f, Greater);
            yield return Case(100000000.000000001m, 100000000f, Greater);
            yield return Case(-100000000.000000001m, -100000000f, Less);
            yield return Case(100000000m, 100000000f, Equal);

            // Numbers a Decimal does not hold
            yield return Case(1m, 1e30, Less);
            yield return Case(1, double.NegativeInfinity, Greater);
            yield return Case(decimal.MaxValue, 79228162514264337593543950336d, Less);

            // Fractions a Double and a Single hold only nearly
            yield return Case(0.1m, 0.1, Equal);
            yield return Case(0.1m, 0.1f, Equal);
            yield return Case(0.1f, 0.1, Equal);
            yield return Case(0.1f, 0.2, Less);
            yield return Case(1234.56m, 1234.56, Equal);
            yield return Case(1234.57m, 1234.56, Greater);
        }

        [TestCaseSource(nameof(Pairs))]
        public async Task Operators_CompareTheValues_FromBothSides(object left, object right, string expected)
        {
            string body = Table(Holding("Fields!N.Value", "Fields!M.Value"));
            string reversed = expected == Less ? Greater : expected == Greater ? Less : Equal;

            Assert.That(await Print(body, new[] { new[] { left, right }, new[] { right, left } }), Is.EqualTo(new[] { expected, reversed }), "without a TypeName");
            Assert.That(await Print(body, new[] { new[] { left, right } }, left.GetType().FullName, right.GetType().FullName), Is.EqualTo(new[] { expected }), "declared");
            Assert.That(await Print(body, new[] { new[] { right, left } }, right.GetType().FullName, left.GetType().FullName), Is.EqualTo(new[] { reversed }), "declared, reversed");
        }

        [TestCase("Fields!N.Value", "10.6", Greater)]
        [TestCase("Fields!N.Value", "11.4", Less)]
        [TestCase("Fields!N.Value", "11.0", Equal)]
        [TestCase("10.6", "Fields!N.Value", Less)]
        [TestCase("Fields!N.Value", "(21.2 / 2)", Greater)]
        [TestCase("Sum(Fields!N.Value)", "10.6", Greater)]
        [TestCase("11", "10.6", Greater)]
        [TestCase("CInt(Fields!N.Value)", "CDbl(\"10.6\")", Greater)]
        public async Task AWholeNumber_IsComparedWithAFractionInTheReport(string left, string right, string expected)
        {
            foreach (string type in new[] { "", "System.Int32" })
                Assert.That(await Print(Table(Holding(left, right)), Column(11), type), Is.EqualTo(new[] { expected }), type);
        }

        [TestCase("Equal", "", "=10.6")]
        [TestCase("NotEqual", "10 11 12", "=10.6")]
        [TestCase("GreaterThan", "11 12", "=10.6")]
        [TestCase("GreaterThanOrEqual", "11 12", "=10.6")]
        [TestCase("LessThan", "10 11", "=11.4")]
        [TestCase("LessThanOrEqual", "10", "=10.6")]
        [TestCase("In", "12", "=10.6", "=11.4", "=12.0")]
        [TestCase("Between", "11", "=10.4", "=11.6")]
        public async Task AFilter_KeepsTheNumbersItSelects(string op, string kept, params string[] values)
        {
            string filter = Filter(N, op, values);
            string[] expected = kept.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach (string type in new[] { "", "System.Int32" })
            {
                Assert.That(await Print(Table(N), Column(10, 11, 12), type, dataFilter: filter), Is.EqualTo(expected), "dataset " + type);
                Assert.That(await Print(Table(N, filter: filter), Column(10, 11, 12), type), Is.EqualTo(expected), "table " + type);
            }
        }

        // A column of whole numbers and fractions, such as an expression or a query of mixed types returns
        private static object[][] Mixed() => Column(11, 10.6, 10L, 10.4m, 11.2f, 10.8);

        [Test]
        public async Task ASort_PutsTheNumbersInOrder([Values("", "System.Object")] string type)
        {
            string[] ascending = { "10", "10.4", "10.6", "10.8", "11", "11.2" };

            Assert.That(await Print(Table(N, sort: N), Mixed(), type), Is.EqualTo(ascending));
            Assert.That(await Print(Table(N, sort: N, descending: true), Mixed(), type), Is.EqualTo(Enumerable.Reverse(ascending)));
        }

        [TestCase("TopN", "11.2 11")]
        [TestCase("BottomN", "10 10.4")]
        public async Task ATopOrBottomFilter_KeepsTheHighestOrLowest(string op, string kept)
            => Assert.That(await Print(Table(N, filter: Filter(N, op, "=2")), Mixed()), Is.EquivalentTo(kept.Split(' ')));

        [Test]
        public async Task MaxAndMin_AreTheHighestAndTheLowest([Values("", "System.Object")] string type)
        {
            string line = "=Max(Fields!N.Value, \"D\") & \" \" & Min(Fields!N.Value, \"D\") & \" \" & RunningValue(Fields!N.Value, Max, \"D\") & \" \" & RunningValue(Fields!N.Value, Min, \"D\")";

            Assert.That(await Print(Table(line), Column(10, 10.4, 11, 10.6, 9.8, 10), type),
                Is.EqualTo(new[] { "11 9.8 10 10", "11 9.8 10.4 10", "11 9.8 11 10", "11 9.8 11 10", "11 9.8 11 9.8", "11 9.8 11 9.8" }));
            Assert.That(await Print(Table(line), Column(10, 10.4), type), Is.EqualTo(new[] { "10.4 10 10 10", "10.4 10 10.4 10" }));
        }

        [Test]
        public async Task AGroup_HasOneInstanceForEachNumber([Values("", "System.Object")] string type)
        {
            string line = "=Fields!N.Value & \":\" & Count(Fields!N.Value)";

            Assert.That(await Print(Table(line, group: N, sort: N), Column(10, 10.4, 11, 10.6, 10.0, 11m), type),
                Is.EqualTo(new[] { "10:2", "10.4:1", "10.6:1", "11:2" }));
        }

        // Rows of N and the instances of a group on it. 0.1 + 0.2 is equal to the Single 0.3, but not to the Double 0.3
        // that the Single is equal to as well: rows are together by the digits of their numbers.
        private static IEnumerable<TestCaseData> Grouped()
        {
            TestCaseData Case(string name, object[] values, params string[] instances) => new TestCaseData(values, instances).SetArgDisplayNames(name);

            yield return Case("a Double and a Single", new object[] { 0.1 + 0.2, 0.3f }, "0.3:1", "0.30000000000000004:1");
            yield return Case("interleaved", new object[] { 0.3f, 0.1 + 0.2, 0.3, 0.1 + 0.2, 0.3m, 0.3f }, "0.3:4", "0.30000000000000004:2");
            yield return Case("fractions of three types", new object[] { 0.1f, 0.2, 0.1m, 0.1, 0.2f }, "0.1:3", "0.2:2");
            yield return Case("decimals of any scale", new object[] { 11, 11.00m, 11.0, 11L, 10.50m, 10.5 }, "10.50:2", "11:4");
            yield return Case("whole numbers beyond a Double's digits", new object[] { 9007199254740993L, 9007199254740992d, 9007199254740992L }, "9007199254740992:2", "9007199254740993:1");
            yield return Case("a number no Decimal holds", new object[] { 1, 1e-40, 0m, 1e-40 }, "0:1", "1E-40:2", "1:1");
            yield return Case("Nothing among them", new object[] { 2, null, 2.0, null }, ":2", "2:2");
        }

        [TestCaseSource(nameof(Grouped))]
        public async Task ATableAndAMatrix_HaveTheSameGroups(object[] values, string[] instances)
        {
            string line = "=Fields!N.Value & \":\" & CountRows()";
            Assert.That(await Print(Table(line, group: N), Column(values), "System.Object"), Is.EqualTo(instances), "table");
            Assert.That(await Print(Matrix(line, N), Column(values), "System.Object"), Is.EqualTo(instances), "matrix");
        }

        [Test]
        public async Task ALookup_FindsTheRecordWithTheNumber()
        {
            object[][] rows = { new object[] { 11, 10.6 }, new object[] { 10.6, 11.0 } };
            string line = "=\"[\" & Lookup(Fields!M.Value, Fields!N.Value, Fields!M.Value, \"D\") & \"][\" & Join(LookupSet(Fields!M.Value, Fields!N.Value, Fields!M.Value, \"D\"), \",\") & \"]\"";

            Assert.That(await Print(Table(line), rows), Is.EqualTo(new[] { "[11][11]", "[10.6][10.6]" }));
            Assert.That(await Print(Table(line), rows.Take(1).ToArray()), Is.EqualTo(new[] { "[][]" }), "11 is not 10.6");
        }

        #region What stays as it was

        private static IEnumerable<TestCaseData> Others()
        {
            TestCaseData Case(string name, object left, object right, string expected) => new TestCaseData(left, right, expected).SetArgDisplayNames(name);

            yield return Case("two integers", 10, 11, Less);
            yield return Case("two Doubles", 10.6, 10.4, Greater);
            yield return Case("two Decimals", 10.0m, 10m, Equal);
            yield return Case("an integer and its text", 11, "11", Equal);
            yield return Case("a Double and its text", 10.6, "10.6", Equal);
            yield return Case("a text and a number, as texts", "9", 11, Greater);
            yield return Case("an integer and True", 1, true, Equal);
            yield return Case("True and an integer", true, 0, Greater);
            yield return Case("two Booleans", false, true, Less);
            yield return Case("two dates", new DateTime(2026, 1, 15), new DateTime(2026, 1, 14), Greater);
            yield return Case("two texts", "10", "9", Less);
        }

        [TestCaseSource(nameof(Others))]
        public async Task OtherValues_CompareAsBefore(object left, object right, string expected)
            => Assert.That(await Print(Table(Holding("Fields!N.Value", "Fields!M.Value")), new[] { new[] { left, right } }), Is.EqualTo(new[] { expected }));

        [Test]
        public async Task Nothing_SortsBelowEveryNumber()
            => Assert.That(await Print(Table("=\"[\" & Fields!N.Value & \"]\"", sort: N), Column(-1, null, -2.5, -7L)), Is.EqualTo(new[] { "[]", "[-7]", "[-2.5]", "[-1]" }));

        #endregion

        /// <summary>Two values are compared for every record, and for every step of a sort.</summary>
        [Test]
        public void AComparison_AllocatesNothing()
        {
            foreach (var (left, right) in new (object, object)[] { (11, 10.6), (11, 10.6m), (10.6f, 11), (11L, 11), (0.1m, 0.1), (long.MaxValue, 9223372036854775808d) })
            {
                Majorsilence.Reporting.Rdl.Filter.ApplyCompare(TypeCode.Object, left, right);     // what the first call sets up is not counted
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 100; i++)
                    Majorsilence.Reporting.Rdl.Filter.ApplyCompare(TypeCode.Object, left, right);
                Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero, $"{left.GetType().Name} and {right.GetType().Name}");
            }
        }
    }
}
#endif
