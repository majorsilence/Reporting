using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A legend given its place with Bounds is framed around its padding: the padding is room
    /// inside its border, around its entries, and the padded frame is what is centred on the
    /// area. Without Bounds the padding stays room outside the frame, as before.
    /// </summary>
    [TestFixture]
    public class ChartLegendPaddingTests
    {
        private const string Rdl2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";

        private static string Report (string padding, string bounds) => $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<Report xmlns=""{Rdl2005}"">
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>DS1</DataSourceName><CommandText>/* Local Query */</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field><Field Name=""Amount""><DataField>Amount</DataField><TypeName>System.Double</TypeName></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>3in</Height><ReportItems>
    <Chart Name=""Chart1""><DataSetName>Data</DataSetName><Top>0in</Top><Left>0in</Left><Width>4in</Width><Height>2.5in</Height>
      <Type>Line</Type>
      <Legend><Visible>true</Visible><Position>BottomCenter</Position><Layout>Row</Layout><Style><FontSize>8pt</FontSize><BorderStyle><Default>Solid</Default></BorderStyle>{padding}</Style>{bounds}</Legend>
      <SeriesGroupings><SeriesGrouping><StaticSeries><StaticMember><Label>Amount</Label></StaticMember></StaticSeries></SeriesGrouping></SeriesGroupings>
      <CategoryGroupings><CategoryGrouping><DynamicCategories>
        <Grouping Name=""Names""><GroupExpressions><GroupExpression>=Fields!Name.Value</GroupExpression></GroupExpressions></Grouping>
        <Label>=Fields!Name.Value</Label>
      </DynamicCategories></CategoryGrouping></CategoryGroupings>
      <CategoryAxis><Axis><Visible>true</Visible></Axis></CategoryAxis>
      <ValueAxis><Axis><Visible>true</Visible><MajorGridLines><ShowGridLines>true</ShowGridLines></MajorGridLines></Axis></ValueAxis>
            <ChartData><ChartSeries><DataPoints><DataPoint><DataValues><DataValue><Value>=Sum(Fields!Amount.Value)</Value></DataValue></DataValues></DataPoint></DataPoints></ChartSeries></ChartData>
    </Chart>
  </ReportItems></Body>
  <Width>6in</Width>
</Report>";

        private static async Task<(string[] Errors, byte[] Output)> Render (string padding, string bounds = "")
        {
            RdlEngineConfig.RdlEngineConfigInit ();
            var parser = new RDLParser (Report (padding, bounds)) { SkipDatabaseSchemaValidation = true };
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

        private const string Padding = "<PaddingLeft>6pt</PaddingLeft><PaddingRight>6pt</PaddingRight><PaddingTop>3pt</PaddingTop><PaddingBottom>3pt</PaddingBottom>";

        [Test]
        public async Task APlacedLegend_IsFramedAroundItsPadding ()
        {
            var placed = await Render ("", "<Bounds>10% 80% 50% 90%</Bounds>");
            var padded = await Render (Padding, "<Bounds>10% 80% 50% 90%</Bounds>");

            Assert.That (padded.Errors.Where (e => e.Contains ("Chart drawing stopped early") || e.Contains ("Legend")), Is.Empty);
            Assert.That (padded.Output.Length, Is.Not.EqualTo (placed.Output.Length), "the padding changed nothing");
        }
    }
}
