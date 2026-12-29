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
    /// A data region in a List without a Grouping has the rows of the record it is printed for: one. It
    /// had none, so a table there printed its headings for the first record on a page and nothing for the
    /// others, and the other regions printed nothing at all; no other format had any of it. RDL 2008 has
    /// this as a data region in a details group: a Tablix of one cell for each record, which is read as a
    /// List with NativeTablix on and off. RDL 2005 asks for a Grouping in a List that holds data regions;
    /// one without prints its records too.
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class RegionsInListRecordsTests
    {
        private const string Ns2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        private readonly bool _native;

        public RegionsInListRecordsTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        #region The report

        // The regions up to Chart are in a List, the others in a Tablix of one cell.
        public enum Region { Table, Matrix, List, Chart, Tablix, StaticRows, PivotTablix, OneCellTablix, Chart2008 }

        private static readonly Region[] WithText = Enum.GetValues<Region>().Except(new[] { Region.Chart, Region.Chart2008 }).ToArray();

        private const string Place = "<Top>10pt</Top><Left>0pt</Left><Width>100pt</Width><Height>20pt</Height>";
        private const string ChartPlace = "<Top>10pt</Top><Left>0pt</Left><Width>190pt</Width><Height>90pt</Height>";
        private const string ByName = "<GroupExpressions><GroupExpression>=Fields!Name.Value</GroupExpression></GroupExpressions>";
        private const string ByNumber = "<GroupExpressions><GroupExpression>=Fields!Number.Value</GroupExpression></GroupExpressions>";
        private const string Name = "=Fields!Name.Value", Number = "=Fields!Number.Value", Sum = "=Sum(Fields!Number.Value)", TenTimes = "=10 * Sum(Fields!Number.Value)";

        // For a table, the records whose number divided by four leaves 0 or 1: 1, 4, 5, 8, 9 ...
        private const string SomeRecords = @"<Filters><Filter><FilterExpression>=Fields!Number.Value Mod 4</FilterExpression><Operator>LessThan</Operator>
            <FilterValues><FilterValue>=2</FilterValue></FilterValues></Filter></Filters>";

        private static string Text(string name, string value, string place = "") => $@"<Textbox Name=""{name}"">{place}<Value>{value}</Value></Textbox>";

        private static string Each(IEnumerable<string> items, string before, string after) => string.Concat(items.Select(i => before + i + after));

        private static string TableRow(int height, params string[] cells) =>
            $"<TableRow><Height>{height}pt</Height><TableCells>{Each(cells, "<TableCell><ReportItems>", "</ReportItems></TableCell>")}</TableCells></TableRow>";

        private static string TablixRow(int height, params string[] cells) =>
            $"<TablixRow><Height>{height}pt</Height><TablixCells>{Each(cells, "<TablixCell><CellContents>", "</CellContents></TablixCell>")}</TablixCells></TablixRow>";

        private static string Table(string details, string elements = "", string header = "", string footer = "") => $@"<Table Name=""R"">{elements}{Place}
              <TableColumns><TableColumn><Width>50pt</Width></TableColumn><TableColumn><Width>50pt</Width></TableColumn></TableColumns>
              <Header><TableRows>{TableRow(10, Text("NameHead", "Name"), Text("NumberHead", "Number"))}</TableRows>{header}</Header>
              <Details><TableRows>{details}</TableRows></Details>{footer}
            </Table>";

        private static string Tablix(string name, string rows, string columnMembers, string rowMembers, string elements, params int[] columns) => $@"<Tablix Name=""{name}"">
              <TablixBody>
                <TablixColumns>{Each(columns.Select(c => $"<Width>{c}pt</Width>"), "<TablixColumn>", "</TablixColumn>")}</TablixColumns>
                <TablixRows>{rows}</TablixRows>
              </TablixBody>
              <TablixColumnHierarchy><TablixMembers>{columnMembers}</TablixMembers></TablixColumnHierarchy>
              <TablixRowHierarchy><TablixMembers>{rowMembers}</TablixMembers></TablixRowHierarchy>{elements}
            </Tablix>";

        private static string Heading(string size, string text) => $"<TablixHeader><Size>{size}</Size><CellContents>{text}</CellContents></TablixHeader>";

        private static readonly string DetailRow = TableRow(10, Text("RName", Name), Text("RNumber", Number));

        private static string Item(Region region, string dataSetName)
        {
            string names = dataSetName == null ? "" : $"<DataSetName>{dataSetName}</DataSetName>", placed = names + Place;
            switch (region)
            {
                case Region.Table:
                    return Table(DetailRow, names, footer: $"<Footer><TableRows>{TableRow(10, Text("SumHead", "Sum"), Text("RSum", Sum))}</TableRows></Footer>");
                case Region.Matrix:
                    return $@"<Matrix Name=""R"">{placed}
                        <ColumnGroupings><ColumnGrouping><Height>10pt</Height><DynamicColumns><Grouping Name=""RByName"">{ByName}</Grouping><ReportItems>{Text("RName", Name)}</ReportItems></DynamicColumns></ColumnGrouping></ColumnGroupings>
                        <RowGroupings><RowGrouping><Width>50pt</Width><DynamicRows><Grouping Name=""RByNumber"">{ByNumber}</Grouping><ReportItems>{Text("RNumber", Number)}</ReportItems></DynamicRows></RowGrouping></RowGroupings>
                        <MatrixColumns><MatrixColumn><Width>50pt</Width></MatrixColumn></MatrixColumns>
                        <MatrixRows><MatrixRow><Height>10pt</Height><MatrixCells><MatrixCell><ReportItems>{Text("RSum", TenTimes)}</ReportItems></MatrixCell></MatrixCells></MatrixRow></MatrixRows>
                      </Matrix>";
                case Region.List:
                    return $@"<List Name=""R"">{names}{Place.Replace("20pt", "10pt")}<ReportItems>{Text("RName", Name)}{Text("RNumber", Number, "<Left>50pt</Left>")}</ReportItems></List>";
                case Region.Chart:
                    return $@"<Chart Name=""R"">{names}{ChartPlace}<Type>Column</Type><Subtype>Plain</Subtype>
                        <CategoryGroupings><CategoryGrouping><DynamicCategories><Grouping Name=""RByName"">{ByName}</Grouping></DynamicCategories></CategoryGrouping></CategoryGroupings>
                        <ChartData><ChartSeries><DataPoints><DataPoint><DataValues><DataValue><Value>{Sum}</Value></DataValue></DataValues></DataPoint></DataPoints></ChartSeries></ChartData>
                      </Chart>";
                case Region.Tablix:
                    return Tablix("R", TablixRow(10, Text("NameHead", "Name"), Text("NumberHead", "Number")) + TablixRow(10, Text("RName", Name), Text("RNumber", Number)) + TablixRow(10, Text("SumHead", "Sum"), Text("RSum", Sum)),
                        "<TablixMember /><TablixMember />", @"<TablixMember /><TablixMember><Group Name=""RDetails"" /></TablixMember><TablixMember />", placed, 50, 50);
                case Region.StaticRows:     // headings and the record's values, no row for each of its rows
                    return Tablix("R", TablixRow(10, Text("NameHead", "Name"), Text("SumHead", "Sum")) + TablixRow(10, Text("RName", Name), Text("RSum", Sum)),
                        "<TablixMember /><TablixMember />", "<TablixMember /><TablixMember />", placed, 50, 50);
                case Region.PivotTablix:
                    return Tablix("R", TablixRow(10, Text("RSum", TenTimes)),
                        $@"<TablixMember><Group Name=""RByName"">{ByName}</Group>{Heading("10pt", Text("RName", Name))}</TablixMember>",
                        $@"<TablixMember><Group Name=""RByNumber"">{ByNumber}</Group>{Heading("50pt", Text("RNumber", Number))}</TablixMember>", placed, 50);
                case Region.OneCellTablix:
                    return Tablix("R", TablixRow(10, $@"<Rectangle Name=""RCard""><ReportItems>{Text("RName", Name)}{Text("RNumber", Number, "<Left>50pt</Left>")}</ReportItems></Rectangle>"),
                        "<TablixMember />", @"<TablixMember><Group Name=""RDetails"" /></TablixMember>", names + Place.Replace("20pt", "10pt"), 100);
                default:
                    return $@"<Chart Name=""R"">{names}{ChartPlace}
                        <ChartCategoryHierarchy><ChartMembers><ChartMember><Group Name=""RByName"">{ByName}</Group><Label>{Name}</Label></ChartMember></ChartMembers></ChartCategoryHierarchy>
                        <ChartSeriesHierarchy><ChartMembers><ChartMember><Label>Sum</Label></ChartMember></ChartMembers></ChartSeriesHierarchy>
                        <ChartData><ChartSeriesCollection><ChartSeries Name=""S""><ChartDataPoints><ChartDataPoint><ChartDataPointValues><Y>{Sum}</Y></ChartDataPointValues></ChartDataPoint></ChartDataPoints><Type>Column</Type></ChartSeries></ChartSeriesCollection></ChartData>
                        <ChartAreas><ChartArea Name=""Default"" /></ChartAreas>
                      </Chart>";
            }
        }

        // What an item prints for the records of one instance of the List.
        private static IEnumerable<string> Printed(Region region, params (string Name, int Number)[] records)
        {
            string name = records[0].Name, sum = records.Sum(r => r.Number).ToString();
            var rows = records.SelectMany(r => new[] { r.Name, r.Number.ToString() });
            return region switch
            {
                Region.Table or Region.Tablix => new[] { "Name", "Number" }.Concat(rows).Concat(new[] { "Sum", sum }),
                Region.StaticRows => new[] { "Name", "Sum", name, sum },
                Region.Matrix or Region.PivotTablix => new[] { name }.Concat(records.SelectMany(r => new[] { r.Number.ToString(), (10 * r.Number).ToString() })),
                Region.List or Region.OneCellTablix => rows,
                _ => Array.Empty<string>(),
            };
        }

        private static string Report(string ns, string items) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{ns}"">
  <Width>200pt</Width>
  <PageHeight>200pt</PageHeight><PageWidth>300pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets>{Each(new[] { "Data", "Other" }, "<DataSet Name=\"", @"""><Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      <Field Name=""Name""><DataField>Name</DataField></Field>
      <Field Name=""Number""><DataField>Number</DataField><TypeName>Int32</TypeName></Field>
    </Fields></DataSet>")}</DataSets>
  <Body><Height>150pt</Height><ReportItems>{items}</ReportItems></Body>
</Report>";

        // Each instance says which it is above the item it holds.
        private static readonly string Which = Text("Which", "=\"# \" &amp; Fields!Number.Value", "<Height>10pt</Height><Width>100pt</Width>");

        private static string List(string item, string groupedBy = null, string elements = "", int height = 40) => Report(Ns2005, $@"<List Name=""L"">
              <DataSetName>Data</DataSetName><Width>200pt</Width><Height>{height}pt</Height>{elements}
              {(groupedBy == null ? "" : $@"<Grouping Name=""LGroup"">{groupedBy}</Grouping>")}
              <ReportItems>{Which}{item}</ReportItems>
            </List>");

        // As Microsoft's designers write a List.
        private static string OneCellTablix(string item, string groupedBy = null, string elements = "") => Report(Ns2008, Tablix("L",
            TablixRow(40, $@"<Rectangle Name=""Card""><ReportItems>{Which}{item}</ReportItems></Rectangle>"), "<TablixMember />",
            $@"<TablixMember><Group Name=""LGroup"">{groupedBy}</Group></TablixMember>", "<DataSetName>Data</DataSetName>" + elements, 200));

        private static string Report(Region region, string groupedBy = null, string dataSetName = null) => region <= Region.Chart
            ? List(Item(region, dataSetName), groupedBy)
            : OneCellTablix(Item(region, dataSetName), groupedBy);

        #endregion

        #region What it prints

        // Two records to a name.
        private static (string Name, int Number)[] Records(int count) => Enumerable.Range(1, count).Select(n => ("name " + (char)('a' + (n - 1) / 2), n)).ToArray();

        private async Task<Report> Load(string rdl, (string Name, int Number)[] records)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4), string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Array.Empty<object>()));
            foreach (var (name, rows) in new[] { ("Data", records), ("Other", new[] { ("other", 100), ("other", 200) }) })
            {
                var table = new DataTable();
                table.Columns.Add("Name", typeof(string));
                table.Columns.Add("Number", typeof(int));
                foreach (var (n, number) in rows)
                    table.Rows.Add(n, number);
                await report.DataSets[name].SetData(table);
            }
            await report.RunGetData(null);
            return report;
        }

        private async Task<Pages> Print(string rdl, (string, int)[] records) => await (await Load(rdl, records)).BuildPages();

        private async Task<byte[]> Render(string rdl, OutputPresentationType type, (string, int)[] records)
        {
            using var report = await Load(rdl, records);
            using var sg = new MemoryStreamGen();
            await report.RunRender(sg, type);
            return ((MemoryStream)sg.GetStream()).ToArray();
        }

        private static string[][] TextByPage(Pages pages) =>
            pages.Cast<Page>().Select(p => p.Cast<PageItem>().OfType<PageText>().Select(t => t.Text).ToArray()).ToArray();

        // Where everything is; a picture by what is in it.
        private static string[] Layout(Pages pages) => pages.Cast<Page>().SelectMany((p, i) => p.Cast<PageItem>().Select(item =>
            $"page {i + 1} {item.GetType().Name} at {item.X:0.##},{item.Y:0.##} {item.W:0.##} by {item.H:0.##}: {Contents(item)}")).ToArray();

        private static string Contents(PageItem item) => item switch
        {
            PageText t => t.Text,
            PageImage im => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(im.GetImageData())),
            _ => "",
        };

        private static string[] Charts(Pages pages) => pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>().OfType<PageImage>().Select(Contents)).ToArray();

        // The texts of a format, in order.
        private async Task<string[]> Texts(string rdl, OutputPresentationType type, (string, int)[] records)
        {
            byte[] bytes = await Render(rdl, type, records);
            if (type == OutputPresentationType.Excel2007)
                return CellTexts(bytes);

            string text = Encoding.UTF8.GetString(bytes);
            var found = type == OutputPresentationType.CSV
                ? text.Split('\n', ',').Select(t => t.Trim().Trim('"'))
                : Regex.Matches(text[text.IndexOf("<body", StringComparison.Ordinal)..], ">([^<>]+)<").Select(m => System.Net.WebUtility.HtmlDecode(m.Groups[1].Value).Trim());
            return found.Where(t => t != "").ToArray();
        }

        private static string[] CellTexts(byte[] xlsx)
        {
            using var zip = new ZipArchive(new MemoryStream(xlsx));
            using var sheet = new StreamReader(zip.Entries.Single(e => e.Name.StartsWith("sheet")).Open());
            return Regex.Matches(sheet.ReadToEnd(), @"<(?:\w+:)?c [^>]*[^/]>(.*?)</(?:\w+:)?c>", RegexOptions.Singleline)
                .Select(m => Regex.Replace(m.Groups[1].Value, "<[^>]*>", "")).ToArray();
        }

        #endregion

        #region A record at a time

        private static string[] ForEachRecord(Region region, IEnumerable<(string Name, int Number)> records) =>
            records.SelectMany(r => new[] { "# " + r.Number }.Concat(Printed(region, r))).ToArray();

        // Seven records take two pages and more. The records of a name are printed apart.
        [Test]
        public async Task EachRecord_PrintsItsRegion([ValueSource(nameof(WithText))] Region region, [Values(null, "Data")] string dataSetName)
        {
            string rdl = Report(region, null, dataSetName);
            string[] expected = ForEachRecord(region, Records(7));

            using var pages = await Print(rdl, Records(7));
            Assert.That(pages.PageCount, Is.GreaterThanOrEqualTo(2));
            Assert.That(TextByPage(pages).SelectMany(t => t), Is.EqualTo(expected), "pages");
            Assert.That(await Texts(rdl, OutputPresentationType.HTML, Records(7)), Is.EqualTo(expected), "HTML");
            Assert.That(await Texts(rdl, OutputPresentationType.CSV, Records(7)), Is.EqualTo(expected), "CSV");
        }

        // Excel has the tables of a List in rows of their own, below what is above them in the first record.
        [Test]
        public async Task EachRecord_HasItsTableInExcel([Values(Region.Table, Region.Tablix, Region.StaticRows)] Region region, [Values(null, "Data")] string dataSetName)
        {
            string[] cells = await Texts(Report(region, null, dataSetName), OutputPresentationType.Excel2007, Records(7));

            Assert.That(cells.Skip(1), Is.EqualTo(Records(7).SelectMany(r => Printed(region, r))));
        }

        // The picture is that of the record's chart alone: as in a report of that record.
        [Test]
        public async Task EachRecord_PrintsItsChart([Values(Region.Chart, Region.Chart2008)] Region region, [Values(null, "Data")] string dataSetName)
        {
            string rdl = Report(region, null, dataSetName);
            var ofOneRecord = new List<string>();
            foreach (var record in Records(5))
            {
                using var page = await Print(rdl, new[] { record });
                ofOneRecord.Add(Charts(page).Single());
            }

            using var pages = await Print(rdl, Records(5));
            Assert.That(pages.PageCount, Is.EqualTo(3));
            Assert.That(Charts(pages), Is.EqualTo(ofOneRecord));
            Assert.That(ofOneRecord.Distinct().Count(), Is.GreaterThan(1));

            string html = Encoding.UTF8.GetString(await Render(rdl, OutputPresentationType.HTML, Records(5)));
            Assert.That(Regex.Matches(html, "<img ").Count, Is.EqualTo(5));
            using var xlsx = new ZipArchive(new MemoryStream(await Render(rdl, OutputPresentationType.Excel2007, Records(5))));
            Assert.That(xlsx.Entries.Count(e => e.FullName.Contains("/media/")), Is.EqualTo(5));
        }

        private static readonly OutputPresentationType[] Formats =
            { OutputPresentationType.HTML, OutputPresentationType.CSV, OutputPresentationType.Excel2007, OutputPresentationType.XML, OutputPresentationType.RTF };

        // A Grouping by something no two records share makes a group of each: what RDL 2005 asks for.
        [Test]
        public async Task ARecord_PrintsAsAGroupOfOneRecordDoes([Values] Region region, [Values(1, 2, 3, 4, 5, 12)] int count)
        {
            string records = Report(region), groups = Report(region, ByNumber);

            using var ofRecords = await Print(records, Records(count));
            using var ofGroups = await Print(groups, Records(count));
            Assert.That(Layout(ofRecords), Is.EqualTo(Layout(ofGroups)));

            foreach (var type in Formats)
                Assert.That(Comparable(await Render(records, type, Records(count)), type), Is.EqualTo(Comparable(await Render(groups, type, Records(count)), type)), type.ToString());
        }

        // A workbook by its parts; an RTF file says when it was written.
        private static string Comparable(byte[] bytes, OutputPresentationType type)
        {
            if (type != OutputPresentationType.Excel2007)
                return Regex.Replace(Encoding.UTF8.GetString(bytes), @"\\creattime[^}]*", "");
            using var zip = new ZipArchive(new MemoryStream(bytes));
            return string.Concat(zip.Entries.Where(e => e.Name.StartsWith("sheet") || e.FullName.Contains("/media/")).OrderBy(e => e.FullName, StringComparer.Ordinal).Select(e =>
            {
                using var part = new MemoryStream();
                using (var stream = e.Open())
                    stream.CopyTo(part);
                return e.FullName + Convert.ToBase64String(part.ToArray());
            }));
        }

        // The List's own Sorting and Filters choose and order the records; the regions follow them.
        [Test]
        public async Task ASortedAndFilteredList_PrintsTheRegionsOfItsRecords([ValueSource(nameof(WithText))] Region region)
        {
            const string filter = "<Filters><Filter><FilterExpression>=Fields!Number.Value</FilterExpression><Operator>GreaterThan</Operator><FilterValues><FilterValue>=2</FilterValue></FilterValues></Filter></Filters>";
            string rdl = region <= Region.Chart
                ? List(Item(region, null), null, filter + "<Sorting><SortBy><SortExpression>=Fields!Number.Value</SortExpression><Direction>Descending</Direction></SortBy></Sorting>")
                : OneCellTablix(Item(region, null), null, filter + "<SortExpressions><SortExpression><Value>=Fields!Number.Value</Value><Direction>Descending</Direction></SortExpression></SortExpressions>");

            using var pages = await Print(rdl, Records(5));

            Assert.That(TextByPage(pages).SelectMany(t => t), Is.EqualTo(ForEachRecord(region, Records(5).Skip(2).Reverse())));
        }

        #endregion

        #region Regions in regions

        private static readonly string InnerTable = Table(DetailRow);

        private static string[] ForEachRecord(int count) =>
            Records(count).SelectMany(r => new[] { "# " + r.Number, "Name", "Number", r.Name, r.Number.ToString() }).ToArray();

        [Test]
        public async Task ATableInAListInAList_PrintsTheRecord([Values(null, ByNumber)] string outerGroupedBy)
        {
            string rdl = List($@"<List Name=""Inner"">{Place}<ReportItems>{InnerTable.Replace("<Top>10pt</Top>", "")}</ReportItems></List>", outerGroupedBy);

            using var pages = await Print(rdl, Records(5));
            Assert.That(TextByPage(pages).SelectMany(t => t), Is.EqualTo(ForEachRecord(5)));
            Assert.That(await Texts(rdl, OutputPresentationType.HTML, Records(5)), Is.EqualTo(ForEachRecord(5)));
        }

        // The outer List has a group for each name, and the inner one its two records.
        [Test]
        public async Task ATableInAListOfAGroupsRecords_PrintsEachRecord()
        {
            string rdl = List($@"<List Name=""Inner"">{Place}<ReportItems>{InnerTable.Replace("<Top>10pt</Top>", "")}</ReportItems></List>", ByName);
            string[] expected = { "# 1", "Name", "Number", "name a", "1", "Name", "Number", "name a", "2", "# 3", "Name", "Number", "name b", "3", "Name", "Number", "name b", "4" };

            using var pages = await Print(rdl, Records(4));
            Assert.That(TextByPage(pages).SelectMany(t => t), Is.EqualTo(expected));
            Assert.That(await Texts(rdl, OutputPresentationType.HTML, Records(4)), Is.EqualTo(expected));
        }

        [Test]
        public async Task AListInTheRowsOfATableInAList_PrintsTheRecord()
        {
            string list = $@"<List Name=""Inner""><Height>10pt</Height><ReportItems>{Text("RName", Name)}</ReportItems></List>";
            string rdl = List(Table(TableRow(10, list, Text("RNumber", Number))));

            using var pages = await Print(rdl, Records(5));
            Assert.That(TextByPage(pages).SelectMany(t => t), Is.EqualTo(ForEachRecord(5)));
            Assert.That(await Texts(rdl, OutputPresentationType.CSV, Records(5)), Is.EqualTo(ForEachRecord(5)));
        }

        #endregion

        #region Page breaks

        // A record takes 130pt. The second starts 130pt down the page, where its table has room for the
        // heading but not for the three rows of the record, which are kept together on the next page.
        [Test]
        public async Task ATableThatDoesNotFit_GoesOnToTheNextPage([Values] bool repeat)
        {
            string rows = TableRow(40, Text("First", "=\"first of \" &amp; Fields!Number.Value"), Text("A", "a")) + TableRow(40, Text("Second", "=\"second of \" &amp; Fields!Number.Value"), Text("B", "b"))
                + TableRow(20, Text("Third", "=\"third of \" &amp; Fields!Number.Value"), Text("C", "c"));
            string table = Table(rows, header: repeat ? "<RepeatOnNewPage>true</RepeatOnNewPage>" : "");
            string records = List(table), groups = List(table, ByNumber);

            using (var two = await Print(records, Records(2)))
                Assert.That(TextByPage(two), Is.EqualTo(new[]
                {
                    new[] { "# 1", "Name", "Number", "first of 1", "a", "second of 1", "b", "third of 1", "c", "# 2", "Name", "Number" },
                    (repeat ? new[] { "Name", "Number" } : Array.Empty<string>()).Concat(new[] { "first of 2", "a", "second of 2", "b", "third of 2", "c" }).ToArray(),
                }));

            foreach (int count in new[] { 1, 2, 3, 4, 7, 12 })
            {
                using var pages = await Print(records, Records(count));
                using var ofGroups = await Print(groups, Records(count));

                Assert.That(Layout(pages), Is.EqualTo(Layout(ofGroups)), $"{count} records");
                string[] printed = TextByPage(pages).SelectMany(t => t).ToArray();
                foreach (var (_, number) in Records(count))
                    foreach (string text in new[] { "# ", "first of ", "second of ", "third of " })
                        Assert.That(printed.Count(t => t == text + number), Is.EqualTo(1), text + number);
                Assert.That(printed.Count(t => t == "Name"), repeat ? Is.GreaterThanOrEqualTo(count) : Is.EqualTo(count));
                if (repeat)
                    Assert.That(TextByPage(pages).Where(t => t.Any(s => s.Contains(" of "))), Is.All.Contains("Name"));
            }
        }

        // What is below a region that grew is printed below it, in every record.
        [Test]
        public async Task AnItemBelowARegion_IsPrintedBelowIt([Values(Region.Table, Region.Matrix, Region.List)] Region region)
        {
            string below = Text("Below", "below", "<Top>32pt</Top><Height>8pt</Height><Width>100pt</Width>");
            using var pages = await Print(List(Item(region, null) + below), Records(5));
            using var ofGroups = await Print(List(Item(region, null) + below, ByNumber), Records(5));

            Assert.That(Layout(pages), Is.EqualTo(Layout(ofGroups)));
            Assert.That(TextByPage(pages).SelectMany(t => t), Is.EqualTo(Records(5).SelectMany(r => new[] { "# " + r.Number }.Concat(Printed(region, r)).Append("below"))));
        }

        #endregion

        #region Records a table's filters leave out

        // A table with no rows prints its headings, and each instance of it does. Those of the second
        // in a row on a page were taken for those of the first: 3 and 7 here had none.
        [Test]
        public async Task ATableWithNoRowsLeft_PrintsItsHeadingsForEachRecord([Values(null, ByNumber)] string groupedBy)
        {
            using var pages = await Print(List(Table(DetailRow, SomeRecords), groupedBy), Records(8));

            Assert.That(TextByPage(pages).SelectMany(t => t.Where(s => s != "")), Is.EqualTo(Records(8).SelectMany(r =>
                new[] { "# " + r.Number, "Name", "Number" }.Concat(r.Number % 4 < 2 ? new[] { r.Name, r.Number.ToString() } : Array.Empty<string>()))));
            Assert.That(pages.PageCount, Is.EqualTo(2));
        }

        [Test]
        public async Task ATableWithNoRowsLeft_PrintsItsMessage([Values(null, ByNumber)] string groupedBy)
        {
            using var pages = await Print(List(Table(DetailRow, SomeRecords + "<NoRows>none</NoRows>"), groupedBy), Records(4));

            Assert.That(TextByPage(pages).SelectMany(t => t), Is.EqualTo(new[] { "# 1", "Name", "Number", "name a", "1", "# 2", "none", "# 3", "none", "# 4", "Name", "Number", "name b", "4" }));
        }

        // The same in a subreport, which prints its table once for each record of the List around it.
        [Test]
        public async Task ATableWithNoRowsLeft_InASubreport_PrintsItsHeadingsEachTime()
        {
            string folder = Path.Combine(Path.GetTempPath(), $"rdl-empty-table-{Guid.NewGuid():N}");
            Directory.CreateDirectory(folder);
            try
            {
                string data = Path.Combine(folder, "records.json");
                File.WriteAllText(data, @"[{""Name"":""a"",""Number"":""1""},{""Name"":""b"",""Number"":""2""},{""Name"":""c"",""Number"":""3""}]");
                string WithData(string rdl) => rdl.Replace("<DataProvider>SQL</DataProvider><ConnectString />", $"<DataProvider>Json</DataProvider><ConnectString>file={data}</ConnectString>")
                    .Replace("<CommandText>none</CommandText>", "<CommandText>columns=Name,Number</CommandText>");
                const string noRecords = "<Filters><Filter><FilterExpression>=Fields!Name.Value</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>none</FilterValue></FilterValues></Filter></Filters>";
                File.WriteAllText(Path.Combine(folder, "Sub.rdl"), WithData(Report(Ns2005, Table(DetailRow, "<DataSetName>Data</DataSetName>" + noRecords))));

                using var report = await new RDLParser(WithData(List($@"<Subreport Name=""S"">{Place}<ReportName>Sub</ReportName></Subreport>"))) { Folder = folder, NativeTablix = _native }.Parse();
                report.Folder = folder;
                await report.RunGetData(null);
                using var pages = await report.BuildPages();

                Assert.That(TextByPage(pages).Single().Where(t => t != ""), Is.EqualTo(new[] { "# 1", "Name", "Number", "# 2", "Name", "Number", "# 3", "Name", "Number" }));
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        #endregion

        #region As before

        [Test]
        public async Task AGroup_PrintsItsRecords([ValueSource(nameof(WithText))] Region region, [Values(null, "Data", "Other")] string dataSetName)
        {
            string rdl = Report(region, ByName, dataSetName);
            string[] expected = Records(6).Chunk(2).SelectMany(g => new[] { "# " + g[0].Number }.Concat(Printed(region, g))).ToArray();

            using var pages = await Print(rdl, Records(6));
            Assert.That(TextByPage(pages).SelectMany(t => t), Is.EqualTo(expected), "pages");
            Assert.That(await Texts(rdl, OutputPresentationType.HTML, Records(6)), Is.EqualTo(expected), "HTML");
            Assert.That(await Texts(rdl, OutputPresentationType.CSV, Records(6)), Is.EqualTo(expected), "CSV");
        }

        // The records are not the other dataset's, so a region that names it has no rows. A table
        // prints its layout without them, its headings once a page; the other formats nothing.
        [Test]
        public async Task ARegionOfAnotherDataSet_HasNoneOfTheRecords([Values] Region region)
        {
            string rdl = Report(region, null, "Other");
            string[] alone = Records(7).Select(r => "# " + r.Number).ToArray();
            string[] headings = { "Name", "Number", "Sum" };

            using var pages = await Print(rdl, Records(7));
            Assert.That(TextByPage(pages).SelectMany(t => t.Where(s => s != "" && !headings.Contains(s))), Is.EqualTo(alone));
            Assert.That(TextByPage(pages).Select(t => t.Count(s => s == "Name")), Is.All.EqualTo(region is Region.Table or Region.Tablix or Region.StaticRows ? 1 : 0));
            Assert.That(Charts(pages), Is.Empty);
            Assert.That(await Texts(rdl, OutputPresentationType.HTML, Records(7)), Is.EqualTo(alone));
            Assert.That(await Texts(rdl, OutputPresentationType.CSV, Records(7)), Is.EqualTo(alone));
        }

        #endregion
    }
}
#endif
