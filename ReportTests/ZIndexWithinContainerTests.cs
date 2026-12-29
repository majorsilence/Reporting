#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A ZIndex orders an item among the items of the same container, and what a container holds is drawn
    /// over its box and with it. The items of a page were sorted by their own ZIndex, whatever they were
    /// in, so a rectangle with a background and a ZIndex was painted over its own contents. A negative
    /// ZIndex, which RDL does not have, is beneath the whole page.
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class ZIndexWithinContainerTests
    {
        private const string Ns2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        private readonly bool _native;
        private string _folder;

        public ZIndexWithinContainerTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            _folder = Path.Combine(TestContext.CurrentContext.WorkDirectory, "ZIndexWithinContainer" + _native);
            Directory.CreateDirectory(_folder);
        }

        [OneTimeTearDown]
        public void RemoveFolder() => Directory.Delete(_folder, true);

        #region The report

        private static string Report(string body, string header = "", string footer = "", string ns = Ns2005) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{ns}"">
  <Width>200pt</Width><PageHeight>300pt</PageHeight><PageWidth>300pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""V""><DataField>V</DataField></Field></Fields>
  </DataSet></DataSets>
  {Band("PageHeader", header)}
  <Body><Height>60pt</Height><ReportItems>{body}</ReportItems></Body>
  {Band("PageFooter", footer)}
</Report>";

        private static string Band(string name, string items) => items == "" ? "" :
            $"<{name}><Height>40pt</Height><PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage><ReportItems>{items}</ReportItems></{name}>";

        private static string Z(int? zindex) => zindex == null ? "" : $"<ZIndex>{zindex}</ZIndex>";

        private static int _names;

        private static string Name() => $"Name=\"I{System.Threading.Interlocked.Increment(ref _names)}\"";

        private static string Text(string value, int? z = null, int top = 0, int height = 10) =>
            $"<Textbox {Name()}><Top>{top}pt</Top><Height>{height}pt</Height><Width>50pt</Width>{Z(z)}<Value>{value}</Value></Textbox>";

        // A rectangle is known in the tests by its colour.
        private static string Box(string colour, int? z, string items, string custom = "", int height = 40) =>
            $"<Rectangle {Name()}><Height>{height}pt</Height><Width>100pt</Width>{Z(z)}{custom}<Style><BackgroundColor>{colour}</BackgroundColor></Style><ReportItems>{items}</ReportItems></Rectangle>";

        private const string ByName = "<GroupExpressions><GroupExpression>=Fields!V.Value</GroupExpression></GroupExpressions>";

        private static string List(int? z, string items) =>
            $"<List {Name()}><DataSetName>Data</DataSetName><Height>40pt</Height><Width>100pt</Width>{Z(z)}<Style><BackgroundColor>Orange</BackgroundColor></Style><ReportItems>{items}</ReportItems></List>";

        private static string TableRow(string item, int height = 40) =>
            $"<TableRow><Height>{height}pt</Height><TableCells><TableCell><ReportItems>{item}</ReportItems></TableCell></TableCells></TableRow>";

        private static string Table(int? z, string details, string header = "") =>
            $@"<Table {Name()}><DataSetName>Data</DataSetName>{Z(z)}<TableColumns><TableColumn><Width>100pt</Width></TableColumn></TableColumns>
              {(header == "" ? "" : $"<Header><TableRows>{header}</TableRows><RepeatOnNewPage>true</RepeatOnNewPage></Header>")}
              <Details><TableRows>{details}</TableRows></Details></Table>";

        private static string Matrix(int? z, string item) => $@"<Matrix {Name()}><DataSetName>Data</DataSetName>{Z(z)}
              <ColumnGroupings><ColumnGrouping><Height>20pt</Height><DynamicColumns><Grouping {Name()}>{ByName}</Grouping><ReportItems>{Text("column")}</ReportItems></DynamicColumns></ColumnGrouping></ColumnGroupings>
              <RowGroupings><RowGrouping><Width>30pt</Width><DynamicRows><Grouping {Name()}>{ByName}</Grouping><ReportItems>{Text("row")}</ReportItems></DynamicRows></RowGrouping></RowGroupings>
              <MatrixColumns><MatrixColumn><Width>100pt</Width></MatrixColumn></MatrixColumns>
              <MatrixRows><MatrixRow><Height>40pt</Height><MatrixCells><MatrixCell><ReportItems>{item}</ReportItems></MatrixCell></MatrixCells></MatrixRow></MatrixRows></Matrix>";

        private static string Tablix(int? z, string item, string columns, string rows) => $@"<Tablix {Name()}>
              <TablixBody>
                <TablixColumns><TablixColumn><Width>100pt</Width></TablixColumn></TablixColumns>
                <TablixRows><TablixRow><Height>40pt</Height><TablixCells><TablixCell><CellContents>{item}</CellContents></TablixCell></TablixCells></TablixRow></TablixRows>
              </TablixBody>
              <TablixColumnHierarchy><TablixMembers>{columns}</TablixMembers></TablixColumnHierarchy>
              <TablixRowHierarchy><TablixMembers>{rows}</TablixMembers></TablixRowHierarchy>
              <DataSetName>Data</DataSetName><Width>100pt</Width><Height>40pt</Height>{Z(z)}</Tablix>";

        private static string Rows(int? z, string item) => Tablix(z, item, "<TablixMember />", $"<TablixMember><Group {Name()} /></TablixMember>");

        private static string Pivot(int? z, string item)
        {
            string Member(string size) => $"<TablixMember><Group {Name()}>{ByName}</Group><TablixHeader><Size>{size}</Size><CellContents>{Text("heading")}</CellContents></TablixHeader></TablixMember>";
            return Tablix(z, item, Member("20pt"), Member("30pt"))
                .Replace("<TablixBody>", $"<TablixCorner><TablixCornerRows><TablixCornerRow><TablixCornerCell><CellContents>{Text("corner")}</CellContents></TablixCornerCell></TablixCornerRow></TablixCornerRows></TablixCorner><TablixBody>");
        }

        private string Subreport(int? z, string items, string name)
        {
            File.WriteAllText(Path.Combine(_folder, name + ".rdl"), Report(items));
            return $"<Subreport {Name()}><ReportName>{name}</ReportName><Height>40pt</Height><Width>100pt</Width>{Z(z)}</Subreport>";
        }

        #endregion

        private static DataTable Data(string name, int rows)
        {
            var table = new DataTable();
            table.Columns.Add("V", typeof(string));
            for (int i = 0; i < rows; i++)
                table.Rows.Add(name + i);
            return table;
        }

        // What each page draws, in order: a text's value, a rectangle's colour. What has neither is left out.
        private async Task<string[]> Drawn(string rdl, int rows = 1)
        {
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native, Folder = _folder }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Array.Empty<object>()));
            await report.DataSets["Data"].SetData(Data("r", rows));
            report.SubreportDataRetrieval += (_, e) => e.Report.DataSets["Data"].SetData(Data("s", 5)).GetAwaiter().GetResult();
            await report.RunGetData(null);
            using Pages pages = await report.BuildPages();
            string[] Read() => pages.Cast<Page>().Select(p => string.Join(" ", p.Cast<PageItem>()
                .Select(i => i is PageText t ? t.Text : i.SI.BackgroundColor.IsEmpty ? null : i.SI.BackgroundColor.Name)
                .Where(s => !string.IsNullOrEmpty(s)))).ToArray();
            string[] drawn = Read();
            pages.SortPageItems();
            Assert.That(Read(), Is.EqualTo(drawn), "sorting again changes nothing");
            return drawn;
        }

        private static string Contents => Box("Orange", 5, Box("Blue", 3, Text("text")) + Text("below", 1, top: 20));

        private string Place(string place) => place switch
        {
            "body" => Report(Contents),
            "page header" => Report(Text("body"), header: Contents),
            "page footer" => Report(Text("body"), footer: Contents),
            "rectangle" => Report(Box("Red", 9, Contents)),
            "list" => Report(List(9, Contents)),
            "table" => Report(Table(4, TableRow(Contents))),
            "matrix" => Report(Matrix(4, Contents)),
            "tablix" => Report(Rows(4, Contents), ns: Ns2008),
            "pivot" => Report(Pivot(4, Contents), ns: Ns2008),
            "subreport" => Report(Subreport(4, Contents, "contents")),
            _ => throw new ArgumentException(place),
        };

        [Test]
        public async Task WhatARectangleHolds_IsDrawnOverIt(
            [Values("body", "page header", "page footer", "rectangle", "list", "table", "matrix", "tablix", "pivot", "subreport")] string place)
        {
            string drawn = (await Drawn(Place(place))).Single();

            Assert.That(drawn, Does.Contain("Orange below Blue text"));
            if (place == "rectangle")
                Assert.That(drawn, Does.StartWith("Red"));
            if (place == "list")
                Assert.That(drawn, Does.StartWith("Orange Orange"));
        }

        [Test]
        public async Task EachRecordOfAList_IsDrawnOverItsOwnBox()
        {
            Assert.That(await Drawn(Report(List(2, Text("=Fields!V.Value"))), rows: 2), Is.EqualTo(new[] { "Orange r0 Orange r1" }));
        }

        // The contents' own ZIndex, 9, does not bring them in front of what is over their container.
        [Test]
        public async Task WhatAContainerHolds_GoesWhereItDoesAmongTheItemsBesideIt(
            [Values("rectangle", "list", "table", "matrix", "tablix", "pivot", "subreport")] string container)
        {
            string item = Text("inside", 9);
            string rdl = container switch
            {
                "rectangle" => Box("Orange", 2, item),
                "list" => List(2, item),
                "table" => Table(2, TableRow(item)),
                "matrix" => Matrix(2, item),
                "tablix" => Rows(2, item),
                "pivot" => Pivot(2, item),
                _ => Subreport(2, item, "beside"),
            };
            string all = Text("over", 3) + rdl + Text("under", 1);
            string[] drawn = (await Drawn(Report(all, ns: container is "tablix" or "pivot" ? Ns2008 : Ns2005))).Single().Split(' ');

            Assert.That(drawn.First(), Is.EqualTo("under"));
            Assert.That(drawn.Last(), Is.EqualTo("over"));
            Assert.That(drawn, Does.Contain("inside"));
        }

        [Test]
        public async Task TheItemsOfThePageHeader_AreNotOrderedAmongThoseOfTheBody()
        {
            Assert.That(await Drawn(Report(Text("body", 5), header: Text("header", 2) + Text("first", 1), footer: Text("footer"))),
                Is.EqualTo(new[] { "body first header footer" }));
        }

        [Test]
        public async Task TheCellsOfATable_AreDrawnInTheirOrder()
        {
            Assert.That(await Drawn(Report(Table(1, TableRow(Text("a", 9), 10) + TableRow(Text("b", 3), 10)) + Text("over", 2))),
                Is.EqualTo(new[] { "a b over" }));
        }

        [Test]
        public async Task ARectangleThatRunsOnToLaterPages_IsBeneathItsContentsOnEach()
        {
            string table = Table(null, TableRow(Text("=Fields!V.Value"), 100));
            string[] drawn = await Drawn(Report(Text("under", 1) + Box("Red", 4, Box("Orange", 3, table)) + Text("over", 6)), rows: 5);

            Assert.That(drawn, Is.EqualTo(new[] { "under Red Orange r0 r1 r2 over", "Red Orange r3 r4" }));
        }

        // The table around a subreport prints its header on the pages the subreport goes on to.
        [Test]
        public async Task ARepeatedHeader_IsDrawnOverTheRectangleThatRunsOnUnderIt()
        {
            string sub = Subreport(2, Table(3, TableRow(Text("=Fields!V.Value"), 100), TableRow(Text("inner"), 10)), "long");

            Assert.That(await Drawn(Report(Table(4, TableRow(Box("Orange", 5, sub)), TableRow(Text("header"), 20)))),
                Is.EqualTo(new[] { "header Orange inner s0 s1", "Orange inner s2 s3 header", "Orange inner s4 header" }));
        }

        // The engine runs the items of such a rectangle itself, to place the break.
        [Test]
        public async Task WhatARectangleWithASubreportThatStartsAPageHolds_IsDrawnOverIt()
        {
            const string startsPage = "<Custom><SubreportStartsPage>true</SubreportStartsPage></Custom>";
            string band = Box("Orange", 5, Text("last", 2) + Text("first", 1), startsPage);

            Assert.That(await Drawn(Report(Table(4, TableRow(band)))), Is.EqualTo(new[] { "Orange first last" }));
        }

        // A negative ZIndex is beneath the page, out of whatever holds it; what a rectangle with one
        // holds stays where the rectangle is.
        [Test]
        public async Task ANegativeZIndex_IsBeneathTheWholePage()
        {
            string held = Box("Red", 5, Box("Blue", -2, Text("text")));
            Assert.That(await Drawn(Report(Text("body") + held, header: Text("mark", -1))), Is.EqualTo(new[] { "Blue mark body Red text" }));
        }

        [Test]
        public async Task WhatARectangleDrawnBeneathHolds_KeepsItsOwnOrder([Values(-1, 0)] int zindex)
        {
            const string beneath = "<Custom><DrawBeneath>true</DrawBeneath></Custom>";
            string backdrop = Box("Red", zindex, Text("top", 3) + Box("Blue", 2, Text("in")) + Text("low", 1), beneath);

            Assert.That(await Drawn(Report(Table(null, TableRow(backdrop, 0) + TableRow(Text("row"), 10)))),
                Is.EqualTo(new[] { "Red low Blue in top row" }));
        }

        // Without a ZIndex the page is not sorted at all.
        [Test]
        public async Task WithoutAZIndex_ItemsAreDrawnAsTheyAreLaidOut()
        {
            Assert.That(await Drawn(Report(Box("Red", null, Text("a") + Box("Blue", null, Text("b"))) + Text("c", top: 50))), Is.EqualTo(new[] { "Red a Blue b c" }));
        }
    }
}
#endif
