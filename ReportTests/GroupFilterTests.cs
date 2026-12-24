using System;
using System.Data;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A Filter on a group keeps or leaves out whole instances of the group. The filters were read
    /// and then never applied, and one with an aggregate, which is what they are mostly for, was
    /// an error. The records of an instance left out still count in the totals around it.
    /// </summary>
    [TestFixture]
    public class GroupFilterTests
    {
        // Region, City, Amount: East is 100 (Ayr 90, Bow 10), West is 20 (Cam 15, Dee 5), Yukon is 50 (Elm).
        private static DataTable Data()
        {
            var t = new DataTable();
            t.Columns.Add("Region", typeof(string));
            t.Columns.Add("City", typeof(string));
            t.Columns.Add("Amount", typeof(double));
            t.Rows.Add("East", "Ayr", 40.0);
            t.Rows.Add("East", "Ayr", 50.0);
            t.Rows.Add("East", "Bow", 10.0);
            t.Rows.Add("West", "Cam", 15.0);
            t.Rows.Add("West", "Dee", 5.0);
            t.Rows.Add("Yukon", "Elm", 50.0);
            return t;
        }

        private static string Filter(string expression, string op, params string[] values) =>
            $"<Filters><Filter><FilterExpression>{expression}</FilterExpression><Operator>{op}</Operator><FilterValues>"
            + string.Concat(values.Select(v => $"<FilterValue>{v}</FilterValue>")) + "</FilterValues></Filter></Filters>";

        private static string Group(string field, string filters) =>
            $"<Grouping Name=\"{field}Group\"><GroupExpressions><GroupExpression>=Fields!{field}.Value</GroupExpression></GroupExpressions>{filters}</Grouping>";

        private static string Box(string name, string value) =>
            $"<ReportItems><Textbox Name=\"{name}\"><Value>{value}</Value></Textbox></ReportItems>";

        private static string Row(string name, string value) =>
            $"<TableRows><TableRow><Height>0.25in</Height><TableCells><TableCell>{Box(name, value)}</TableCell></TableCells></TableRow></TableRows>";

        private static string Report(string items) => $@"<?xml version=""1.0""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <DataSources><DataSource Name=""S""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""D""><Query><DataSourceName>S</DataSourceName><CommandText>x</CommandText></Query>
    <Fields><Field Name=""Region""><DataField>Region</DataField></Field><Field Name=""City""><DataField>City</DataField></Field><Field Name=""Amount""><DataField>Amount</DataField><TypeName>System.Double</TypeName></Field></Fields></DataSet></DataSets>
  <Body><Height>5in</Height><ReportItems>{items}</ReportItems></Body><Width>6in</Width></Report>";

        private static string Table(string regionFilter, string cityFilter = "") => Report($@"
    <Table Name=""T""><DataSetName>D</DataSetName><Top>0in</Top><Left>0in</Left><Width>4in</Width>
      <TableColumns><TableColumn><Width>4in</Width></TableColumn></TableColumns>
      <TableGroups>
        <TableGroup>{Group("Region", regionFilter)}<Header>{Row("R", "=\"[\" &amp; Fields!Region.Value &amp; \" \" &amp; Sum(Fields!Amount.Value) &amp; \"]\"")}</Header></TableGroup>
        <TableGroup>{Group("City", cityFilter)}<Header>{Row("C", "=\"[\" &amp; Fields!City.Value &amp; \"]\"")}</Header></TableGroup>
      </TableGroups>
      <Footer>{Row("Total", "=\"[Total \" &amp; Sum(Fields!Amount.Value) &amp; \"]\"")}</Footer>
    </Table>");

        private static async Task<Report> Load(string rdl)
        {
            RdlEngineConfig.RdlEngineConfigInit();
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            await report.DataSets["D"].SetData(Data());
            await report.RunGetData(null);
            return report;
        }

        private static string Brackets(string text) =>
            string.Join(" ", Regex.Matches(text, @"\[([^\]]+)\]").Select(m => m.Groups[1].Value));

        // What the report prints, in its pages and in HTML, which lay the groups out separately.
        private static async Task<string> Printed(string rdl)
        {
            using var paged = await Load(rdl);
            using Pages pages = await paged.BuildPages();
            string onPages = Brackets(string.Concat(pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>().Select(t => t.Text)));

            using var flowing = await Load(rdl);
            using var memory = new MemoryStreamGen();
            await flowing.RunRender(memory, OutputPresentationType.HTML);
            string html = Regex.Replace(memory.GetText(), "<style.*?</style>|<script.*?</script>|<[^>]+>", "", RegexOptions.Singleline);

            Assert.That(Brackets(html), Is.EqualTo(onPages), "HTML and pages differ");
            return onPages;
        }

        [Test]
        public async Task NoFilter_PrintsEveryGroup()
        {
            Assert.That(await Printed(Table("")), Is.EqualTo("East 100 Ayr Bow West 20 Cam Dee Yukon 50 Elm Total 170"));
        }

        [Test]
        public async Task AFilterOnATotal_LeavesOutWholeGroups_AndTheGrandTotalKeepsThem()
        {
            Assert.That(await Printed(Table(Filter("=Sum(Fields!Amount.Value)", "GreaterThan", "=30"))),
                Is.EqualTo("East 100 Ayr Bow Yukon 50 Elm Total 170"));
        }

        [Test]
        public async Task AFilterOnAField_ReadsTheGroupsOwnValue()
        {
            Assert.That(await Printed(Table(Filter("=Fields!Region.Value", "NotEqual", "East"))),
                Is.EqualTo("West 20 Cam Dee Yukon 50 Elm Total 170"));
        }

        [Test]
        public async Task AFilterOnANestedGroup_IsOverItsOwnInstances_AndTheGroupAroundItStillPrints()
        {
            Assert.That(await Printed(Table("", Filter("=Sum(Fields!Amount.Value)", "GreaterThan", "=20"))),
                Is.EqualTo("East 100 Ayr West 20 Yukon 50 Elm Total 170"));
        }

        [Test]
        public async Task ANestedFilter_CanCompareWithTheGroupAroundIt()
        {
            Assert.That(await Printed(Table("", Filter("=Sum(Fields!Amount.Value) / Sum(Fields!Amount.Value, \"RegionGroup\")", "LessThan", "=0.5"))),
                Is.EqualTo("East 100 Bow West 20 Dee Yukon 50 Total 170"));
        }

        [TestCase("TopN", "=1", "East 100 Ayr Bow Total 170")]
        [TestCase("TopN", "=2", "East 100 Ayr Bow Yukon 50 Elm Total 170")]
        [TestCase("BottomN", "=1", "West 20 Cam Dee Total 170")]
        [TestCase("BottomN", "=9", "East 100 Ayr Bow West 20 Cam Dee Yukon 50 Elm Total 170")]
        [TestCase("TopPercent", "=67", "East 100 Ayr Bow Yukon 50 Elm Total 170")]
        [TestCase("TopN", "=0", "Total 170")]
        public async Task TopAndBottom_CountGroups(string op, string value, string expected)
        {
            Assert.That(await Printed(Table(Filter("=Sum(Fields!Amount.Value)", op, value))), Is.EqualTo(expected));
        }

        [Test]
        public async Task TopN_KeepsTies()
        {
            // Ayr and Bow tie on region; both cities of East are the top of what they are compared by.
            Assert.That(await Printed(Table("", Filter("=Sum(Fields!Amount.Value, \"RegionGroup\")", "TopN", "=1"))),
                Is.EqualTo("East 100 Ayr Bow West 20 Cam Dee Yukon 50 Elm Total 170"));
        }

        [Test]
        public async Task SeveralFilters_AllApply_InOrder()
        {
            string both = Filter("=Sum(Fields!Amount.Value)", "LessThan", "=100").Replace("</Filters>", "")
                + Filter("=Sum(Fields!Amount.Value)", "TopN", "=1").Replace("<Filters>", "");
            Assert.That(await Printed(Table(both)), Is.EqualTo("Yukon 50 Elm Total 170"));
        }

        [Test]
        public async Task AFilterThatLeavesNothing_StillPrintsTheTable()
        {
            Assert.That(await Printed(Table(Filter("=Sum(Fields!Amount.Value)", "GreaterThan", "=999"))), Is.EqualTo("Total 170"));
        }

        [Test]
        public async Task GroupedDetails_AreFiltered()
        {
            string rdl = Report($@"<Table Name=""T""><DataSetName>D</DataSetName><Top>0in</Top><Left>0in</Left><Width>4in</Width>
      <TableColumns><TableColumn><Width>4in</Width></TableColumn></TableColumns>
      <Details>{Row("R", "=\"[\" &amp; Fields!Region.Value &amp; \"]\"")}{Group("Region", Filter("=Sum(Fields!Amount.Value)", "GreaterThanOrEqual", "=50"))}</Details></Table>");
            Assert.That(await Printed(rdl), Is.EqualTo("East Yukon"));
        }

        [Test]
        public async Task AListsGroup_IsFiltered()
        {
            string rdl = Report($@"<List Name=""L""><DataSetName>D</DataSetName><Top>0in</Top><Left>0in</Left><Width>4in</Width><Height>0.3in</Height>
      {Group("Region", Filter("=Sum(Fields!Amount.Value)", "Between", "=40", "=60"))}{Box("R", "=\"[\" &amp; Fields!Region.Value &amp; \" \" &amp; Sum(Fields!Amount.Value) &amp; \"]\"").Replace("<Value>", "<Height>0.25in</Height><Width>3in</Width><Value>")}</List>");
            Assert.That(await Printed(rdl), Is.EqualTo("Yukon 50"));
        }

        private static string Matrix(string regionFilter, string cityFilter) => Report($@"
    <Matrix Name=""M""><DataSetName>D</DataSetName><Top>0in</Top><Left>0in</Left>
      <ColumnGroupings><ColumnGrouping><Height>0.25in</Height><DynamicColumns>{Group("Region", regionFilter)}{Box("CH", "=\"[\" &amp; Fields!Region.Value &amp; \"]\"")}</DynamicColumns></ColumnGrouping></ColumnGroupings>
      <RowGroupings><RowGrouping><Width>1in</Width><DynamicRows>{Group("City", cityFilter)}{Box("RH", "=\"[\" &amp; Fields!City.Value &amp; \"]\"")}</DynamicRows></RowGrouping></RowGroupings>
      <MatrixColumns><MatrixColumn><Width>1in</Width></MatrixColumn></MatrixColumns>
      <MatrixRows><MatrixRow><Height>0.25in</Height><MatrixCells><MatrixCell>{Box("Cell", "=\"[\" &amp; CountRows() &amp; \"]\"")}</MatrixCell></MatrixCells></MatrixRow></MatrixRows>
    </Matrix>");

        [Test]
        public async Task AMatrixsGroups_AreFilteredOnBothAxes()
        {
            string over30 = Filter("=Sum(Fields!Amount.Value)", "GreaterThan", "=30");
            Assert.That(await Printed(Matrix("", "")), Is.EqualTo("East West Yukon Ayr 2 0 0 Bow 1 0 0 Cam 0 1 0 Dee 0 1 0 Elm 0 0 1"));
            Assert.That(await Printed(Matrix(over30, over30)), Is.EqualTo("East Yukon Ayr 2 0 Elm 0 1"));
        }

        [Test]
        public async Task AMatrixWithEveryGroupLeftOut_Renders()
        {
            string none = Filter("=Sum(Fields!Amount.Value)", "GreaterThan", "=999");
            Assert.That(await Printed(Matrix(none, "")), Is.EqualTo("Ayr Bow Cam Dee Elm"));
            Assert.That(await Printed(Matrix("", none)), Is.EqualTo("East West Yukon"));
            Assert.That(await Printed(Matrix(none, none)), Is.Empty);
        }

        [Test]
        public async Task ATablixGroup_IsFiltered()
        {
            string rdl = $@"<?xml version=""1.0""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition"">
  <DataSources><DataSource Name=""S""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""D""><Query><DataSourceName>S</DataSourceName><CommandText>x</CommandText></Query>
    <Fields><Field Name=""Region""><DataField>Region</DataField></Field><Field Name=""City""><DataField>City</DataField></Field><Field Name=""Amount""><DataField>Amount</DataField></Field></Fields></DataSet></DataSets>
  <Body><Height>5in</Height><ReportItems><Tablix Name=""T""><DataSetName>D</DataSetName><Top>0in</Top><Left>0in</Left><Width>4in</Width><Height>0.5in</Height>
    <TablixBody><TablixColumns><TablixColumn><Width>4in</Width></TablixColumn></TablixColumns><TablixRows>
      <TablixRow><Height>0.25in</Height><TablixCells><TablixCell><CellContents><Textbox Name=""R""><Paragraphs><Paragraph><TextRuns><TextRun><Value>=""["" &amp; Fields!Region.Value &amp; ""]""</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow>
      <TablixRow><Height>0.25in</Height><TablixCells><TablixCell><CellContents><Textbox Name=""C""><Paragraphs><Paragraph><TextRuns><TextRun><Value>=""["" &amp; Fields!City.Value &amp; ""]""</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow>
    </TablixRows></TablixBody>
    <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
    <TablixRowHierarchy><TablixMembers><TablixMember>
      <Group Name=""RegionGroup""><GroupExpressions><GroupExpression>=Fields!Region.Value</GroupExpression></GroupExpressions>{Filter("=Sum(Fields!Amount.Value)", "LessThan", "=30")}</Group>
      <TablixMembers><TablixMember /><TablixMember><Group Name=""Details"" /></TablixMember></TablixMembers>
    </TablixMember></TablixMembers></TablixRowHierarchy>
  </Tablix></ReportItems></Body><Width>6in</Width></Report>";
            Assert.That(await Printed(rdl), Is.EqualTo("West Cam Dee"));
        }

        private static string Chart(string filter) => Report($@"<Chart Name=""Ch""><DataSetName>D</DataSetName><Type>Column</Type><Subtype>Plain</Subtype>
      <Top>0in</Top><Left>0in</Left><Height>3in</Height><Width>5in</Width>
      <CategoryGroupings><CategoryGrouping><DynamicCategories>{Group("Region", filter)}<Label>=Fields!Region.Value</Label></DynamicCategories></CategoryGrouping></CategoryGroupings>
      <ChartData><ChartSeries><DataPoints><DataPoint><DataValues><DataValue><Value>=Sum(Fields!Amount.Value)</Value></DataValue></DataValues></DataPoint></DataPoints></ChartSeries></ChartData></Chart>");

        [Test]
        public async Task AChartsCategories_AreFiltered()
        {
            async Task<string> Picture(string rdl)
            {
                using var report = await Load(rdl);
                using Pages pages = await report.BuildPages();
                var image = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageImage>().Single();
                Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                    string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
                return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(image.GetImageData()));
            }

            string all = await Picture(Chart(""));
            string some = await Picture(Chart(Filter("=Sum(Fields!Amount.Value)", "GreaterThan", "=30")));
            string same = await Picture(Chart(Filter("=Sum(Fields!Amount.Value)", "GreaterThan", "=1")));
            Assert.That(some, Is.Not.EqualTo(all));
            Assert.That(same, Is.EqualTo(all));
            // no category is left: an empty chart, not an error
            Assert.That(await Picture(Chart(Filter("=Sum(Fields!Amount.Value)", "GreaterThan", "=999"))), Is.Not.EqualTo(all));
        }
    }
}
