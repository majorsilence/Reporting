#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// Times of day, Guids and DateTimeOffsets (SQL Server's time, uniqueidentifier and datetimeoffset columns)
    /// are compared by their value wherever a report compares two values: groups, sorts, filters, operators,
    /// Max and Min, Lookup and recursive groups. Any two of them used to be equal.
    /// </summary>
    [TestFixture, SetCulture("en-US")]
    public class CompareValueTypesTests
    {
        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        // Three values of each type, lowest first. Their texts are in another order, but for the Guids'.
        private static object[] ValuesOf(string kind) => kind switch
        {
            "TimeSpan" => new object[] { TimeSpan.FromHours(2), TimeSpan.FromHours(10), TimeSpan.FromHours(26) },
            "Guid" => new object[] { Guid.Parse("0a000000-0000-0000-0000-000000000001"), Guid.Parse("0a000000-0000-0000-0000-000000000002"), Guid.Parse("f0000000-0000-0000-0000-000000000000") },
            "DateTimeOffset" => new object[] { DateTimeOffset.Parse("2026-01-15T12:00+10:00"), DateTimeOffset.Parse("2026-01-15T09:00Z"), DateTimeOffset.Parse("2026-01-15T08:00-05:00") },
            "DateOnly" => new object[] { new DateOnly(2026, 2, 1), new DateOnly(2026, 10, 1), new DateOnly(2027, 1, 1) },
            "TimeOnly" => new object[] { new TimeOnly(9, 0), new TimeOnly(10, 0), new TimeOnly(13, 0) },
            _ => throw new ArgumentException(kind),
        };

        // Declared as the type itself, as Object, and as the String a field without a TypeName is.
        private static IEnumerable<TestCaseData> Kinds()
        {
            foreach (string kind in new[] { "TimeSpan", "Guid", "DateTimeOffset" })
                foreach (string declared in new[] { kind, "Object", "String" })
                    yield return new TestCaseData(kind, declared).SetArgDisplayNames(kind, "declared " + declared);
            yield return new TestCaseData("DateOnly", "Object").SetArgDisplayNames("DateOnly", "declared Object");
            yield return new TestCaseData("TimeOnly", "Object").SetArgDisplayNames("TimeOnly", "declared Object");
        }

        #region RDL

        private static string Report(string declared, string items, string dataFilters = "", string parameters = "") => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>1000pt</Width>
  <PageHeight>1000pt</PageHeight><PageWidth>1000pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      {string.Concat(new[] { "A", "B", "C" }.Select(f => $@"<Field Name=""{f}""><DataField>{f}</DataField><TypeName>{declared}</TypeName></Field>"))}
      <Field Name=""Id""><DataField>Id</DataField><TypeName>String</TypeName></Field>
    </Fields>{dataFilters}
  </DataSet></DataSets>
  {parameters}
  <Body><Height>100pt</Height><ReportItems>{items}</ReportItems></Body>
</Report>";

        private static string Text(string name, string value) => $@"<Textbox Name=""{name}""><Height>10pt</Height><Width>400pt</Width><Value>{value}</Value></Textbox>";

        private static string Row(string name, string value) =>
            $"<TableRows><TableRow><Height>10pt</Height><TableCells><TableCell><ReportItems>{Text(name, value)}</ReportItems></TableCell></TableCells></TableRow></TableRows>";

        private static string Table(string content) => $@"<Table Name=""T""><DataSetName>Data</DataSetName>
              <TableColumns><TableColumn><Width>400pt</Width></TableColumn></TableColumns>{content}</Table>";

        private static string Lines(string value, string more = "") => Table($"<Details>{Row("Line", value)}{more}</Details>");

        private static string Grouping(string by, string more = "") =>
            $@"<Grouping Name=""G""><GroupExpressions><GroupExpression>{by}</GroupExpression></GroupExpressions>{more}</Grouping>";

        private static string Sorting(string by, string direction = "Ascending") =>
            $"<Sorting><SortBy><SortExpression>{by}</SortExpression><Direction>{direction}</Direction></SortBy></Sorting>";

        private static string Filters(string left, string op, params string[] values) =>
            $@"<Filters><Filter><FilterExpression>{left}</FilterExpression><Operator>{op}</Operator>
                 <FilterValues>{string.Concat(values.Select(v => $"<FilterValue>{v}</FilterValue>"))}</FilterValues></Filter></Filters>";

        private const string A = "=Fields!A.Value";
        private const string B = "=Fields!B.Value";
        private const string C = "=Fields!C.Value";
        private const string Id = "=Fields!Id.Value";
        private const string Counted = "=Fields!Id.Value &amp; \":\" &amp; Count(Fields!Id.Value, \"G\")";

        private static readonly string[] Operators = { "=", "&lt;&gt;", "&lt;", "&lt;=", "&gt;", "&gt;=" };

        // The operators that hold for two expressions, such as "= <= >="
        private static string Holding(string left, string right) =>
            "=" + string.Join(" &amp; ", Operators.Select(o => $"IIf({left} {o} {right}, \"{o} \", \"\")"));

        #endregion

        private sealed record Record(string Id, object A, object B = null, object C = null);

        // Each value twice but for the highest, none beside its equal. B is the middle value and C the highest.
        private static Record[] Records(string kind)
        {
            Record Of(string id, int a) => new(id, ValuesOf(kind)[a], ValuesOf(kind)[1], ValuesOf(kind)[2]);
            return new[] { Of("m1", 1), Of("h1", 2), Of("l1", 0), Of("m2", 1), Of("l2", 0) };
        }

        private static async Task<string[]> Print(string rdl, IEnumerable<Record> records, IDictionary parameters = null)
        {
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4), string.Join("\n", report.ErrorItems ?? Array.Empty<string>()));

            var table = new DataTable();
            foreach (string name in new[] { "A", "B", "C" })
                table.Columns.Add(name, typeof(object));
            table.Columns.Add("Id", typeof(string));
            foreach (Record r in records)
                table.Rows.Add(r.A ?? DBNull.Value, r.B ?? DBNull.Value, r.C ?? DBNull.Value, r.Id);
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(parameters);

            var texts = (await report.BuildPages()).Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>().Where(t => !string.IsNullOrEmpty(t.Text));
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4), string.Join("\n", report.ErrorItems ?? Array.Empty<string>()));
            return texts.OrderBy(t => t.Y).ThenBy(t => t.X).Select(t => t.Text.Trim()).ToArray();
        }

        [TestCaseSource(nameof(Kinds))]
        public async Task ATableGroup_HasOneInstanceForEachValue(string kind, string declared)
        {
            string table = Table($"<TableGroups><TableGroup>{Grouping(A)}<Header>{Row("Head", Counted)}</Header></TableGroup></TableGroups>");

            Assert.That(await Print(Report(declared, table), Records(kind)), Is.EqualTo(new[] { "l1:2", "m1:2", "h1:1" }));
        }

        [TestCaseSource(nameof(Kinds))]
        public async Task GroupedDetails_HaveOneInstanceForEachValue(string kind, string declared)
        {
            string table = Table($"<Details>{Row("Line", Counted)}{Grouping(A)}</Details>");

            Assert.That(await Print(Report(declared, table), Records(kind)), Is.EqualTo(new[] { "l1:2", "m1:2", "h1:1" }));
        }

        [TestCaseSource(nameof(Kinds))]
        public async Task AListGroup_HasOneInstanceForEachValue(string kind, string declared)
        {
            string list = $@"<List Name=""L""><DataSetName>Data</DataSetName><Height>10pt</Height><Width>400pt</Width>{Grouping(A)}<ReportItems>{Text("Head", Counted)}</ReportItems></List>";

            Assert.That(await Print(Report(declared, list), Records(kind)), Is.EqualTo(new[] { "l1:2", "m1:2", "h1:1" }));
        }

        [TestCaseSource(nameof(Kinds))]
        public async Task ARecursiveGroup_FindsTheChildrenOfEachParent(string kind, string declared)
        {
            // B is the parent's value: low is the top, high and middle are its children.
            object[] v = ValuesOf(kind), same = ValuesOf(kind);
            var records = new[] { new Record("top", v[0]), new Record("child", v[1], same[0]), new Record("grandchild", v[2], same[1]) };
            string table = Table($"<Details>{Row("Line", "=Fields!Id.Value &amp; Level(\"G\")")}{Grouping(A, "<Parent>=Fields!B.Value</Parent>")}</Details>");

            Assert.That(await Print(Report(declared, table), records), Is.EqualTo(new[] { "top0", "child1", "grandchild2" }));
        }

        [TestCaseSource(nameof(Kinds))]
        public async Task Sorts_PutTheValuesInOrder(string kind, string declared)
        {
            Assert.That(await Print(Report(declared, Lines(Id, Sorting(A))), Records(kind)), Is.EqualTo(new[] { "l1", "l2", "m1", "m2", "h1" }), "ascending");
            Assert.That(await Print(Report(declared, Lines(Id, Sorting(A, "Descending"))), Records(kind)), Is.EqualTo(new[] { "h1", "m1", "m2", "l1", "l2" }), "descending");

            string groups = Table($"<TableGroups><TableGroup>{Grouping(Id)}{Sorting(A, "Descending")}<Header>{Row("Head", Id)}</Header></TableGroup></TableGroups>");
            Assert.That(await Print(Report(declared, groups), Records(kind)), Is.EqualTo(new[] { "h1", "m1", "m2", "l1", "l2" }), "groups");
        }

        [Test]
        public async Task ASortedMatrixGroup_PutsTheValuesInOrder([Values("TimeSpan", "Guid", "DateTimeOffset")] string kind, [Values] bool pivot)
        {
            string matrix = $@"<Matrix Name=""M""><DataSetName>Data</DataSetName>
                <ColumnGroupings><ColumnGrouping><Height>10pt</Height><StaticColumns><StaticColumn><ReportItems>{Text("Col", "")}</ReportItems></StaticColumn></StaticColumns></ColumnGrouping></ColumnGroupings>
                <RowGroupings><RowGrouping><Width>400pt</Width><DynamicRows>{Grouping(Id)}{Sorting(A, "Descending")}<ReportItems>{Text("Head", Id)}</ReportItems></DynamicRows></RowGrouping></RowGroupings>
                <MatrixColumns><MatrixColumn><Width>40pt</Width></MatrixColumn></MatrixColumns>
                <MatrixRows><MatrixRow><Height>10pt</Height><MatrixCells><MatrixCell><ReportItems>{Text("Cell", "")}</ReportItems></MatrixCell></MatrixCells></MatrixRow></MatrixRows></Matrix>";
            string tablix = $@"<Tablix Name=""M"">
                <TablixBody><TablixColumns><TablixColumn><Width>40pt</Width></TablixColumn></TablixColumns>
                  <TablixRows><TablixRow><Height>10pt</Height><TablixCells><TablixCell><CellContents>{Text("Cell", "")}</CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody>
                <TablixColumnHierarchy><TablixMembers><TablixMember><Group Name=""One""><GroupExpressions><GroupExpression>=1</GroupExpression></GroupExpressions></Group>
                  <TablixHeader><Size>10pt</Size><CellContents>{Text("Col", "")}</CellContents></TablixHeader></TablixMember></TablixMembers></TablixColumnHierarchy>
                <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""G""><GroupExpressions><GroupExpression>{Id}</GroupExpression></GroupExpressions></Group>
                  <SortExpressions><SortExpression><Value>{A}</Value><Direction>Descending</Direction></SortExpression></SortExpressions>
                  <TablixHeader><Size>400pt</Size><CellContents>{Text("Head", Id)}</CellContents></TablixHeader></TablixMember></TablixMembers></TablixRowHierarchy>
                <DataSetName>Data</DataSetName><Height>20pt</Height><Width>440pt</Width></Tablix>";
            string rdl = pivot ? Report(kind, tablix).Replace("/2005/01/", "/2008/01/") : Report(kind, matrix);

            string[] lines = await Print(rdl, Records(kind));

            Assert.That(lines.Take(1), Is.EqualTo(new[] { "h1" }));
            Assert.That(lines.Skip(1).Take(2), Is.EquivalentTo(new[] { "m1", "m2" }));
            Assert.That(lines.Skip(3), Is.EquivalentTo(new[] { "l1", "l2" }));
        }

        private static IEnumerable<TestCaseData> FilterCases()
        {
            var cases = new (string Op, string[] Values, string Kept)[]
            {
                ("Equal", new[] { B }, "m1 m2"),
                ("NotEqual", new[] { B }, "h1 l1 l2"),
                ("GreaterThan", new[] { B }, "h1"),
                ("GreaterThanOrEqual", new[] { B }, "m1 h1 m2"),
                ("LessThan", new[] { B }, "l1 l2"),
                ("LessThanOrEqual", new[] { B }, "m1 l1 m2 l2"),
                ("In", new[] { C, B }, "m1 h1 m2"),
                ("Between", new[] { B, C }, "m1 h1 m2"),
                ("TopN", new[] { "=2" }, "h1 m1 m2"),
                ("BottomN", new[] { "=1" }, "l1 l2"),
                ("TopPercent", new[] { "=20" }, "h1"),
                ("BottomPercent", new[] { "=60" }, "l1 l2 m1 m2"),
            };
            foreach (string kind in new[] { "TimeSpan", "Guid", "DateTimeOffset" })
                foreach (string on in new[] { "DataSet", "Table", "Group" })
                    foreach (var (op, values, kept) in cases)
                        yield return new TestCaseData(kind, on, op, values, kept).SetArgDisplayNames(kind, on, op);
        }

        [TestCaseSource(nameof(FilterCases))]
        public async Task AFilter_KeepsTheValuesItSelects(string kind, string on, string op, string[] values, string kept)
        {
            string filters = Filters(A, op, values);
            string rdl = on switch
            {
                "DataSet" => Report(kind, Lines(Id), filters),
                "Table" => Report(kind, Lines(Id).Replace("<TableColumns>", filters + "<TableColumns>")),
                _ => Report(kind, Table($"<TableGroups><TableGroup>{Grouping(Id, filters)}<Header>{Row("Head", Id)}</Header></TableGroup></TableGroups>")),
            };

            Assert.That(await Print(rdl, Records(kind)), Is.EquivalentTo(kept.Split(' ')));
        }

        [TestCaseSource(nameof(Kinds))]
        public async Task Operators_CompareTheValues(string kind, string declared)
        {
            Assert.That(await Print(Report(declared, Lines(Holding("Fields!A.Value", "Fields!B.Value"))), Records(kind)),
                Is.EqualTo(new[] { "= <= >=", "<> > >=", "<> < <=", "= <= >=", "<> < <=" }));
        }

        [TestCaseSource(nameof(Kinds))]
        public async Task ANull_IsBelowEveryValueAndEqualToANull(string kind, string declared)
        {
            object v = ValuesOf(kind)[0];
            var records = new[] { new Record("1", v), new Record("2", null, v), new Record("3", null) };

            Assert.That(await Print(Report(declared, Lines(Holding("Fields!A.Value", "Fields!B.Value"))), records),
                Is.EqualTo(new[] { "<> > >=", "<> < <=", "= <= >=" }));
        }

        [TestCaseSource(nameof(Kinds))]
        public async Task MaxAndMin_AreTheHighestAndTheLowest(string kind, string declared)
        {
            // Each record of the low, high and middle value, and what is highest and lowest so far
            var records = new[] { 1, 0, 2, 0 }.Select((a, i) => new Record($"{i}", ValuesOf(kind)[a], ValuesOf(kind)[0], ValuesOf(kind)[2])).ToArray();
            string Same(string aggregate, string value) => $"IIf({aggregate} = Fields!{value}.Value, \"1\", \"0\")";
            string line = $"={Same("Max(Fields!A.Value, &quot;T&quot;)", "C")} &amp; {Same("Min(Fields!A.Value, &quot;T&quot;)", "B")} &amp; {Same("RunningValue(Fields!A.Value, Max, &quot;T&quot;)", "C")} &amp; {Same("RunningValue(Fields!A.Value, Min, &quot;T&quot;)", "B")}";

            Assert.That(await Print(Report(declared, Lines(line)), records), Is.EqualTo(new[] { "1100", "1101", "1111", "1111" }));
        }

        [TestCaseSource(nameof(Kinds))]
        public async Task Lookups_FindTheRecordsWithTheValue(string kind, string declared)
        {
            string line = "=Lookup(Fields!B.Value, Fields!A.Value, Fields!Id.Value, \"Data\") &amp; \" \" &amp; Join(LookupSet(Fields!C.Value, Fields!A.Value, Fields!Id.Value, \"Data\"), \",\")";

            Assert.That((await Print(Report(declared, Lines(line)), Records(kind))).Distinct(), Is.EqualTo(new[] { "m1 h1" }));
        }

        #region Values of two types

        private const string Guid1 = "0a00b0c0-0000-0000-0000-000000000001";

        private static IEnumerable<TestCaseData> Mixed()
        {
            const string equal = "= <= >=", less = "<> < <=", greater = "<> > >=";
            TestCaseData Case(string name, object value, object other, string expected) => new TestCaseData(value, other, expected).SetArgDisplayNames(name);

            Guid guid = Guid.Parse(Guid1);
            yield return Case("Guid, its text", guid, Guid1, equal);
            yield return Case("Guid, its text in capitals", guid, Guid1.ToUpperInvariant(), equal);
            yield return Case("Guid, its text in braces, as a parameter holds one", guid, guid.ToString("B"), equal);
            yield return Case("Guid, a higher text", guid, "{0A00B0C0-0000-0000-0000-000000000002}", less);
            yield return Case("Guid, a lower text", guid, "0A00B0C0-0000-0000-0000-000000000000", greater);
            yield return Case("Guid, text that is no Guid", guid, "none", less);

            TimeSpan time = new TimeSpan(8, 30, 0);
            yield return Case("time, its text", time, "08:30:00", equal);
            yield return Case("time, its text without seconds", time, "8:30", equal);
            yield return Case("time, a later text", time, "10:00", less);
            yield return Case("time, an earlier text", time, "7:59:59", greater);
            yield return Case("time, a date at that time", time, new DateTime(2026, 1, 15, 8, 30, 0), equal);
            yield return Case("time, a date at a later time", time, new DateTime(2020, 1, 1, 8, 31, 0), less);
            yield return Case("time, text that is no time", time, "none", less);

            // The clock time of the value where the other has no offset, as it prints; else the instant
            DateTimeOffset moment = DateTimeOffset.Parse("2026-01-15T09:00-08:00");
            yield return Case("moment, a date without an offset", moment, new DateTime(2026, 1, 15, 9, 0, 0), equal);
            yield return Case("moment, a later date without an offset", moment, new DateTime(2026, 1, 15, 9, 0, 1), less);
            yield return Case("moment, the day it is in", moment, new DateTime(2026, 1, 15), greater);
            yield return Case("moment, a UTC date", moment, new DateTime(2026, 1, 15, 17, 0, 0, DateTimeKind.Utc), equal);
            yield return Case("moment, a local date", moment, moment.LocalDateTime, equal);
            yield return Case("moment, text without an offset", moment, "2026-01-15 09:00", equal);
            yield return Case("moment, the text of the day after", moment, "1/16/2026", less);
            yield return Case("moment, text with an offset", moment, "2026-01-15T12:00-05:00", equal);
            yield return Case("moment, text with another offset", moment, "2026-01-15T09:00-05:00", greater);
            yield return Case("moment, text in UTC", moment, "2026-01-15T17:00Z", equal);
            yield return Case("moment, text that is no date", moment, "none", less);
        }

        [TestCaseSource(nameof(Mixed))]
        public async Task ValuesOfTwoTypes_CompareTheSameFromBothSides(object value, object other, string expected)
        {
            string rdl = Report("Object", Lines(Holding("Fields!A.Value", "Fields!B.Value")));
            string reversed = expected.Replace('<', '#').Replace('>', '<').Replace('#', '>').Replace("><", "<>");
            string InOrder(string holding) => string.Join(" ", new[] { "=", "<>", "<", "<=", ">", ">=" }.Where(holding.Split(' ').Contains));

            Assert.That(await Print(rdl, new[] { new Record("1", value, other), new Record("2", other, value) }), Is.EqualTo(new[] { expected, InOrder(reversed) }));
        }

        [Test]
        public async Task ValuesWithNothingInCommon_AreNotEqual([Values("TimeSpan", "Guid", "DateTimeOffset")] string kind)
        {
            foreach (object other in new object[] { 1, 2.5m, true, new[] { "TimeSpan", "Guid", "DateTimeOffset" }.Where(k => k != kind).Select(k => ValuesOf(k)[0]).First() })
            {
                string[] holding = await Print(Report("Object", Lines(Holding("Fields!A.Value", "Fields!B.Value"))), new[] { new Record("1", ValuesOf(kind)[0], other) });
                Assert.That(holding.Single(), Does.StartWith("<> "), other.GetType().Name);
            }
        }

        private static string Parameter(string type, bool multiple = false) =>
            $@"<ReportParameters><ReportParameter Name=""P""><DataType>{type}</DataType><Prompt>P</Prompt>{(multiple ? "<MultiValue>true</MultiValue>" : "")}</ReportParameter></ReportParameters>";

        private static IEnumerable<TestCaseData> ParameterCases()
        {
            TestCaseData Case(string name, string kind, string type, object given, string op, string kept) =>
                new TestCaseData(kind, type, given, op, kept).SetArgDisplayNames(name, op);

            yield return Case("a Guid", "Guid", "String", ValuesOf("Guid")[1], "Equal", "m1 m2");
            yield return Case("the text of a Guid", "Guid", "String", "0A000000-0000-0000-0000-000000000002", "Equal", "m1 m2");
            yield return Case("the text of a Guid", "Guid", "String", "0A000000-0000-0000-0000-000000000002", "NotEqual", "h1 l1 l2");
            yield return Case("a time's text", "TimeSpan", "String", "10:00", "GreaterThanOrEqual", "m1 h1 m2");
            yield return Case("a time's text", "TimeSpan", "String", "10:00", "LessThan", "l1 l2");
            yield return Case("a DateTime", "TimeSpan", "DateTime", new DateTime(2026, 1, 15, 10, 0, 0), "Equal", "m1 m2");
            yield return Case("a DateTime", "DateTimeOffset", "DateTime", new DateTime(2026, 1, 15, 9, 0, 0), "GreaterThanOrEqual", "m1 l1 m2 l2");
            yield return Case("a DateTime", "DateTimeOffset", "DateTime", new DateTime(2026, 1, 15), "LessThan", "");
        }

        [TestCaseSource(nameof(ParameterCases))]
        public async Task AFilterOnAParameter_KeepsTheValuesItSelects(string kind, string type, object given, string op, string kept)
        {
            string rdl = Report(kind, Lines(Id), Filters(A, op, "=Parameters!P.Value"), Parameter(type));

            Assert.That(await Print(rdl, Records(kind), new Hashtable { ["P"] = given }), Is.EquivalentTo(kept.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        }

        [Test]
        public async Task AFilterOnSeveralValuesOfAParameter_KeepsThoseValues()
        {
            string rdl = Report("Guid", Lines(Id), Filters(A, "In", "=Parameters!P.Value"), Parameter("String", true));
            var given = new ArrayList { ValuesOf("Guid")[0].ToString().ToUpperInvariant(), ValuesOf("Guid")[2].ToString() };

            Assert.That(await Print(rdl, Records("Guid"), new Hashtable { ["P"] = given }), Is.EquivalentTo(new[] { "h1", "l1", "l2" }));
        }

        #endregion

        /// <summary>Two values are compared for every record, and for every step of a sort.</summary>
        [Test]
        public void AComparison_AllocatesNothing()
        {
            void Check(string name, TypeCode declared, object left, object right, int expected)
            {
                int result = Math.Sign(Filter.ApplyCompare(declared, left, right));     // what the first call sets up is not counted
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 100; i++)
                    result += Math.Sign(Filter.ApplyCompare(declared, left, right));
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.That((result, allocated), Is.EqualTo((101 * expected, 0L)), name);
            }

            foreach (string kind in new[] { "TimeSpan", "Guid", "DateTimeOffset" })
            {
                object[] v = ValuesOf(kind), same = ValuesOf(kind);
                foreach (TypeCode declared in new[] { TypeCode.Object, TypeCode.String })
                {
                    Check($"{kind} {declared}", declared, v[0], v[1], -1);
                    Check($"{kind} {declared}", declared, v[2], v[1], 1);
                    Check($"{kind} {declared}", declared, v[1], same[1], 0);
                }
            }
            Check("a Guid and text", TypeCode.Object, Guid.Parse(Guid1), $"{{{Guid1}}}", 0);
            Check("text and a Guid", TypeCode.String, $"{{{Guid1}}}", Guid.Parse(Guid1), 0);
            Check("a time and text", TypeCode.Object, TimeSpan.FromHours(8), "8:00", 0);
            Check("a moment and text", TypeCode.Object, DateTimeOffset.Parse("2026-01-15T09:00-08:00"), "2026-01-15 09:00", 0);
            Check("a moment and a date", TypeCode.Object, DateTimeOffset.Parse("2026-01-15T09:00-08:00"), new DateTime(2026, 1, 15, 9, 0, 0), 0);
            Check("a date and a moment", TypeCode.DateTime, new DateTime(2026, 1, 15, 9, 0, 0), DateTimeOffset.Parse("2026-01-15T09:00-08:00"), 0);
            Check("text", TypeCode.String, "b", "a", 1);
            Check("whole numbers", TypeCode.Int32, 1, 2, -1);
            Check("decimals", TypeCode.Decimal, 1.0m, 1.00m, 0);
            Check("dates", TypeCode.DateTime, new DateTime(2026, 1, 15), new DateTime(2026, 1, 14), 1);
        }
    }
}
#endif
