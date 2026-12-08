using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A Row legend wider than its chart is broken into rows of as many entries as fit, each in
    /// a cell as wide as the widest entry. One that fits stays the single row it was.
    /// </summary>
    [TestFixture]
    public class ChartLegendWrapTests
    {
        private const string Rdl2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";

        [Test]
        public void ARowThatFits_IsNotBroken ()
        {
            Assert.That (ChartBase.LegendRowEntries (rowWidth: 300, cellWidth: 60, entries: 5, available: 300), Is.EqualTo (5));
            Assert.That (ChartBase.LegendRowEntries (rowWidth: 80, cellWidth: 90, entries: 1, available: 50), Is.EqualTo (1));
        }

        [Test]
        public void ARowWiderThanItsRoom_HoldsAsManyCellsAsFit ()
        {
            Assert.That (ChartBase.LegendRowEntries (rowWidth: 360, cellWidth: 30, entries: 12, available: 285), Is.EqualTo (9));
            Assert.That (ChartBase.LegendRowEntries (rowWidth: 301, cellWidth: 60, entries: 5, available: 300), Is.EqualTo (4),
                "entries of unequal widths just too wide for the row: the equal cells still break it");
            Assert.That (ChartBase.LegendRowEntries (rowWidth: 400, cellWidth: 200, entries: 2, available: 100), Is.EqualTo (1),
                "a cell wider than the room still takes a row");
        }

        private static string Report (string width, string bounds) => $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<Report xmlns=""{Rdl2005}"">
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>DS1</DataSourceName><CommandText>/* Local Query */</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field><Field Name=""Series""><DataField>Series</DataField></Field><Field Name=""Amount""><DataField>Amount</DataField><TypeName>System.Double</TypeName></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>3in</Height><ReportItems>
    <Chart Name=""Chart1""><DataSetName>Data</DataSetName><Top>0in</Top><Left>0in</Left><Width>{width}</Width><Height>2.5in</Height>
      <Type>Line</Type>
      <Legend><Visible>true</Visible><Position>BottomCenter</Position><Layout>Row</Layout><Style><FontSize>8pt</FontSize><BorderStyle><Default>Solid</Default></BorderStyle></Style>{bounds}</Legend>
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

        private static async Task<(string[] Errors, byte[] Output)> Render (string width, int series, string bounds = "")
        {
            RdlEngineConfig.RdlEngineConfigInit ();
            var parser = new RDLParser (Report (width, bounds)) { SkipDatabaseSchemaValidation = true };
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

        [TestCase ("")]
        [TestCase ("<Bounds>10% 85% 90% 95%</Bounds>")]
        public async Task ALegendOfManySeries_IsDrawnInRows (string bounds)
        {
            var result = await Render ("3in", 14, bounds);

            Assert.That (result.Errors.Where (e => e.Contains ("Chart drawing stopped early") || e.Contains ("Legend")), Is.Empty);
            Assert.That (result.Output.Length, Is.GreaterThan (1000));
        }
    }
}
