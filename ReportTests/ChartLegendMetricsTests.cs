using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A Row legend with Metrics set to Crystal is set out with the measures Crystal Reports
    /// gives one: equal cells sized to the widest label, a line with a marker on it for each
    /// series, rows a font size apart. Without Metrics a legend is drawn as before.
    /// </summary>
    [TestFixture]
    public class ChartLegendMetricsTests
    {
        private const string Rdl2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";

        // Crystal's own legend for a 5.25pt font (7 pixels) in a chart 291 pixels wide, whose
        // labels are 18 pixels wide: cells of 30 pixels, a frame of 67 by 14 for two entries.
        [Test]
        public void ARow_IsCellsOfTheWidestLabel_AndARowTallerThanItsRows ()
        {
            var row = CrystalLegendRow.Measure (fontPixels: 7, widestLabel: 18, entries: 2, chartWidth: 291);
            Assert.Multiple (() =>
            {
                Assert.That (row.Inset, Is.EqualTo (3));
                Assert.That (row.Line, Is.EqualTo (8));
                Assert.That (row.Marker, Is.EqualTo (4));
                Assert.That (row.TextOffset, Is.EqualTo (12));
                Assert.That (row.Cell, Is.EqualTo (30));
                Assert.That (row.PerRow, Is.EqualTo (2));
                Assert.That (row.Rows, Is.EqualTo (1));
                Assert.That (row.Width, Is.EqualTo (67));
                Assert.That (row.Height, Is.EqualTo (14));
            });
        }

        [Test]
        public void ANarrowLabel_StillHasAMinimumCell ()
        {
            var row = CrystalLegendRow.Measure (fontPixels: 7, widestLabel: 4, entries: 3, chartWidth: 291);
            Assert.That (row.Cell, Is.EqualTo (21));
            Assert.That (row.Width, Is.EqualTo (70));
        }

        [Test]
        public void ARowWiderThanTheChart_IsBrokenIntoRows ()
        {
            var row = CrystalLegendRow.Measure (fontPixels: 7, widestLabel: 18, entries: 12, chartWidth: 291);
            Assert.Multiple (() =>
            {
                Assert.That (row.PerRow, Is.EqualTo (9));
                Assert.That (row.Rows, Is.EqualTo (2));
                Assert.That (row.Width, Is.EqualTo (277));
                Assert.That (row.Height, Is.EqualTo (21));
            });
        }

        [Test]
        public void TheMeasures_FollowTheFontSize ()
        {
            var row = CrystalLegendRow.Measure (fontPixels: 14, widestLabel: 40, entries: 1, chartWidth: 600);
            Assert.That (row.Cell, Is.EqualTo (6 + 16 + 2 + 40));
            Assert.That (row.Height, Is.EqualTo (28));
        }

        private static string Report (string legend) => $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<Report xmlns=""{Rdl2005}"">
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>DS1</DataSourceName><CommandText>/* Local Query */</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field><Field Name=""Series""><DataField>Series</DataField></Field><Field Name=""Amount""><DataField>Amount</DataField><TypeName>System.Double</TypeName></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>3in</Height><ReportItems>
    <Chart Name=""Chart1""><DataSetName>Data</DataSetName><Top>0in</Top><Left>0in</Left><Width>3in</Width><Height>2.5in</Height>
      <Type>Line</Type>
      <Legend><Visible>true</Visible><Position>BottomCenter</Position><Layout>Row</Layout><Style><FontSize>8pt</FontSize><BorderStyle><Default>Solid</Default></BorderStyle></Style>{legend}</Legend>
      <SeriesGroupings><SeriesGrouping><DynamicSeries>
        <Grouping Name=""SeriesGroup""><GroupExpressions><GroupExpression>=Fields!Series.Value</GroupExpression></GroupExpressions></Grouping>
        <Label>=Fields!Series.Value</Label>
      </DynamicSeries></SeriesGrouping></SeriesGroupings>
      <CategoryGroupings><CategoryGrouping><DynamicCategories>
        <Grouping Name=""Names""><GroupExpressions><GroupExpression>=Fields!Name.Value</GroupExpression></GroupExpressions></Grouping>
        <Label>=Fields!Name.Value</Label>
      </DynamicCategories></CategoryGrouping></CategoryGroupings>
      <CategoryAxis><Axis><Visible>true</Visible></Axis></CategoryAxis>
      <ValueAxis><Axis><Visible>true</Visible><MajorGridLines><ShowGridLines>true</ShowGridLines></MajorGridLines></Axis></ValueAxis>
      <ChartData><ChartSeries><DataPoints><DataPoint><DataValues><DataValue><Value>=Sum(Fields!Amount.Value)</Value></DataValue></DataValues></DataPoint></DataPoints></ChartSeries></ChartData>
    </Chart>
  </ReportItems></Body>
  <Width>8in</Width>
</Report>";

        private static async Task<(string[] Errors, byte[] Output)> Render (string legend, int series)
        {
            RdlEngineConfig.RdlEngineConfigInit ();
            var parser = new RDLParser (Report (legend)) { SkipDatabaseSchemaValidation = true };
            using var report = await parser.Parse ();
            Assert.That (report.ErrorMaxSeverity, Is.LessThanOrEqualTo (4),
                string.Join (" | ", report.ErrorItems?.Cast<string> () ?? Enumerable.Empty<string> ()));
            string[] parseErrors = report.ErrorItems?.Cast<string> ().ToArray () ?? new string[0];
            var table = new DataTable ();
            table.Columns.Add ("Name", typeof (string));
            table.Columns.Add ("Series", typeof (string));
            table.Columns.Add ("Amount", typeof (double));
            for (int s = 0; s < series; s++)
            {
                table.Rows.Add ("A", "Series " + (s + 1), 100.0 + (10 * s));
                table.Rows.Add ("B", "Series " + (s + 1), 150.0 + (10 * s));
            }
            await report.DataSets["Data"].SetData (table);
            await report.RunGetData (null);
            using var memory = new MemoryStreamGen ();
            await report.RunRender (memory, OutputPresentationType.PDF);
            var errors = parseErrors.Concat (report.ErrorItems?.Cast<string> () ?? Enumerable.Empty<string> ()).ToArray ();
            return (errors, ((System.IO.MemoryStream) memory.GetStream ()).ToArray ());
        }

        [TestCase (2, "")]
        [TestCase (14, "")]
        [TestCase (14, "<Bounds>10% 85% 90% 95%</Bounds>")]
        public async Task ALegendWithCrystalsMetrics_IsDrawn_AndNotAsTheEnginesOwn (int series, string bounds)
        {
            var own = await Render (bounds, series);
            var crystal = await Render ("<Metrics>Crystal</Metrics>" + bounds, series);

            Assert.That (crystal.Errors.Where (e => e.Contains ("Chart drawing stopped early") || e.Contains ("Legend")), Is.Empty);
            Assert.That (crystal.Output.Length, Is.Not.EqualTo (own.Output.Length), "the metrics changed nothing");
        }
    }
}
