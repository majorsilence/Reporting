#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A data region in a table's cell has the rows that the cell is printed for, whatever the table itself
    /// is in: the record in the details, the instance in a group's header or footer or in details that are
    /// grouped, all the table's rows in its own header and footer. Where the table was in a List, a group's
    /// header or a matrix cell, its details printed the rows of that again for each record, and in a table
    /// with groups they and its header and footer had the rows of one of those.
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class RegionsInTableCellsTests
    {
        private const string Ns2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        private readonly bool _native;

        public RegionsInTableCellsTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        #region The report

        /// <summary>The row of the table that holds the region.</summary>
        public enum Cell { Header, GroupHeader, Details, GroupedDetails, GroupFooter, Footer }

        public enum Region { Table, Matrix, List, Chart }

        /// <summary>What the table is in, printed for each name.</summary>
        public enum Around { List, OneCellTablix, GroupHeader, MatrixCell }

        private static readonly Region[] WithText = { Region.Table, Region.Matrix, Region.List };

        private static string Text(string name, string value, string place = "") => $@"<Textbox Name=""{name}"">{place}<Value>{value}</Value></Textbox>";

        private static string Each(IEnumerable<string> items, string before, string after) => string.Concat(items.Select(i => before + i + after));

        private static string Group(string name, string field) =>
            $@"<Grouping Name=""{name}""><GroupExpressions><GroupExpression>=Fields!{field}.Value</GroupExpression></GroupExpressions></Grouping>";

        private static string Rows(params string[] cells) =>
            $"<TableRows><TableRow><Height>20pt</Height><TableCells>{Each(cells, "<TableCell><ReportItems>", "</ReportItems></TableCell>")}</TableCells></TableRow></TableRows>";

        private static string Columns(params int[] widths) => $"<TableColumns>{Each(widths.Select(w => $"<Width>{w}pt</Width>"), "<TableColumn>", "</TableColumn>")}</TableColumns>";

        private static string TablixRow(params string[] cells) =>
            $"<TablixRow><Height>20pt</Height><TablixCells>{Each(cells, "<TablixCell><CellContents>", "</CellContents></TablixCell>")}</TablixCells></TablixRow>";

        private static string Tablix(string name, string rows, string rowMembers, string elements, params int[] columns) => $@"<Tablix Name=""{name}"">
              <TablixBody><TablixColumns>{Each(columns.Select(c => $"<Width>{c}pt</Width>"), "<TablixColumn>", "</TablixColumn>")}</TablixColumns><TablixRows>{rows}</TablixRows></TablixBody>
              <TablixColumnHierarchy><TablixMembers>{Each(columns.Select(_ => ""), "<TablixMember>", "</TablixMember>")}</TablixMembers></TablixColumnHierarchy>
              <TablixRowHierarchy><TablixMembers>{rowMembers}</TablixMembers></TablixRowHierarchy>{elements}
            </Tablix>";

        // Prints "v" and the number of each of its rows.
        private static string Item(Region region, string ns, string elements)
        {
            string value = Text("Value", "=\"v\" &amp; Fields!Number.Value", "<Height>10pt</Height><Width>50pt</Width>");
            bool is2008 = ns == Ns2008;
            switch (region)
            {
                case Region.Table:
                    return is2008
                        ? Tablix("R", TablixRow(value), @"<TablixMember><Group Name=""RDetails"" /></TablixMember>", elements, 50)
                        : $@"<Table Name=""R"">{elements}{Columns(50)}<Details>{Rows(value)}</Details></Table>";
                case Region.Matrix when !is2008:
                    return $@"<Matrix Name=""R"">{elements}
                        <ColumnGroupings><ColumnGrouping><Height>10pt</Height><DynamicColumns>{Group("RColumn", "Name")}<ReportItems>{Text("RName", "=Fields!Name.Value")}</ReportItems></DynamicColumns></ColumnGrouping></ColumnGroupings>
                        <RowGroupings><RowGrouping><Width>20pt</Width><DynamicRows>{Group("RRow", "Number")}<ReportItems>{Text("RNumber", "=Fields!Number.Value")}</ReportItems></DynamicRows></RowGrouping></RowGroupings>
                        <MatrixColumns><MatrixColumn><Width>50pt</Width></MatrixColumn></MatrixColumns>
                        <MatrixRows><MatrixRow><Height>10pt</Height><MatrixCells><MatrixCell><ReportItems>{Text("Value", "=\"v\" &amp; Sum(Fields!Number.Value)")}</ReportItems></MatrixCell></MatrixCells></MatrixRow></MatrixRows>
                      </Matrix>";
                case Region.Matrix:
                    return $@"<Tablix Name=""R""><TablixBody><TablixColumns><TablixColumn><Width>50pt</Width></TablixColumn></TablixColumns><TablixRows>{TablixRow(Text("Value", "=\"v\" &amp; Sum(Fields!Number.Value)"))}</TablixRows></TablixBody>
                        <TablixColumnHierarchy><TablixMembers><TablixMember>{Group("RColumn", "Name").Replace("Grouping", "Group")}<TablixHeader><Size>10pt</Size><CellContents>{Text("RName", "=Fields!Name.Value")}</CellContents></TablixHeader></TablixMember></TablixMembers></TablixColumnHierarchy>
                        <TablixRowHierarchy><TablixMembers><TablixMember>{Group("RRow", "Number").Replace("Grouping", "Group")}<TablixHeader><Size>20pt</Size><CellContents>{Text("RNumber", "=Fields!Number.Value")}</CellContents></TablixHeader></TablixMember></TablixMembers></TablixRowHierarchy>{elements}
                      </Tablix>";
                case Region.List:
                    return is2008
                        ? Tablix("R", TablixRow($@"<Rectangle Name=""Card""><ReportItems>{value}</ReportItems></Rectangle>"), @"<TablixMember><Group Name=""RDetails"" /></TablixMember>", elements, 50)
                        : $@"<List Name=""R"">{elements}<Height>10pt</Height><ReportItems>{value}</ReportItems></List>";
                case Region.Chart when !is2008:
                    return $@"<Chart Name=""R"">{elements}<Type>Column</Type><Subtype>Plain</Subtype>
                        <CategoryGroupings><CategoryGrouping><DynamicCategories>{Group("RCategory", "Number")}</DynamicCategories></CategoryGrouping></CategoryGroupings>
                        <ChartData><ChartSeries><DataPoints><DataPoint><DataValues><DataValue><Value>=Sum(Fields!Number.Value)</Value></DataValue></DataValues></DataPoint></DataPoints></ChartSeries></ChartData>
                      </Chart>";
                default:
                    return $@"<Chart Name=""R"">{elements}
                        <ChartCategoryHierarchy><ChartMembers><ChartMember>{Group("RCategory", "Number").Replace("Grouping", "Group")}<Label>=Fields!Number.Value</Label></ChartMember></ChartMembers></ChartCategoryHierarchy>
                        <ChartSeriesHierarchy><ChartMembers><ChartMember><Label>Sum</Label></ChartMember></ChartMembers></ChartSeriesHierarchy>
                        <ChartData><ChartSeriesCollection><ChartSeries Name=""S""><ChartDataPoints><ChartDataPoint><ChartDataPointValues><Y>=Sum(Fields!Number.Value)</Y></ChartDataPointValues></ChartDataPoint></ChartDataPoints><Type>Column</Type></ChartSeries></ChartSeriesCollection></ChartData>
                        <ChartAreas><ChartArea Name=""Default"" /></ChartAreas>
                      </Chart>";
            }
        }

        // A table with a row of each sort, or without a group; every row says which it is, and one holds the region.
        private static string Table(string ns, Cell cell, bool groups, string item, string elements)
        {
            string Region(Cell c) => c == cell ? item : Text("No" + c, "");
            string[] Line(Cell c, string says) => new[] { Text("Is" + c, says), Region(c) };
            string[] header = Line(Cell.Header, "header"), footer = Line(Cell.Footer, "footer"),
                groupHeader = Line(Cell.GroupHeader, "=\"kind \" &amp; Fields!Kind.Value"), groupFooter = Line(Cell.GroupFooter, "=\"end \" &amp; Fields!Kind.Value"),
                details = cell == Cell.GroupedDetails ? Line(cell, "=\"kind \" &amp; Fields!Kind.Value") : Line(Cell.Details, "=\"row \" &amp; Fields!Number.Value");

            if (ns == Ns2005)
                return $@"<Table Name=""T"">{elements}{Columns(50, 80)}
                      <Header>{Rows(header)}</Header>
                      {(groups ? $"<TableGroups><TableGroup>{Group("ByKind", "Kind")}<Header>{Rows(groupHeader)}</Header><Footer>{Rows(groupFooter)}</Footer></TableGroup></TableGroups>" : "")}
                      <Details>{Rows(details)}{(cell == Cell.GroupedDetails ? Group("ByKind", "Kind") : "")}</Details>
                      <Footer>{Rows(footer)}</Footer>
                    </Table>";

            string byKind = Group("ByKind", "Kind").Replace("Grouping", "Group"), record = @"<TablixMember><Group Name=""Record"" /></TablixMember>";
            string inside = cell == Cell.GroupedDetails ? $"<TablixMember>{byKind}</TablixMember>"
                : groups ? $"<TablixMember>{byKind}<TablixMembers><TablixMember />{record}<TablixMember /></TablixMembers></TablixMember>" : record;
            return Tablix("T", TablixRow(header) + (groups ? TablixRow(groupHeader) : "") + TablixRow(details) + (groups ? TablixRow(groupFooter) : "") + TablixRow(footer),
                $"<TablixMember />{inside}<TablixMember />", elements, 50, 80);
        }

        private const string Data = "<DataSetName>Data</DataSetName>";

        // The table for each name, in what is around it; by itself, for all the records, in nothing.
        private static string Report(Around around, Cell cell, bool groups, Region region, bool alone = false, string regionElements = "", string tableElements = "", int pageHeight = 3000)
        {
            string ns = around == Around.OneCellTablix ? Ns2008 : Ns2005;
            string table = Table(ns, cell, groups, Item(region, ns, regionElements), alone ? Data + tableElements : tableElements);
            string items = alone ? table : around switch
            {
                Around.List => $@"<List Name=""L"">{Data}<Width>150pt</Width><Height>20pt</Height>{Group("ByName", "Name")}<ReportItems>{table}</ReportItems></List>",
                Around.OneCellTablix => Tablix("L", TablixRow($@"<Rectangle Name=""LCard""><ReportItems>{table}</ReportItems></Rectangle>"),
                    $"<TablixMember>{Group("ByName", "Name").Replace("Grouping", "Group")}</TablixMember>", Data, 150),
                Around.GroupHeader => $@"<Table Name=""L"">{Data}{Columns(150)}<TableGroups><TableGroup>{Group("ByName", "Name")}<Header>{Rows(table)}</Header></TableGroup></TableGroups></Table>",
                _ => $@"<Matrix Name=""L"">{Data}
                    <ColumnGroupings><ColumnGrouping><Height>10pt</Height><StaticColumns><StaticColumn><ReportItems>{Text("LTitle", "")}</ReportItems></StaticColumn></StaticColumns></ColumnGrouping></ColumnGroupings>
                    <RowGroupings><RowGrouping><Width>20pt</Width><DynamicRows>{Group("ByName", "Name")}<ReportItems>{Text("LName", "")}</ReportItems></DynamicRows></RowGrouping></RowGroupings>
                    <MatrixColumns><MatrixColumn><Width>150pt</Width></MatrixColumn></MatrixColumns>
                    <MatrixRows><MatrixRow><Height>20pt</Height><MatrixCells><MatrixCell><ReportItems>{table}</ReportItems></MatrixCell></MatrixCells></MatrixRow></MatrixRows>
                  </Matrix>",
            };
            if (region == Region.Chart)     // which needs room to draw its columns
                items = items.Replace("<Width>80pt", "<Width>190pt").Replace("<Width>150pt", "<Width>250pt").Replace("<Height>20pt", "<Height>90pt");
            return $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{ns}"">
  <Width>200pt</Width>
  <PageHeight>{pageHeight}pt</PageHeight><PageWidth>300pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      <Field Name=""Name""><DataField>Name</DataField></Field>
      <Field Name=""Kind""><DataField>Kind</DataField></Field>
      <Field Name=""Number""><DataField>Number</DataField><TypeName>Int32</TypeName></Field>
    </Fields></DataSet></DataSets>
  <Body><Height>20pt</Height><ReportItems>{items}</ReportItems></Body>
</Report>";
        }

        #endregion

        #region What it prints

        private static readonly (string Name, string Kind, int Number)[] Records =
            { ("a", "x", 1), ("a", "x", 2), ("a", "y", 3), ("b", "x", 4), ("b", "y", 5), ("b", "y", 6), ("b", "z", 7) };

        private static IEnumerable<(string Name, string Kind, int Number)[]> Names => Records.GroupBy(r => r.Name).Select(g => g.ToArray());

        // What the table says for the records it has, with the numbers of the region's rows after the row that holds it.
        private static IEnumerable<string> Printed(Cell cell, bool groups, (string Name, string Kind, int Number)[] records)
        {
            IEnumerable<string> Line(Cell c, string says, params (string, string, int Number)[] rows) =>
                new[] { says }.Concat(c == cell ? rows.Select(r => "v" + r.Number) : Array.Empty<string>());
            var kinds = records.GroupBy(r => r.Kind).Select(g => g.ToArray());
            var inside = cell == Cell.GroupedDetails ? kinds.SelectMany(k => Line(cell, "kind " + k[0].Kind, k))
                : groups ? kinds.SelectMany(k => Line(Cell.GroupHeader, "kind " + k[0].Kind, k).Concat(k.SelectMany(r => Line(Cell.Details, "row " + r.Number, r))).Concat(Line(Cell.GroupFooter, "end " + k[0].Kind, k)))
                : records.SelectMany(r => Line(Cell.Details, "row " + r.Number, r));
            return Line(Cell.Header, "header", records).Concat(inside).Concat(Line(Cell.Footer, "footer", records));
        }

        private static bool IsOurs(string text) => Regex.IsMatch(text, @"^(header|footer|(kind|end) [xyz]|row \d|v\d+)$");

        private async Task<Report> Load(string rdl, (string, string, int)[] records)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4), string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Array.Empty<object>()));
            var table = new DataTable();
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("Kind", typeof(string));
            table.Columns.Add("Number", typeof(int));
            foreach (var (name, kind, number) in records)
                table.Rows.Add(name, kind, number);
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);
            return report;
        }

        private async Task<Pages> Print(string rdl, (string, string, int)[] records) => await (await Load(rdl, records)).BuildPages();

        private async Task<byte[]> Render(string rdl, OutputPresentationType type, (string, string, int)[] records)
        {
            using var report = await Load(rdl, records);
            using var sg = new MemoryStreamGen();
            await report.RunRender(sg, type);
            return ((MemoryStream)sg.GetStream()).ToArray();
        }

        private static string[] Texts(Pages pages) =>
            pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>().OfType<PageText>().Select(t => t.Text)).Where(IsOurs).ToArray();

        private async Task<string[]> Texts(string rdl, OutputPresentationType type)
        {
            string text = Encoding.UTF8.GetString(await Render(rdl, type, Records));
            var found = type == OutputPresentationType.CSV
                ? text.Split('\n', ',').Select(t => t.Trim().Trim('"'))
                : Regex.Matches(text[text.IndexOf("<body", StringComparison.Ordinal)..], ">([^<>]+)<").Select(m => m.Groups[1].Value.Trim());
            return found.Where(IsOurs).ToArray();
        }

        private static string[] Charts(Pages pages) => pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>().OfType<PageImage>()
            .Select(i => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(i.GetImageData())))).ToArray();

        #endregion

        private static IEnumerable<object[]> Cells()
        {
            foreach (Cell cell in Enum.GetValues<Cell>())
            foreach (bool groups in new[] { false, true })
                if (cell == Cell.GroupedDetails ? !groups : groups || cell != Cell.GroupHeader && cell != Cell.GroupFooter)
                    yield return new object[] { cell, groups };
        }

        private static IEnumerable<object[]> TextCases() =>
            from around in Enum.GetValues<Around>() from cell in Cells() from region in WithText select new[] { around, cell[0], cell[1], region };

        [TestCaseSource(nameof(TextCases))]
        public async Task ARegion_HasTheRowsOfItsCell(Around around, Cell cell, bool groups, Region region)
        {
            string rdl = Report(around, cell, groups, region);
            string[] expected = Names.SelectMany(n => Printed(cell, groups, n)).ToArray();

            using var pages = await Print(rdl, Records);
            Assert.That(Texts(pages), Is.EqualTo(expected), "pages");
            Assert.That(await Texts(rdl, OutputPresentationType.HTML), Is.EqualTo(expected), "HTML");
            Assert.That(await Texts(rdl, OutputPresentationType.CSV), Is.EqualTo(expected), "CSV");
        }

        // By itself the table has all the records.
        [TestCaseSource(nameof(Cells))]
        public async Task InATableByItself_ItDoesToo(Cell cell, bool groups)
        {
            var byKind = Records.OrderBy(r => r.Kind).ToArray();     // which keeps the order within a kind
            foreach (var around in new[] { Around.List, Around.OneCellTablix })
            foreach (var region in WithText)
            {
                string rdl = Report(around, cell, groups, region, alone: true);
                // The table's rows are in the order of its groups; the matrix orders them by number.
                string[] expected = Printed(cell, groups, groups && region != Region.Matrix ? byKind : Records).ToArray();

                using var pages = await Print(rdl, Records);
                Assert.That(Texts(pages), Is.EqualTo(expected), $"{around} {region} pages");
                Assert.That(await Texts(rdl, OutputPresentationType.HTML), Is.EqualTo(expected), $"{around} {region} HTML");
            }
        }

        private static IEnumerable<object[]> ChartCases() => from around in Enum.GetValues<Around>() from cell in Cells() select new[] { around, cell[0], cell[1] };

        // The same pictures as the table prints in a report of one name's records alone.
        [TestCaseSource(nameof(ChartCases))]
        public async Task AChart_IsOfTheRowsOfItsCell(Around around, Cell cell, bool groups)
        {
            string rdl = Report(around, cell, groups, Region.Chart), alone = Report(around, cell, groups, Region.Chart, alone: true);
            var expected = new List<string>();
            foreach (var records in Names)
            {
                using var one = await Print(alone, records);
                expected.AddRange(Charts(one));
            }

            using var pages = await Print(rdl, Records);
            Assert.That(expected.Count, Is.EqualTo(Names.Sum(n => cell switch
            {
                Cell.Header or Cell.Footer => 1,
                Cell.Details => n.Length,
                _ => n.Select(r => r.Kind).Distinct().Count(),
            })));
            Assert.That(expected.Distinct().Count(), Is.GreaterThan(1));     // the columns of two single records can be as tall
            Assert.That(Charts(pages), Is.EqualTo(expected));
        }

        // A record's region prints with it on the page the record goes to.
        [Test]
        public async Task OverPages_ItDoesToo([Values] Around around, [Values(Cell.Details, Cell.GroupedDetails, Cell.GroupHeader)] Cell cell, [Values(70, 110)] int pageHeight)
        {
            bool groups = cell == Cell.GroupHeader;
            using var pages = await Print(Report(around, cell, groups, Region.List, pageHeight: pageHeight), Records);

            if (around != Around.MatrixCell)    // which does not break within a row
                Assert.That(pages.PageCount, Is.GreaterThan(1));
            Assert.That(Texts(pages), Is.EqualTo(Names.SelectMany(n => Printed(cell, groups, n))));
        }

        private static string Filter(string op, int number) => $@"<Filters><Filter><FilterExpression>=Fields!Number.Value</FilterExpression><Operator>{op}</Operator>
            <FilterValues><FilterValue>={number}</FilterValue></FilterValues></Filter></Filters>";

        // The table's Filters and sort come first, then the region's own Filters.
        [Test]
        public async Task ASortedAndFilteredTable_GivesEachRecordItsOwn([Values(Region.Table, Region.List)] Region region)
        {
            string rdl = Report(Around.List, Cell.Details, false, region, tableElements: Filter("GreaterThan", 1), regionElements: Filter("LessThan", 6));
            rdl = Regex.Replace(rdl, @"</TableRows></Details>(\s*)<Footer>", "</TableRows><Sorting><SortBy><SortExpression>=Fields!Number.Value</SortExpression><Direction>Descending</Direction></SortBy></Sorting></Details>$1<Footer>");

            using var pages = await Print(rdl, Records);
            Assert.That(Texts(pages), Is.EqualTo(new[] { "header", "row 3", "v3", "row 2", "v2", "footer", "header", "row 7", "row 6", "row 5", "v5", "row 4", "v4", "footer" }));
        }

        // Each record is under the one before. A recursive group's instance has the rows below it too, but
        // the details print for each row.
        [Test]
        public async Task ARecursiveGroupInTheDetails_GivesEachRecordItsOwn([Values] bool alone)
        {
            string rdl = Report(Around.List, Cell.Details, false, Region.List, alone);
            rdl = Regex.Replace(rdl, @"</TableRows></Details>", @"</TableRows><Grouping Name=""Tree""><GroupExpressions><GroupExpression>=Fields!Number.Value</GroupExpression></GroupExpressions><Parent>=Fields!Number.Value - 1</Parent></Grouping></Details>", RegexOptions.RightToLeft);
            var records = Records.Take(3).ToArray();

            using var pages = await Print(rdl, records);
            Assert.That(Texts(pages), Is.EqualTo(new[] { "header", "row 1", "v1", "row 2", "v2", "row 3", "v3", "footer" }));
        }

        // In details within details, in the grouped List: the innermost has the one record.
        [Test]
        public async Task ATableInATablesDetails_HasOneRecordForItsOwnRegions()
        {
            string rdl = Report(Around.List, Cell.Details, false, Region.Table);
            string value = Text("Value", "=\"v\" &amp; Fields!Number.Value", "<Height>10pt</Height><Width>50pt</Width>");
            string deeper = $@"<List Name=""R2""><Height>10pt</Height><ReportItems>{value}</ReportItems></List>";
            Assert.That(rdl, Does.Contain(value));

            using var pages = await Print(rdl.Replace(value, deeper), Records);
            Assert.That(Texts(pages), Is.EqualTo(Names.SelectMany(n => Printed(Cell.Details, false, n))));
        }

        // Excel had one for each record too, but each of all the table's rows.
        [Test]
        public async Task Excel_HasAChartForEachRecord()
        {
            using var xlsx = new ZipArchive(new MemoryStream(await Render(Report(Around.List, Cell.Details, false, Region.Chart, regionElements: "<Height>90pt</Height><Width>190pt</Width>"), OutputPresentationType.Excel2007, Records)));

            var pictures = xlsx.Entries.Where(e => e.FullName.Contains("/media/")).Select(e => e.Crc32).ToArray();
            Assert.That(pictures.Length, Is.EqualTo(Records.Length));
            Assert.That(pictures.Distinct().Count(), Is.GreaterThan(Names.Count()));
        }
    }
}
#endif
