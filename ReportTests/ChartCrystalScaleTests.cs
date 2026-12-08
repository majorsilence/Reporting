using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A value axis with <c>fyi:Scale</c> set to Crystal takes the ends and interval Crystal
    /// Reports gives a chart of the same data: an interval of 1, 2, 4 or 5 times a power of
    /// ten, zero always on the axis, and each end the first interval at or beyond the data.
    /// The cases are what Crystal draws for a chart whose largest value is the first number.
    /// </summary>
    [TestFixture]
    public class ChartCrystalScaleTests
    {
        [TestCase (4, 4, 0.5)]
        [TestCase (8, 8, 1)]
        [TestCase (8.08, 9, 1)]
        [TestCase (8.2, 10, 2)]
        [TestCase (9, 10, 2)]
        [TestCase (16, 16, 2)]
        [TestCase (17.99, 18, 2)]
        [TestCase (18, 20, 4)]
        [TestCase (30.8, 32, 4)]
        [TestCase (31, 35, 5)]
        [TestCase (40, 40, 5)]
        [TestCase (45.9, 50, 5)]
        [TestCase (46, 50, 10)]
        [TestCase (80.8, 90, 10)]
        [TestCase (81, 100, 20)]
        [TestCase (170, 180, 20)]
        [TestCase (180, 200, 40)]
        [TestCase (240, 240, 40)]
        [TestCase (241, 280, 40)]
        [TestCase (309, 320, 40)]
        [TestCase (310, 350, 50)]
        [TestCase (459, 500, 50)]
        [TestCase (500, 500, 100)]
        [TestCase (801, 900, 100)]
        [TestCase (1001, 1200, 200)]
        [TestCase (2841, 3200, 400)]
        public void APositiveChart_EndsAtTheFirstIntervalAtOrAboveItsLargestValue (double largest, double top, double step)
        {
            var scale = ChartBase.CrystalScale (largest, largest);

            Assert.That (scale, Is.Not.Null);
            Assert.That (scale.Value.max, Is.EqualTo (top).Within (1e-6));
            Assert.That (scale.Value.min, Is.EqualTo (0));
            Assert.That ((scale.Value.max - scale.Value.min) / scale.Value.intervals, Is.EqualTo (step).Within (1e-6));
        }

        [TestCase (100, -50, 100, -60, 20)]
        [TestCase (-100, -300, 0, -320, 40)]
        [TestCase (3, -8, 4, -8, 2)]
        [TestCase (510, 500, 600, 0, 100)]
        public void TheAxisHoldsZero_AndRunsToAnIntervalBeyondEachEnd (double dataMax, double dataMin, double top, double bottom, double step)
        {
            var scale = ChartBase.CrystalScale (dataMax, dataMin);

            Assert.That (scale, Is.Not.Null);
            Assert.That (scale.Value.max, Is.EqualTo (top).Within (1e-6));
            Assert.That (scale.Value.min, Is.EqualTo (bottom).Within (1e-6));
            Assert.That ((scale.Value.max - scale.Value.min) / scale.Value.intervals, Is.EqualTo (step).Within (1e-6));
        }

        [Test]
        public void DataWithNoSpan_HasNoScale ()
        {
            Assert.That (ChartBase.CrystalScale (0, 0), Is.Null);
            Assert.That (ChartBase.CrystalScale (double.NaN, double.NaN), Is.Null);
        }

        private const string Rdl2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";

        private static string Report (string valueAxis) => $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<Report xmlns=""{Rdl2005}"" xmlns:fyi=""http://www.fyireporting.com/schemas"">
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
      <ValueAxis><Axis><Visible>true</Visible><MajorGridLines><ShowGridLines>true</ShowGridLines></MajorGridLines>{valueAxis}</Axis></ValueAxis>
      <ChartData><ChartSeries><DataPoints><DataPoint><DataValues><DataValue><Value>=Sum(Fields!Amount.Value)</Value></DataValue></DataValues></DataPoint></DataPoints></ChartSeries></ChartData>
    </Chart>
  </ReportItems></Body>
  <Width>6in</Width>
</Report>";

        private static async Task<(string[] Errors, byte[] Output)> Render (string valueAxis)
        {
            RdlEngineConfig.RdlEngineConfigInit ();
            var parser = new RDLParser (Report (valueAxis)) { SkipDatabaseSchemaValidation = true };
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
        public async Task AValueAxisSetToCrystalsScale_IsReadAndDrawnWithIt ()
        {
            var plain = await Render ("");
            var crystal = await Render ("<fyi:Scale>Crystal</fyi:Scale>");
            // 0 to 280 by 40 is what the Crystal scale gives 241; stated outright it must draw the same chart.
            var stated = await Render ("<Min>0</Min><Max>280</Max><MajorInterval>40</MajorInterval>");

            Assert.That (crystal.Errors.Where (e => e.Contains ("Unknown Axis element")), Is.Empty);
            Assert.That (crystal.Output.Length, Is.Not.EqualTo (plain.Output.Length), "the scale changed nothing");
            Assert.That (crystal.Output.Length, Is.EqualTo (stated.Output.Length));
        }
    }
}
