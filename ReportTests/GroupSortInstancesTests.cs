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
    /// A group's Sorting puts its instances in order, and nothing else: each instance is printed once,
    /// with all its records, also where the sort is by a field that varies within it. The sort takes the
    /// value of the instance's first record in data order. The records inside are in the order of the
    /// Details' own Sorting, else in data order.
    /// </summary>
    [TestFixture("2005", true)]
    [TestFixture("2008", true)]
    [TestFixture("2008", false)]
    public class GroupSortInstancesTests
    {
        private readonly bool _is2008;
        private readonly bool _native;

        public GroupSortInstancesTests(string rdl, bool nativeTablix)
        {
            _is2008 = rdl == "2008";
            _native = nativeTablix;
        }

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        #region The report

        private const string Odd = "Fields!N.Value Mod 2";
        private const string Totals = "\" n \" &amp; Count(Fields!N.Value) &amp; \" s \" &amp; Sum(Fields!N.Value)";
        private const string OddLine = "=\"odd \" &amp; (Fields!N.Value Mod 2) &amp; " + Totals;
        private const string KeyLine = "=\"key \" &amp; Fields!K.Value &amp; " + Totals;

        private sealed record SortOn(string Expression, bool Descending = false);

        // A table group with a header line, and what the details print, grouped or not.
        private sealed record Group(string Name, string Expression, string Line, params SortOn[] Sorts);

        private sealed record Rows(string Line, string GroupExpression, params SortOn[] Sorts);

        private static readonly Rows Records = new("=Fields!N.Value", null);

        private static Rows GroupedDetails(params SortOn[] sorts) => new(OddLine, Odd, sorts);

        private static Group ByOdd(params SortOn[] sorts) => new("ByOdd", Odd, OddLine, sorts);

        private static Group ByKey(params SortOn[] sorts) => new("ByKey", "Fields!K.Value", KeyLine, sorts);

        private static SortOn Up(string expression) => new(expression);

        private static SortOn Down(string expression) => new(expression, true);

        private string Report(string item) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/{(_is2008 ? "2008" : "2005")}/01/reportdefinition"">
  <Width>200pt</Width>
  <PageHeight>800pt</PageHeight><PageWidth>300pt</PageWidth>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      <Field Name=""K""><DataField>K</DataField></Field>
      <Field Name=""N""><DataField>N</DataField><TypeName>Int32</TypeName></Field>
      <Field Name=""Rank""><DataField>Rank</DataField><TypeName>Int32</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>{item}</ReportItems></Body>
</Report>";

        private static string Textbox(string name, string value, string more = "") =>
            $@"<Textbox Name=""{name}""><Value>{value}</Value>{more}</Textbox>";

        private string Table(Rows details, params Group[] groups) => Table("", details, groups);

        private string Table(string title, Rows details, params Group[] groups) =>
            Report(_is2008 ? Tablix(title, details, groups) : Table2005(title, details, groups));

        private static string Grouping(string name, string expression) =>
            $@"<Grouping Name=""{name}""><GroupExpressions><GroupExpression>={expression}</GroupExpression></GroupExpressions></Grouping>";

        private static string Sorting(SortOn[] sorts) => sorts.Length == 0 ? "" : "<Sorting>" + string.Concat(sorts.Select(s =>
            $"<SortBy><SortExpression>={s.Expression}</SortExpression><Direction>{(s.Descending ? "Descending" : "Ascending")}</Direction></SortBy>")) + "</Sorting>";

        private static string Table2005(string title, Rows details, Group[] groups)
        {
            string Rows(string item) => $"<TableRows><TableRow><Height>10pt</Height><TableCells><TableCell><ReportItems>{item}</ReportItems></TableCell></TableCells></TableRow></TableRows>";
            string tableGroups = string.Concat(groups.Select(g =>
                $"<TableGroup>{Grouping(g.Name, g.Expression)}{Sorting(g.Sorts)}<Header>{Rows(Textbox(g.Name + "Line", g.Line))}</Header></TableGroup>"));
            return $@"<Table Name=""T""><DataSetName>Data</DataSetName>
              <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>
              {(title == "" ? "" : $"<Header>{Rows(title)}</Header>")}
              {(tableGroups == "" ? "" : $"<TableGroups>{tableGroups}</TableGroups>")}
              <Details>{(details.GroupExpression == null ? "" : Grouping("ByDetails", details.GroupExpression))}{Sorting(details.Sorts)}{Rows(Textbox("Line", details.Line))}</Details>
            </Table>";
        }

        private static string Tablix(string title, Rows details, Group[] groups)
        {
            string Group(string name, string expression) => expression == null ? $@"<Group Name=""{name}"" />"
                : $@"<Group Name=""{name}""><GroupExpressions><GroupExpression>={expression}</GroupExpression></GroupExpressions></Group>";
            string Sorts(SortOn[] sorts) => sorts.Length == 0 ? "" : "<SortExpressions>" + string.Concat(sorts.Select(s =>
                $"<SortExpression><Value>={s.Expression}</Value><Direction>{(s.Descending ? "Descending" : "Ascending")}</Direction></SortExpression>")) + "</SortExpressions>";

            string members = $"<TablixMember>{Group("ByDetails", details.GroupExpression)}{Sorts(details.Sorts)}</TablixMember>";
            foreach (Group g in Enumerable.Reverse(groups))
                members = $"<TablixMember>{Group(g.Name, g.Expression)}{Sorts(g.Sorts)}<TablixMembers><TablixMember><KeepWithGroup>After</KeepWithGroup></TablixMember>{members}</TablixMembers></TablixMember>";
            if (title != "")
                members = "<TablixMember><KeepWithGroup>After</KeepWithGroup></TablixMember>" + members;

            var rows = new[] { title }.Where(t => t != "")
                .Concat(groups.Select(g => Textbox(g.Name + "Line", g.Line))).Append(Textbox("Line", details.Line))
                .Select(item => $"<TablixRow><Height>10pt</Height><TablixCells><TablixCell><CellContents>{item}</CellContents></TablixCell></TablixCells></TablixRow>");
            return $@"<Tablix Name=""T""><DataSetName>Data</DataSetName>
              <TablixBody>
                <TablixColumns><TablixColumn><Width>200pt</Width></TablixColumn></TablixColumns>
                <TablixRows>{string.Concat(rows)}</TablixRows>
              </TablixBody>
              <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
              <TablixRowHierarchy><TablixMembers>{members}</TablixMembers></TablixRowHierarchy>
            </Tablix>";
        }

        private async Task<Report> Load(string rdl, IEnumerable<(string Key, int Number, int Rank)> records)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4), string.Join(" | ", report.ErrorItems?.Cast<string>() ?? Array.Empty<string>()));
            var table = new DataTable();
            table.Columns.Add("K", typeof(string));
            table.Columns.Add("N", typeof(int));
            table.Columns.Add("Rank", typeof(int));
            foreach (var r in records)
                table.Rows.Add(r.Key, r.Number, r.Rank);
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);
            return report;
        }

        private static async Task<string[]> Lines(Report report)
        {
            Pages pages = await report.BuildPages();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4), string.Join(" | ", report.ErrorItems?.Cast<string>() ?? Array.Empty<string>()));
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>().OfType<PageText>().OrderBy(t => t.Y)).Select(t => t.Text).ToArray();
        }

        private async Task<string[]> Lines(string rdl, IEnumerable<(string, int, int)> records)
        {
            using var report = await Load(rdl, records);
            return await Lines(report);
        }

        private static IEnumerable<(string, int, int)> Numbers(params int[] numbers) => numbers.Select(n => ("a", n, 0));

        // Two keys, whose numbers overlap.
        private static readonly (string, int, int)[] TwoKeys =
            { ("a", 1, 0), ("b", 4, 0), ("a", 5, 0), ("a", 2, 0), ("b", 9, 0), ("b", 6, 0), ("a", 7, 0), ("b", 3, 0) };

        #endregion

        [Test]
        public async Task A_table_group_sorted_by_a_field_that_varies_in_it_prints_each_instance_once()
        {
            // By the first record of each: 2 of the even ones, 1 of the odd ones.
            Assert.That(await Lines(Table(Records, ByOdd(Down("Fields!N.Value"))), Numbers(1, 5, 7, 2, 0)),
                Is.EqualTo(new[] { "odd 0 n 2 s 2", "2", "0", "odd 1 n 3 s 13", "1", "5", "7" }));

            Assert.That(await Lines(Table(Records, ByOdd(Up("Fields!N.Value"))), Numbers(1, 5, 7, 2, 0)),
                Is.EqualTo(new[] { "odd 1 n 3 s 13", "1", "5", "7", "odd 0 n 2 s 2", "2", "0" }));
        }

        [Test]
        public async Task Grouped_details_sorted_by_a_field_that_varies_in_them_print_each_instance_once()
        {
            Assert.That(await Lines(Table(GroupedDetails(Down("Fields!N.Value"))), Numbers(1, 5, 7, 2, 0)),
                Is.EqualTo(new[] { "odd 0 n 2 s 2", "odd 1 n 3 s 13" }));

            Assert.That(await Lines(Table(GroupedDetails(Up("Fields!N.Value"))), Numbers(1, 5, 7, 2, 0)),
                Is.EqualTo(new[] { "odd 1 n 3 s 13", "odd 0 n 2 s 2" }));
        }

        [Test]
        public async Task An_inner_group_is_whole_in_each_instance_of_the_outer_one()
        {
            string[] expected =
            {
                "key a n 4 s 15", "odd 0 n 1 s 2", "2", "odd 1 n 3 s 13", "1", "5", "7",
                "key b n 4 s 22", "odd 1 n 2 s 12", "9", "3", "odd 0 n 2 s 10", "4", "6",
            };
            Assert.That(await Lines(Table(Records, ByKey(), ByOdd(Down("Fields!N.Value"))), TwoKeys), Is.EqualTo(expected));
        }

        // The outer group's records are sorted by its field no more than its instances are.
        [Test]
        public async Task An_inner_group_is_whole_where_the_outer_ones_sort_varies()
        {
            string[] expected =
            {
                "key b n 4 s 22", "odd 0 n 2 s 10", "4", "6", "odd 1 n 2 s 12", "9", "3",
                "key a n 4 s 15", "odd 0 n 1 s 2", "2", "odd 1 n 3 s 13", "1", "5", "7",
            };
            Assert.That(await Lines(Table(Records, ByKey(Down("Fields!N.Value")), ByOdd()), TwoKeys), Is.EqualTo(expected));
        }

        [Test]
        public async Task Both_groups_are_whole_where_the_sort_of_each_varies()
        {
            string[] expected =
            {
                "key b n 4 s 22", "odd 1 n 2 s 12", "9", "3", "odd 0 n 2 s 10", "4", "6",
                "key a n 4 s 15", "odd 0 n 1 s 2", "2", "odd 1 n 3 s 13", "1", "5", "7",
            };
            Assert.That(await Lines(Table(Records, ByKey(Down("Fields!N.Value")), ByOdd(Down("Fields!N.Value"))), TwoKeys), Is.EqualTo(expected));
        }

        [Test]
        public async Task Grouped_details_are_whole_in_each_instance_of_a_table_group()
        {
            string rdl = Table(GroupedDetails(Down("Fields!N.Value")), ByKey(Down("Fields!N.Value")));

            Assert.That(await Lines(rdl, TwoKeys), Is.EqualTo(new[]
            {
                "key b n 4 s 22", "odd 1 n 2 s 12", "odd 0 n 2 s 10",
                "key a n 4 s 15", "odd 0 n 1 s 2", "odd 1 n 3 s 13",
            }));
        }

        [Test]
        public async Task The_details_own_sort_orders_the_records_of_an_instance()
        {
            var descending = new Rows("=Fields!N.Value", null, Down("Fields!N.Value"));

            // The instances still go by the first record in the data, 1 and 2, not by the first printed.
            Assert.That(await Lines(Table(descending, ByOdd(Up("Fields!N.Value"))), Numbers(1, 5, 7, 2, 8)),
                Is.EqualTo(new[] { "odd 1 n 3 s 13", "7", "5", "1", "odd 0 n 2 s 10", "8", "2" }));
        }

        // The sort leaves the instances whole here, and the records are in data order all the same.
        [Test]
        public async Task The_records_of_an_instance_are_not_sorted_by_the_groups_sort()
        {
            var records = new[] { ("b", 9, 0), ("a", 3, 0), ("b", 8, 0), ("a", 1, 0), ("a", 2, 0) };

            Assert.That(await Lines(Table(Records, ByKey(Up("Fields!N.Value"))), records),
                Is.EqualTo(new[] { "key a n 3 s 6", "3", "1", "2", "key b n 2 s 17", "9", "8" }));
        }

        [Test]
        public async Task A_sort_that_does_not_vary_in_the_group_orders_its_instances()
        {
            // Rank is one value for each key, and the same for b and c: the group's own value decides there.
            var records = new[] { ("c", 1, 2), ("a", 2, 1), ("b", 3, 2), ("d", 4, 3), ("c", 5, 2), ("b", 6, 2) };
            string[] expected = { "key d n 1 s 4", "key b n 2 s 9", "key c n 2 s 6", "key a n 1 s 2" };

            Assert.That((await Lines(Table(Records, ByKey(Down("Fields!Rank.Value"))), records)).Where(l => l.StartsWith("key")), Is.EqualTo(expected));
            Assert.That(await Lines(Table(new Rows(KeyLine, "Fields!K.Value", Down("Fields!Rank.Value"))), records), Is.EqualTo(expected));
            Assert.That(await Lines(Table(new Rows(KeyLine, "Fields!K.Value", Down("Fields!K.Value"))), records),
                Is.EqualTo(new[] { "key d n 1 s 4", "key c n 2 s 6", "key b n 2 s 9", "key a n 1 s 2" }));
        }

        [Test]
        public async Task A_sort_by_an_aggregate_is_over_the_whole_instance()
        {
            Assert.That(await Lines(Table(Records, ByOdd(Down("Sum(Fields!N.Value)"))), Numbers(2, 1, 0, 5, 7)),
                Is.EqualTo(new[] { "odd 1 n 3 s 13", "1", "5", "7", "odd 0 n 2 s 2", "2", "0" }));
            Assert.That(await Lines(Table(GroupedDetails(Up("Count(Fields!N.Value)"))), Numbers(1, 5, 7, 2, 0)),
                Is.EqualTo(new[] { "odd 0 n 2 s 2", "odd 1 n 3 s 13" }));
        }

        [Test]
        public async Task An_aggregate_sort_inside_a_group_whose_sort_varies_is_over_the_whole_instance()
        {
            string rdl = Table(GroupedDetails(Down("Sum(Fields!N.Value)")), ByKey(Down("Fields!N.Value")));

            Assert.That(await Lines(rdl, TwoKeys), Is.EqualTo(new[]
            {
                "key b n 4 s 22", "odd 1 n 2 s 12", "odd 0 n 2 s 10",
                "key a n 4 s 15", "odd 1 n 3 s 13", "odd 0 n 1 s 2",
            }));
        }

        // The larger part of the outer group first where that totals over 50, the smaller one elsewhere.
        [Test]
        public async Task An_inner_sort_can_read_a_total_of_the_outer_instance([Values] bool outerSorted)
        {
            var records = new[] { ("a", 1, 0), ("a", 4, 0), ("b", 100, 0), ("b", 31, 0), ("c", 3, 0), ("c", 8, 0) };
            var sort = Up("IIf(Sum(Fields!N.Value, \"ByKey\") &gt; 50, -1, 1) * Sum(Fields!N.Value)");
            Group outer = outerSorted ? ByKey(Up("Fields!K.Value"), Up("Sum(Fields!N.Value)")) : ByKey();

            Assert.That((await Lines(Table(Records, outer, ByOdd(sort)), records)).Where(l => l.Contains(' ')), Is.EqualTo(new[]
            {
                "key a n 2 s 5", "odd 1 n 1 s 1", "odd 0 n 1 s 4",
                "key b n 2 s 131", "odd 0 n 1 s 100", "odd 1 n 1 s 31",
                "key c n 2 s 11", "odd 1 n 1 s 3", "odd 0 n 1 s 8",
            }));
        }

        [Test]
        public async Task A_field_that_varies_and_an_aggregate_sort_together()
        {
            // Both instances start with 3; the larger total goes first.
            var records = new[] { ("a", 3, 0), ("b", 3, 0), ("a", 1, 0), ("b", 8, 0), ("a", 9, 0) };
            var details = new Rows(KeyLine, "Fields!K.Value", Up("Fields!N.Value"), Down("Sum(Fields!N.Value)"));

            Assert.That(await Lines(Table(details), records), Is.EqualTo(new[] { "key a n 3 s 13", "key b n 2 s 11" }));

            details = new Rows(KeyLine, "Fields!K.Value", Up("Fields!N.Value"), Up("Sum(Fields!N.Value)"));
            Assert.That(await Lines(Table(details), records), Is.EqualTo(new[] { "key b n 2 s 11", "key a n 3 s 13" }));
        }

        [Test]
        public async Task Functions_that_read_the_rows_in_turn_follow_the_printed_order()
        {
            var numbered = new Rows("=RowNumber(\"T\") &amp; \": \" &amp; Fields!N.Value &amp; \" of \" &amp; RunningValue(Fields!N.Value, Sum, \"T\")", null);

            Assert.That((await Lines(Table(numbered, ByOdd(Down("Fields!N.Value"))), Numbers(1, 5, 7, 2, 0))).Where(l => l.Contains(':')),
                Is.EqualTo(new[] { "1: 2 of 2", "2: 0 of 2", "3: 1 of 3", "4: 5 of 8", "5: 7 of 15" }));
        }

        // An interactive sort on a group is one of its sorts, and goes ahead of its own.
        [Test]
        public async Task An_interactive_sort_by_a_field_that_varies_keeps_the_instances_whole()
        {
            string title = Textbox("Sort", "TITLE", "<UserSort><SortExpression>=Fields!N.Value</SortExpression><SortExpressionScope>ByOdd</SortExpressionScope></UserSort>");
            using var report = await Load(Table(title, Records, ByOdd()), Numbers(1, 5, 7, 2, 0));

            string[] odd = { "odd 1 n 3 s 13", "1", "5", "7" }, even = { "odd 0 n 2 s 2", "2", "0" };
            Assert.That(await Lines(report), Is.EqualTo(new[] { "TITLE" }.Concat(even).Concat(odd)), "not sorted: by the group's value");

            report.ToggleUserSort("Sort");
            Assert.That(await Lines(report), Is.EqualTo(new[] { "TITLE" }.Concat(odd).Concat(even)));

            report.ToggleUserSort("Sort");
            Assert.That(await Lines(report), Is.EqualTo(new[] { "TITLE" }.Concat(even).Concat(odd)));
        }

        // One on the detail rows sorts them inside each instance, which stays where it was.
        [Test]
        public async Task An_interactive_sort_on_the_details_keeps_the_instances_whole()
        {
            string title = Textbox("Sort", "TITLE", "<UserSort><SortExpression>=Fields!N.Value</SortExpression></UserSort>");
            using var report = await Load(Table(title, Records, ByOdd(Up("Fields!N.Value"))), Numbers(5, 1, 7, 6, 0));

            Assert.That(await Lines(report), Is.EqualTo(new[] { "TITLE", "odd 1 n 3 s 13", "5", "1", "7", "odd 0 n 2 s 6", "6", "0" }));

            report.ToggleUserSort("Sort");
            Assert.That(await Lines(report), Is.EqualTo(new[] { "TITLE", "odd 1 n 3 s 13", "1", "5", "7", "odd 0 n 2 s 6", "0", "6" }));
        }

        // A List with a Grouping forms its instances as a table does. RDL 2008 has none.
        [Test]
        public async Task A_grouped_list_prints_each_instance_once()
        {
            if (_is2008)
                Assert.Ignore("2005 only");
            string List(string direction) => Report($@"<List Name=""L""><DataSetName>Data</DataSetName><Width>200pt</Width><Height>10pt</Height>
              {Grouping("ByOdd", Odd)}<Sorting><SortBy><SortExpression>=Fields!N.Value</SortExpression><Direction>{direction}</Direction></SortBy></Sorting>
              <ReportItems>{Textbox("Line", OddLine)}</ReportItems></List>");

            Assert.That(await Lines(List("Descending"), Numbers(1, 5, 7, 2, 0)), Is.EqualTo(new[] { "odd 0 n 2 s 2", "odd 1 n 3 s 13" }));
            Assert.That(await Lines(List("Ascending"), Numbers(1, 5, 7, 2, 0)), Is.EqualTo(new[] { "odd 1 n 3 s 13", "odd 0 n 2 s 2" }));
        }

        // A recursive group finds its children by the parent's value, so a sort orders the children of
        // each parent. N is the record's number, Rank its parent's.
        [TestCase("Details", "", "1 5 9 2 3 4")]
        [TestCase("Details", "Ascending", "1 5 9 2 4 3")]
        [TestCase("Details", "Descending", "1 2 3 4 5 9")]
        [TestCase("TableGroup", "", "1 5 9 2 3 4")]
        [TestCase("TableGroup", "Ascending", "1 5 9 2 4 3")]
        [TestCase("TableGroup", "Descending", "1 2 3 4 5 9")]
        public async Task A_recursive_group_sorts_the_children_of_each_parent(string on, string direction, string expected)
        {
            if (_is2008)
                Assert.Ignore("2005 only");
            var records = new[] { ("z", 3, 2), ("d", 5, 1), ("c", 9, 5), ("m", 1, 0), ("y", 4, 2), ("x", 2, 1) };
            string grouping = @"<Grouping Name=""Tree""><GroupExpressions><GroupExpression>=Fields!N.Value</GroupExpression></GroupExpressions><Parent>=Fields!Rank.Value</Parent></Grouping>"
                + (direction == "" ? "" : $"<Sorting><SortBy><SortExpression>=Fields!K.Value</SortExpression><Direction>{direction}</Direction></SortBy></Sorting>");
            string rows = $"<TableRows><TableRow><Height>10pt</Height><TableCells><TableCell><ReportItems>{Textbox("Line", "=Fields!N.Value")}</ReportItems></TableCell></TableCells></TableRow></TableRows>";
            string table = on == "Details" ? $"<Details>{grouping}{rows}</Details>"
                : $"<TableGroups><TableGroup>{grouping}</TableGroup></TableGroups><Details>{rows}</Details>";

            var lines = await Lines(Report($@"<Table Name=""T""><DataSetName>Data</DataSetName>
              <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>{table}</Table>"), records);

            Assert.That(string.Join(" ", lines), Is.EqualTo(expected));
        }
    }
}
#endif
