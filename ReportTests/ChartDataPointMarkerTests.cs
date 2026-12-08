using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A DataPoint's Marker says what is drawn at a line's points: its Type the shape (Square,
    /// Circle, Diamond, Triangle, Cross) and its Size the width. Without a Marker, or with the
    /// Type None or Auto, the series take the shapes in turn at 10 pixels, as before.
    /// </summary>
    [TestFixture]
    public class ChartDataPointMarkerTests
    {
        [TestCase (MarkerTypeEnum.Square, ChartMarkerEnum.Square)]
        [TestCase (MarkerTypeEnum.Circle, ChartMarkerEnum.Circle)]
        [TestCase (MarkerTypeEnum.Diamond, ChartMarkerEnum.Diamond)]
        [TestCase (MarkerTypeEnum.Triangle, ChartMarkerEnum.Triangle)]
        [TestCase (MarkerTypeEnum.Cross, ChartMarkerEnum.X)]
        public void AMarkerType_NamesItsShape (object type, object shape)
        {
            Assert.That (ChartBase.MarkerShape ((MarkerTypeEnum) type), Is.EqualTo ((ChartMarkerEnum) shape));
        }

        [TestCase (MarkerTypeEnum.None)]
        [TestCase (MarkerTypeEnum.Auto)]
        public void NoneAndAuto_NameNoShape (object type)
        {
            Assert.That (ChartBase.MarkerShape ((MarkerTypeEnum) type), Is.Null);
        }

        [Test]
        public void AMarkersSize_IsItsWidthAt96PixelsToTheInch ()
        {
            Assert.That (ChartBase.MarkerPixels (null), Is.EqualTo (10));
            Assert.That (ChartBase.MarkerPixels (new RSize (null, "3.75pt")), Is.EqualTo (5));
            Assert.That (ChartBase.MarkerPixels (new RSize (null, "0.125in")), Is.EqualTo (12));
            Assert.That (ChartBase.MarkerPixels (new RSize (null, "0.1pt")), Is.EqualTo (1));
        }

        private const string Rdl2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";

        private static string Report (string marker) => $@"<?xml version=""1.0"" encoding=""UTF-8""?>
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
            <ChartData><ChartSeries><DataPoints><DataPoint><DataValues><DataValue><Value>=Sum(Fields!Amount.Value)</Value></DataValue></DataValues>{marker}</DataPoint></DataPoints></ChartSeries></ChartData>
    </Chart>
  </ReportItems></Body>
  <Width>6in</Width>
</Report>";

        private static async Task<(string[] Errors, byte[] Output)> Render (string marker)
        {
            RdlEngineConfig.RdlEngineConfigInit ();
            var parser = new RDLParser (Report (marker)) { SkipDatabaseSchemaValidation = true };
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
        public async Task ADataPointsMarker_ChangesWhatIsDrawnAtThePoints ()
        {
            var plain = await Render ("");
            var square = await Render ("<Marker><Type>Square</Type></Marker>");
            var small = await Render ("<Marker><Type>Square</Type><Size>3.75pt</Size></Marker>");

            Assert.That (square.Errors.Concat (small.Errors).Where (e => e.Contains ("Chart drawing stopped early")), Is.Empty);
            Assert.That (square.Output.Length, Is.Not.EqualTo (plain.Output.Length), "the shape changed nothing");
            Assert.That (small.Output.Length, Is.Not.EqualTo (square.Output.Length), "the size changed nothing");
        }

        [Test]
        public async Task TheFirstSeriesOwnShapeAndSize_DrawWhatNoMarkerDraws ()
        {
            var plain = await Render ("");
            var circle = await Render ("<Marker><Type>Circle</Type><Size>7.5pt</Size></Marker>");
            var none = await Render ("<Marker><Type>None</Type></Marker>");

            Assert.That (circle.Output.Length, Is.EqualTo (plain.Output.Length));
            Assert.That (none.Output.Length, Is.EqualTo (plain.Output.Length));
        }
    }
}
