using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A line chart draws a series only where it has data. A series with no rows in a category
    /// has no point there, and its line is broken across the gap; it was drawn down to a point
    /// at zero and back.
    /// </summary>
    [TestFixture]
    public class ChartLineEmptyPointTests
    {
        private static System.Drawing.Point P (int x, int y) => new System.Drawing.Point (x, y);

        [Test]
        public void PointsNextToOneAnother_MakeOneStretch ()
        {
            var segments = ChartLine.LineSegments (new System.Drawing.Point?[] { P (1, 5), P (2, 6), P (3, 7) });

            Assert.That (segments, Has.Count.EqualTo (1));
            Assert.That (segments[0], Is.EqualTo (new[] { P (1, 5), P (2, 6), P (3, 7) }));
        }

        [Test]
        public void ACategoryWithoutAPoint_BreaksTheLine ()
        {
            var segments = ChartLine.LineSegments (new System.Drawing.Point?[] { P (1, 5), P (2, 6), null, null, P (5, 7), null, P (7, 8), P (8, 9) });

            Assert.That (segments, Has.Count.EqualTo (3));
            Assert.That (segments[0], Is.EqualTo (new[] { P (1, 5), P (2, 6) }));
            Assert.That (segments[1], Is.EqualTo (new[] { P (5, 7) }));
            Assert.That (segments[2], Is.EqualTo (new[] { P (7, 8), P (8, 9) }));
        }

        [Test]
        public void ASeriesWithNoPoints_HasNoStretch ()
        {
            Assert.That (ChartLine.LineSegments (new System.Drawing.Point?[] { null, null }), Is.Empty);
            Assert.That (ChartLine.LineSegments (new System.Drawing.Point?[0]), Is.Empty);
        }

        private const string Rdl2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";

        private const string Report = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<Report xmlns=""" + Rdl2005 + @""">
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>DS1</DataSourceName><CommandText>/* Local Query */</CommandText></Query>
    <Fields>
      <Field Name=""Month""><DataField>Month</DataField></Field>
      <Field Name=""Year""><DataField>Year</DataField></Field>
      <Field Name=""Amount""><DataField>Amount</DataField><TypeName>System.Double</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>3in</Height><ReportItems>
    <Chart Name=""Chart1""><DataSetName>Data</DataSetName><Top>0in</Top><Left>0in</Left><Width>4in</Width><Height>2.5in</Height>
      <Type>Line</Type>
      <CategoryGroupings><CategoryGrouping><DynamicCategories>
        <Grouping Name=""Months""><GroupExpressions><GroupExpression>=Fields!Month.Value</GroupExpression></GroupExpressions></Grouping>
        <Label>=Fields!Month.Value</Label>
      </DynamicCategories></CategoryGrouping></CategoryGroupings>
      <SeriesGroupings><SeriesGrouping><DynamicSeries>
        <Grouping Name=""Years""><GroupExpressions><GroupExpression>=Fields!Year.Value</GroupExpression></GroupExpressions></Grouping>
        <Label>=Fields!Year.Value</Label>
      </DynamicSeries></SeriesGrouping></SeriesGroupings>
      <CategoryAxis><Axis><Visible>true</Visible></Axis></CategoryAxis>
      <ValueAxis><Axis><Visible>true</Visible></Axis></ValueAxis>
      <ChartData><ChartSeries><DataPoints><DataPoint><DataValues><DataValue><Value>=Sum(Fields!Amount.Value)</Value></DataValue></DataValues></DataPoint></DataPoints></ChartSeries></ChartData>
    </Chart>
  </ReportItems></Body>
  <Width>6in</Width>
</Report>";

        private static async Task<(string[] Errors, byte[] Output)> Render (params (string Month, string Year, double Amount)[] rows)
        {
            RdlEngineConfig.RdlEngineConfigInit ();
            var parser = new RDLParser (Report) { SkipDatabaseSchemaValidation = true };
            using var report = await parser.Parse ();
            Assert.That (report.ErrorMaxSeverity, Is.LessThanOrEqualTo (4),
                string.Join (" | ", report.ErrorItems?.Cast<string> () ?? Enumerable.Empty<string> ()));
            var table = new DataTable ();
            table.Columns.Add ("Month", typeof (string));
            table.Columns.Add ("Year", typeof (string));
            table.Columns.Add ("Amount", typeof (double));
            foreach (var row in rows)
                table.Rows.Add (row.Month, row.Year, row.Amount);
            await report.DataSets["Data"].SetData (table);
            await report.RunGetData (null);
            using var memory = new MemoryStreamGen ();
            await report.RunRender (memory, OutputPresentationType.PDF);
            var errors = report.ErrorItems?.Cast<string> ().ToArray () ?? new string[0];
            return (errors, ((System.IO.MemoryStream) memory.GetStream ()).ToArray ());
        }

        [Test]
        public async Task ASeriesThatMissesCategories_IsNotDrawnAsZeroThere ()
        {
            // Each year has its own two months; where the other year's months are, it has nothing.
            var gaps = await Render (("a", "1", 40), ("b", "1", 50), ("c", "2", 70), ("d", "2", 90));
            // The same chart with the missing values given as zero, which is what was drawn.
            var zeros = await Render (("a", "1", 40), ("b", "1", 50), ("c", "1", 0), ("d", "1", 0),
                ("a", "2", 0), ("b", "2", 0), ("c", "2", 70), ("d", "2", 90));

            Assert.That (gaps.Errors.Concat (zeros.Errors).Where (e => e.Contains ("Chart drawing stopped early")), Is.Empty);
            Assert.That (gaps.Output.Length, Is.Not.EqualTo (zeros.Output.Length), "the missing points were drawn at zero");
        }
    }
}
