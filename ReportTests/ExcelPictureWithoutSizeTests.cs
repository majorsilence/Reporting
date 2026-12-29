#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// What fills a table or matrix cell needs no Width or Height, and designers leave them out. The Excel
    /// export of a chart, image, custom report item or map without either failed with a
    /// NullReferenceException. Such a picture has the size it has on a page: its cell's, or what is left
    /// of the container it is in.
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class ExcelPictureWithoutSizeTests
    {
        private const string Ns2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";
        private const string Ns2010 = "http://schemas.microsoft.com/sqlserver/reporting/2010/01/reportdefinition";

        // A 1x1 PNG.
        private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

        // Ten by ten degrees, as Report Builder embeds a shape.
        private const string Square = "5hAAAAEEBQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACRAAAAAAAAAJEAAAAAAAAAkQAAAAAAAACRAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAAIAAAAAAQAAAP////8AAAAAAw==";

        private readonly bool _native;

        public ExcelPictureWithoutSizeTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        #region The reports

        public enum Picture { Chart, Image, CustomReportItem, Map }

        /// <summary>What holds the picture.</summary>
        public enum Place { Cell, HeaderCell, CellOverColumns, CellOverRows, CellBesideTextThatGrows, CellOfATableInAList, RectangleInACell, MatrixCell, Rectangle, Body }

        private const string DataSetName = "<DataSetName>Data</DataSetName>";
        private const string ByNumber = "<GroupExpressions><GroupExpression>=Fields!Number.Value</GroupExpression></GroupExpressions>";

        private static string Text(string name, string value = "text", string elements = "") => $@"<Textbox Name=""{name}""><Value>{value}</Value>{elements}</Textbox>";

        private static string Item(Picture picture, string elements = "", bool is2008 = false) => picture switch
        {
            Picture.Image => $@"<Image Name=""P"">{elements}<Source>Embedded</Source><Value>Dot</Value></Image>",
            Picture.CustomReportItem => $@"<CustomReportItem Name=""P"">{elements}<Type>QrCode</Type><CustomProperties><CustomProperty><Name>Code</Name><Value>CODE</Value></CustomProperty></CustomProperties></CustomReportItem>",
            Picture.Map => $@"<Map Name=""P"">{elements}<MapViewport><MapCoordinateSystem>Geographic</MapCoordinateSystem><MapProjection>Equirectangular</MapProjection><MapDataBoundView /></MapViewport>
                <MapLayers><MapPolygonLayer Name=""Square""><MapPolygons><MapPolygon><VectorData>{Square}</VectorData></MapPolygon></MapPolygons></MapPolygonLayer></MapLayers></Map>",
            _ when is2008 => $@"<Chart Name=""P"">{elements}{DataSetName}
                <ChartCategoryHierarchy><ChartMembers><ChartMember><Group Name=""PGroup"">{ByNumber}</Group></ChartMember></ChartMembers></ChartCategoryHierarchy>
                <ChartSeriesHierarchy><ChartMembers><ChartMember><Label>Sum</Label></ChartMember></ChartMembers></ChartSeriesHierarchy>
                <ChartData><ChartSeriesCollection><ChartSeries Name=""S""><ChartDataPoints><ChartDataPoint><ChartDataPointValues><Y>=Sum(Fields!Number.Value)</Y></ChartDataPointValues></ChartDataPoint></ChartDataPoints><Type>Column</Type></ChartSeries></ChartSeriesCollection></ChartData>
                <ChartAreas><ChartArea Name=""Default"" /></ChartAreas></Chart>",
            _ => $@"<Chart Name=""P"">{elements}{DataSetName}<Type>Column</Type><Subtype>Plain</Subtype>
                <CategoryGroupings><CategoryGrouping><DynamicCategories><Grouping Name=""PGroup"">{ByNumber}</Grouping></DynamicCategories></CategoryGrouping></CategoryGroupings>
                <ChartData><ChartSeries><DataPoints><DataPoint><DataValues><DataValue><Value>=Sum(Fields!Number.Value)</Value></DataValue></DataValues></DataPoint></DataPoints></ChartSeries></ChartData></Chart>",
        };

        private static string Row(int height, params string[] cells) =>
            $"<TableRow><Height>{height}pt</Height><TableCells>{string.Concat(cells.Select(c => $"<TableCell>{c}</TableCell>"))}</TableCells></TableRow>";

        private static string Items(string item) => $"<ReportItems>{item}</ReportItems>";

        // Columns of 60 and 90 points, and a row of 40 with the picture in it.
        private static string Table(string rows, string dataSetName = DataSetName, string section = "Details") => $@"<Table Name=""T"">{dataSetName}
              <TableColumns><TableColumn><Width>60pt</Width></TableColumn><TableColumn><Width>90pt</Width></TableColumn></TableColumns>
              <{section}><TableRows>{rows}</TableRows></{section}>
            </Table>";

        private static string Holding(Place place, string item)
        {
            string inRow = Row(40, Items(item), Items(Text("Beside")));
            return place switch
            {
                Place.Cell => Table(inRow),
                Place.HeaderCell => Table(inRow, section: "Header"),
                Place.CellOverColumns => Table(Row(40, "<ColSpan>2</ColSpan>" + Items(item))),
                Place.CellOverRows => Table(Row(40, "<RowSpan>2</RowSpan>" + Items(item), Items(Text("Beside"))) + Row(30, Items(Text("Below")))),
                Place.CellBesideTextThatGrows => Table(Row(40, Items(item), Items(Text("Beside", string.Join(" ", Enumerable.Repeat("many words", 30)), "<CanGrow>true</CanGrow>")))),
                Place.CellOfATableInAList => $@"<List Name=""L"">{DataSetName}<Width>150pt</Width><Height>40pt</Height><Grouping Name=""ByNumber"">{ByNumber}</Grouping>{Items(Table(inRow, ""))}</List>",
                Place.RectangleInACell => Table(Row(40, Items($@"<Rectangle Name=""R"">{Items(item)}</Rectangle>"), Items(Text("Beside")))),
                Place.MatrixCell => $@"<Matrix Name=""M"">{DataSetName}
                    <ColumnGroupings><ColumnGrouping><Height>10pt</Height><StaticColumns><StaticColumn>{Items(Text("Title"))}</StaticColumn></StaticColumns></ColumnGrouping></ColumnGroupings>
                    <RowGroupings><RowGrouping><Width>20pt</Width><DynamicRows><Grouping Name=""ByNumber"">{ByNumber}</Grouping>{Items(Text("Number"))}</DynamicRows></RowGrouping></RowGroupings>
                    <MatrixColumns><MatrixColumn><Width>60pt</Width></MatrixColumn></MatrixColumns>
                    <MatrixRows><MatrixRow><Height>40pt</Height><MatrixCells><MatrixCell>{Items(item)}</MatrixCell></MatrixCells></MatrixRow></MatrixRows>
                  </Matrix>",
                Place.Rectangle => $@"<Rectangle Name=""R""><Width>100pt</Width><Height>50pt</Height>{Items(item)}</Rectangle>",
                _ => item,
            };
        }

        private static string Report(string ns, string items) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{ns}"">
  <Width>200pt</Width>
  <PageHeight>600pt</PageHeight><PageWidth>300pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
  <EmbeddedImages><EmbeddedImage Name=""Dot""><MIMEType>image/png</MIMEType><ImageData>{Png}</ImageData></EmbeddedImage></EmbeddedImages>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""Number""><DataField>Number</DataField><TypeName>Int32</TypeName></Field></Fields></DataSet></DataSets>
  <Body><Height>120pt</Height><ReportItems>{items}</ReportItems></Body>
</Report>";

        #endregion

        #region Its pictures

        private async Task<Report> Load(string rdl)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(8), string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Array.Empty<object>()));
            var table = new DataTable();
            table.Columns.Add("Number", typeof(int));
            table.Rows.Add(1);
            table.Rows.Add(2);
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);
            return report;
        }

        private static string Size(double width, double height) => FormattableString.Invariant($"{width:0.#} by {height:0.#}");

        private async Task<string[]> InExcel(string rdl, OutputPresentationType type = OutputPresentationType.Excel2007)
        {
            using var report = await Load(rdl);
            using var sg = new MemoryStreamGen();
            await report.RunRender(sg, type);
            using var zip = new ZipArchive(new MemoryStream(((MemoryStream)sg.GetStream()).ToArray()));
            var drawing = zip.GetEntry("xl/drawings/drawing1.xml");
            if (drawing == null)
                return Array.Empty<string>();
            using var reader = new StreamReader(drawing.Open());
            double Points(Group emu) => long.Parse(emu.Value, CultureInfo.InvariantCulture) / 12700.0;
            return Regex.Matches(reader.ReadToEnd(), @"<xdr:ext cx=""(-?\d+)"" cy=""(-?\d+)""/><xdr:pic>").Select(m => Size(Points(m.Groups[1]), Points(m.Groups[2]))).ToArray();
        }

        private async Task<string[]> OnPages(string rdl)
        {
            using var pages = await (await Load(rdl)).BuildPages();
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>().OfType<PageImage>()).Select(i => Size(i.W, i.H)).ToArray();
        }

        #endregion

        // Two records, each with the picture, where it is in something printed for each.
        [Test]
        public async Task WithoutASize_ItHasTheOneOnThePage([Values(Picture.Chart, Picture.Image, Picture.CustomReportItem)] Picture picture, [Values] Place place)
        {
            string rdl = Report(Ns2005, Holding(place, Item(picture)));

            string[] sizes = await InExcel(rdl);
            Assert.That(sizes, Is.EqualTo(await OnPages(rdl)));
            Assert.That(sizes.Length, Is.EqualTo(place is Place.HeaderCell or Place.Rectangle or Place.Body ? 1 : 2));
            string expected = place switch
            {
                Place.CellOverColumns => "150 by 40",
                Place.CellOverRows => "60 by 70",
                Place.Rectangle => "100 by 50",
                Place.Body => "200 by 120",
                Place.CellBesideTextThatGrows or Place.RectangleInACell => null,    // as on the page, whatever that is
                _ => "60 by 40",
            };
            if (expected != null)
                Assert.That(sizes, Has.All.EqualTo(expected));
            if (place == Place.CellBesideTextThatGrows)
                Assert.That(sizes, Has.None.EqualTo("60 by 40"));
        }

        // One that starts past the end of what it is in has no size, which is not a negative one.
        [Test]
        public async Task PastTheEndOfItsContainer_ItIsNotNegative()
        {
            string rdl = Report(Ns2005, Holding(Place.Rectangle, Item(Picture.Image, "<Top>70pt</Top><Left>30pt</Left>")));

            Assert.That(await InExcel(rdl), Is.EqualTo(new[] { "70 by 0" }));
        }

        [TestCase("<Width>25pt</Width>", "25 by 40")]
        [TestCase("<Height>15pt</Height>", "60 by 15")]
        [TestCase("<Width>25pt</Width><Height>15pt</Height>", "25 by 15")]
        public async Task ASizeOfItsOwn_IsKept(string size, string expected)
        {
            foreach (var picture in new[] { Picture.Chart, Picture.Image, Picture.CustomReportItem })
                Assert.That(await InExcel(Report(Ns2005, Holding(Place.Cell, Item(picture, size)))), Is.EqualTo(new[] { expected, expected }), picture.ToString());
        }

        // The workbook of the data alone has the images, not the charts.
        [Test]
        public async Task InAWorkbookOfTheData_ItHasTheSizeToo()
        {
            string rdl = Report(Ns2005, Holding(Place.Cell, Item(Picture.Image)));

            Assert.That(await InExcel(rdl, OutputPresentationType.Excel2007DataOnly), Is.EqualTo(new[] { "60 by 40", "60 by 40" }));
        }

        // As Microsoft's designers write them: a sparkline or indicator in a Tablix's cell has no size.
        [Test]
        public async Task InATablix_ItHasItsCells([Values] Picture picture, [Values("one cell", "over columns", "pivot")] string cell)
        {
            bool overColumns = cell == "over columns", pivot = cell == "pivot";
            string item = Item(picture, is2008: true);
            string cells = overColumns ? $"<TablixCell><CellContents>{item}<ColSpan>2</ColSpan></CellContents></TablixCell><TablixCell />"
                : pivot ? $"<TablixCell><CellContents>{item}</CellContents></TablixCell>"
                : $"<TablixCell><CellContents>{item}</CellContents></TablixCell><TablixCell><CellContents>{Text("Beside")}</CellContents></TablixCell>";
            string columns = pivot ? "<TablixColumn><Width>60pt</Width></TablixColumn>" : "<TablixColumn><Width>60pt</Width></TablixColumn><TablixColumn><Width>90pt</Width></TablixColumn>";
            string columnMembers = pivot ? $@"<TablixMember><Group Name=""ByNumber"">{ByNumber}</Group><TablixHeader><Size>10pt</Size><CellContents>{Text("Number")}</CellContents></TablixHeader></TablixMember>" : "<TablixMember /><TablixMember />";
            string rowMembers = pivot ? $@"<TablixMember><Group Name=""Row""><GroupExpressions><GroupExpression>=1</GroupExpression></GroupExpressions></Group><TablixHeader><Size>20pt</Size><CellContents>{Text("One")}</CellContents></TablixHeader></TablixMember>" : @"<TablixMember><Group Name=""Record"" /></TablixMember>";
            string rdl = Report(picture == Picture.Map ? Ns2010 : Ns2008, $@"<Tablix Name=""T"">{DataSetName}
                <TablixBody><TablixColumns>{columns}</TablixColumns><TablixRows><TablixRow><Height>40pt</Height><TablixCells>{cells}</TablixCells></TablixRow></TablixRows></TablixBody>
                <TablixColumnHierarchy><TablixMembers>{columnMembers}</TablixMembers></TablixColumnHierarchy>
                <TablixRowHierarchy><TablixMembers>{rowMembers}</TablixMembers></TablixRowHierarchy></Tablix>");

            string expected = overColumns ? "150 by 40" : "60 by 40";
            Assert.That(await InExcel(rdl), Is.EqualTo(new[] { expected, expected }));
            Assert.That(await OnPages(rdl), Is.EqualTo(new[] { expected, expected }));
        }
    }
}
#endif
