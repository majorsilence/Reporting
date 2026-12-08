using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A chart's PlotArea can say where its frame sits in the chart: <c>Bounds</c>, the left,
    /// top, right and bottom edges as percentages of the chart's width and height. The plot
    /// area then takes that place whatever room the title, axis labels and legend ask for.
    /// Without it the plot area fills what they leave, as before.
    /// </summary>
    [TestFixture]
    public class ChartPlotAreaBoundsTests
    {
        [Test]
        public void Bounds_AreFourPercentages_LeftTopRightBottom ()
        {
            Assert.That (PlotArea.ParseBounds ("10.5% 19.2% 81.2% 64.7%"), Is.EqualTo (new[] { 0.105, 0.192, 0.812, 0.647 }).Within (1e-9));
            Assert.That (PlotArea.ParseBounds (" 0 0 100 100 "), Is.EqualTo (new[] { 0.0, 0.0, 1.0, 1.0 }).Within (1e-9));
        }

        [TestCase ("")]
        [TestCase ("10% 20% 80%")]
        [TestCase ("80% 20% 10% 60%")]
        [TestCase ("10% 60% 80% 20%")]
        [TestCase ("10% 20% 120% 60%")]
        [TestCase ("a b c d")]
        public void BoundsThatDescribeNoRectangle_AreNotTaken (string text)
        {
            Assert.That (PlotArea.ParseBounds (text), Is.Null);
        }

        private const string Rdl2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";

        private static string Report (string plotArea) => $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<Report xmlns=""{Rdl2005}"">
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>DS1</DataSourceName><CommandText>/* Local Query */</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field><Field Name=""Amount""><DataField>Amount</DataField><TypeName>System.Double</TypeName></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>3in</Height><ReportItems>
    <Chart Name=""Chart1""><DataSetName>Data</DataSetName><Top>0in</Top><Left>0in</Left><Width>4in</Width><Height>2.5in</Height>
      <Type>Line</Type>
      <CategoryGroupings><CategoryGrouping><DynamicCategories>
        <Grouping Name=""Names""><GroupExpressions><GroupExpression>=Fields!Name.Value</GroupExpression></GroupExpressions></Grouping>
        <Label>=Fields!Name.Value</Label>
      </DynamicCategories></CategoryGrouping></CategoryGroupings>
      <CategoryAxis><Axis><Visible>true</Visible></Axis></CategoryAxis>
      <ValueAxis><Axis><Visible>true</Visible><MajorGridLines><ShowGridLines>true</ShowGridLines></MajorGridLines></Axis></ValueAxis>
      <PlotArea><Style><BorderStyle><Default>Solid</Default></BorderStyle></Style>{plotArea}</PlotArea>
      <ChartData><ChartSeries><DataPoints><DataPoint><DataValues><DataValue><Value>=Sum(Fields!Amount.Value)</Value></DataValue></DataValues></DataPoint></DataPoints></ChartSeries></ChartData>
    </Chart>
  </ReportItems></Body>
  <Width>6in</Width>
</Report>";

        private static async Task<(string[] Errors, byte[] Output)> Render (string plotArea)
        {
            RdlEngineConfig.RdlEngineConfigInit ();
            var parser = new RDLParser (Report (plotArea)) { SkipDatabaseSchemaValidation = true };
            using var report = await parser.Parse ();
            Assert.That (report.ErrorMaxSeverity, Is.LessThanOrEqualTo (4),
                string.Join (" | ", report.ErrorItems?.Cast<string> () ?? Enumerable.Empty<string> ()));
            string[] parseErrors = report.ErrorItems?.Cast<string> ().ToArray () ?? new string[0];
            var table = new DataTable ();
            table.Columns.Add ("Name", typeof (string));
            table.Columns.Add ("Amount", typeof (double));
            table.Rows.Add ("A", 120.0);
            table.Rows.Add ("B", 241.0);
            await report.DataSets["Data"].SetData (table);
            await report.RunGetData (null);
            using var memory = new MemoryStreamGen ();
            await report.RunRender (memory, OutputPresentationType.PDF);
            var errors = parseErrors.Concat (report.ErrorItems?.Cast<string> () ?? Enumerable.Empty<string> ()).ToArray ();
            return (errors, ((System.IO.MemoryStream) memory.GetStream ()).ToArray ());
        }

        [Test]
        public async Task APlotAreaWithBounds_IsDrawnThere ()
        {
            var plain = await Render ("");
            var placed = await Render ("<Bounds>30% 30% 70% 60%</Bounds>");
            var again = await Render ("<Bounds>30% 30% 70% 60%</Bounds>");

            Assert.That (placed.Errors.Where (e => e.Contains ("PlotArea")), Is.Empty);
            Assert.That (placed.Errors.Where (e => e.Contains ("Chart drawing stopped early")), Is.Empty);
            Assert.That (placed.Output.Length, Is.EqualTo (again.Output.Length));
            Assert.That (placed.Output.Length, Is.Not.EqualTo (plain.Output.Length), "the bounds moved nothing");
        }

        [Test]
        public async Task BoundsThatCannotBeRead_AreReported_AndTheChartDrawsAsBefore ()
        {
            var plain = await Render ("");
            var bad = await Render ("<Bounds>wide</Bounds>");

            Assert.That (bad.Errors.Where (e => e.Contains ("PlotArea Bounds")), Is.Not.Empty);
            Assert.That (bad.Output.Length, Is.EqualTo (plain.Output.Length));
        }
    }
}
