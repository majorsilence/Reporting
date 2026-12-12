using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A chart's Custom palette can list its colours, in order, in CustomPaletteColors. The
    /// nth series is drawn in the nth colour, the list starting over past its end. A Custom
    /// palette took its colours only from each static series' own colour, so a chart whose
    /// series come from a grouping had no way to name them.
    /// </summary>
    [TestFixture]
    public class ChartCustomPaletteTests
    {
        [SetUp]
        public void Prepare () => RdlEngineConfig.RdlEngineConfigInit ();

        private const string Rdl2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";
        private const string Rdl2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        private static string Report (string palette) => @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""" + Rdl2005 + @""">
  <PageWidth>8.5in</PageWidth><PageHeight>11in</PageHeight>
  <Width>7.5in</Width>
  <DataSources><DataSource Name=""DS""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString></ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>DS</DataSourceName><CommandText>select</CommandText></Query>
    <Fields>
      <Field Name=""C""><DataField>C</DataField><TypeName>System.String</TypeName></Field>
      <Field Name=""S""><DataField>S</DataField><TypeName>System.String</TypeName></Field>
      <Field Name=""V""><DataField>V</DataField><TypeName>System.Double</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>4in</Height><ReportItems>
    <Chart Name=""Columns""><Top>0in</Top><Left>0in</Left><Width>4in</Width><Height>3in</Height>
      <DataSetName>Data</DataSetName><Type>Column</Type>" + palette + @"
      <CategoryGroupings><CategoryGrouping><DynamicCategories>
        <Grouping Name=""ByC""><GroupExpressions><GroupExpression>=Fields!C.Value</GroupExpression></GroupExpressions></Grouping>
        <Label>=Fields!C.Value</Label>
      </DynamicCategories></CategoryGrouping></CategoryGroupings>
      <SeriesGroupings><SeriesGrouping><DynamicSeries>
        <Grouping Name=""ByS""><GroupExpressions><GroupExpression>=Fields!S.Value</GroupExpression></GroupExpressions></Grouping>
        <Label>=Fields!S.Value</Label>
      </DynamicSeries></SeriesGrouping></SeriesGroupings>
      <ChartData><ChartSeries><DataPoints><DataPoint><DataValues><DataValue><Value>=Sum(Fields!V.Value)</Value></DataValue></DataValues></DataPoint></DataPoints></ChartSeries></ChartData>
    </Chart>
  </ReportItems></Body>
</Report>";

        private const string SteelBlueAndOrange =
            "<Palette>Custom</Palette><CustomPaletteColors><CustomPaletteColor>#3A6598</CustomPaletteColor><CustomPaletteColor>#EFA252</CustomPaletteColor></CustomPaletteColors>";

        // How many of the chart's pixels are each colour asked about.
        private static async Task<Dictionary<string, int>> Pixels (string palette, int series, params string[] colours)
        {
            using var report = await new RDLParser (Report (palette)).Parse ();
            Assert.That (report.ErrorMaxSeverity, Is.LessThanOrEqualTo (4),
                string.Join (" | ", report.ErrorItems?.Cast<string> () ?? Enumerable.Empty<string> ()));
            var data = new DataTable ();
            data.Columns.Add ("C", typeof (string));
            data.Columns.Add ("S", typeof (string));
            data.Columns.Add ("V", typeof (double));
            for (int s = 0; s < series; s++)
                data.Rows.Add ("a", "series " + s, 10.0 + s);
            await report.DataSets["Data"].SetData (data);
            await report.RunGetData (null);
            var pages = await report.BuildPages ();

            var image = pages[0].OfType<PageImage> ().Single ();
            using var bitmap = SkiaSharp.SKBitmap.Decode (image.GetImageData ());
            // The page image is encoded with a colour a step or two off here and there.
            var wanted = colours.Select (c => (Key: c, Colour: System.Drawing.ColorTranslator.FromHtml (c))).ToList ();
            var counts = colours.ToDictionary (c => c, c => 0);
            for (int y = 0; y < bitmap.Height; y++)
                for (int x = 0; x < bitmap.Width; x++) {
                    var p = bitmap.GetPixel (x, y);
                    foreach (var (key, c) in wanted)
                        if (System.Math.Abs (p.Red - c.R) <= 3 && System.Math.Abs (p.Green - c.G) <= 3 && System.Math.Abs (p.Blue - c.B) <= 3)
                            counts[key]++;
                }
            return counts;
        }


        [Test]
        public async Task SeriesFromAGrouping_AreDrawnInTheListedColours ()
        {
            var counts = await Pixels (SteelBlueAndOrange, 2, "#3A6598", "#EFA252", "#0000FF", "#FF0000");

            Assert.Multiple (() => {
                Assert.That (counts["#3A6598"], Is.GreaterThan (100), "the first series");
                Assert.That (counts["#EFA252"], Is.GreaterThan (100), "the second series");
                Assert.That (counts["#0000FF"] + counts["#FF0000"], Is.Zero, "the default palette's blue and red");
            });
        }

        [Test]
        public async Task PastTheLastColour_TheListStartsOver ()
        {
            var two = await Pixels (SteelBlueAndOrange, 2, "#3A6598", "#EFA252");
            var three = await Pixels (SteelBlueAndOrange, 3, "#3A6598", "#EFA252", "#008000");

            Assert.Multiple (() => {
                Assert.That (three["#008000"], Is.Zero, "the default palette's third colour");
                Assert.That (three["#3A6598"], Is.GreaterThan (two["#3A6598"]), "the third series takes the first colour");
            });
        }

        [Test]
        public async Task WithoutAList_TheDefaultPaletteIsDrawn ()
        {
            var counts = await Pixels ("", 2, "#3A6598", "#0000FF", "#FF0000");

            Assert.Multiple (() => {
                Assert.That (counts["#3A6598"], Is.Zero);
                Assert.That (counts["#0000FF"], Is.GreaterThan (100));
                Assert.That (counts["#FF0000"], Is.GreaterThan (100));
            });
        }

        [Test]
        public async Task AColourThatIsNotOne_IsReportedAndLeftOut ()
        {
            var xml = Report ("<Palette>Custom</Palette><CustomPaletteColors><CustomPaletteColor>NotAColour</CustomPaletteColor><CustomPaletteColor>#EFA252</CustomPaletteColor></CustomPaletteColors>");
            using var report = await new RDLParser (xml).Parse ();
            var chart = (Chart) report.ReportDefinition.Body.ReportItems.Items[0];

            Assert.That (chart.CustomPaletteColors.Select (c => c.ToArgb ()), Is.EqualTo (new[] { System.Drawing.Color.FromArgb (0xEF, 0xA2, 0x52).ToArgb () }));
            Assert.That (report.ErrorItems.Cast<string> ().Any (e => e.Contains ("NotAColour")), Is.True);
        }

        // RDL 2008's ChartCustomPaletteColors, which the engine reported as unsupported and
        // dropped, become the engine's list; and the engine's list is written back as them.
        private static string Chart2008 (string colours) => @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""" + Rdl2008 + @""">
  <DataSources><DataSource Name=""DS""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString></ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>DS</DataSourceName><CommandText>select</CommandText></Query>
    <Fields><Field Name=""C""><DataField>C</DataField></Field><Field Name=""V""><DataField>V</DataField><TypeName>System.Double</TypeName></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>4in</Height><ReportItems>
    <Chart Name=""Revenue""><Top>0in</Top><Left>0in</Left><Width>4in</Width><Height>3in</Height>
      <ChartCategoryHierarchy><ChartMembers><ChartMember>
        <Group Name=""ByC""><GroupExpressions><GroupExpression>=Fields!C.Value</GroupExpression></GroupExpressions></Group>
        <Label>=Fields!C.Value</Label>
      </ChartMember></ChartMembers></ChartCategoryHierarchy>
      <ChartSeriesHierarchy><ChartMembers><ChartMember><Label>V</Label></ChartMember></ChartMembers></ChartSeriesHierarchy>
      <ChartData><ChartSeriesCollection><ChartSeries Name=""V"">
        <ChartDataPoints><ChartDataPoint><ChartDataPointValues><Y>=Sum(Fields!V.Value)</Y></ChartDataPointValues></ChartDataPoint></ChartDataPoints>
        <Type>Column</Type><Subtype>Plain</Subtype>
      </ChartSeries></ChartSeriesCollection></ChartData>
      <ChartAreas><ChartArea Name=""Default""/></ChartAreas>
      <Palette>Custom</Palette>
      " + colours + @"
      <DataSetName>Data</DataSetName>
    </Chart>
  </ReportItems></Body>
  <Width>6in</Width><Page><PageHeight>11in</PageHeight><PageWidth>8.5in</PageWidth></Page>
</Report>";

        [Test]
        public async Task ARdl2008ChartsCustomPaletteColours_AreKept ()
        {
            var xml = Chart2008 ("<ChartCustomPaletteColors><ChartCustomPaletteColor>#3A6598</ChartCustomPaletteColor><ChartCustomPaletteColor>Orange</ChartCustomPaletteColor></ChartCustomPaletteColors>");
            var parser = new RDLParser (xml) { SkipDatabaseSchemaValidation = true };
            using var report = await parser.Parse ();
            var chart = (Chart) report.ReportDefinition.Body.ReportItems.Items[0];

            Assert.That (chart.CustomPaletteColors.Select (c => c.ToArgb ()),
                Is.EqualTo (new[] { System.Drawing.Color.FromArgb (0x3A, 0x65, 0x98).ToArgb (), System.Drawing.Color.Orange.ToArgb () }));
            Assert.That ((report.ErrorItems?.Cast<string> () ?? Enumerable.Empty<string> ()).Where (e => e.Contains ("Chart 'Revenue'")), Is.Empty);
        }

        [Test]
        public async Task ARdl2008PaletteColourGivenByAnExpression_IsReported ()
        {
            var xml = Chart2008 ("<ChartCustomPaletteColors><ChartCustomPaletteColor>=Parameters!Colour.Value</ChartCustomPaletteColor></ChartCustomPaletteColors>");
            var parser = new RDLParser (xml) { SkipDatabaseSchemaValidation = true };
            using var report = await parser.Parse ();
            var chart = (Chart) report.ReportDefinition.Body.ReportItems.Items[0];

            Assert.That (chart.CustomPaletteColors, Is.Empty);
            Assert.That (report.ErrorItems.Cast<string> ().Any (e => e.Contains ("Chart 'Revenue'") && e.Contains ("custom palette colours")), Is.True);
        }

        [Test]
        public void TheEnginesList_IsWrittenBackAsRdl2008s ()
        {
            var doc = new XmlDocument ();
            doc.LoadXml (Report (SteelBlueAndOrange).Replace ("<?xml version=\"1.0\" encoding=\"utf-8\"?>", ""));
            var chart = (XmlElement) doc.GetElementsByTagName ("Chart")[0];

            var rich = Rdl2008ChartConverter.FromEngine (chart);
            var colours = rich.GetElementsByTagName ("ChartCustomPaletteColor").Cast<XmlElement> ().Select (e => e.InnerText).ToArray ();

            Assert.That (colours, Is.EqualTo (new[] { "#3A6598", "#EFA252" }));
            Assert.That (rich.GetElementsByTagName ("CustomPaletteColors").Count, Is.Zero);
        }
    }
}
