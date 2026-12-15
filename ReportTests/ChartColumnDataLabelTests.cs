using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A column's data label is drawn in its bar when the column is stacked, as before, and
    /// now also when a side-by-side column's DataLabel asks for the Center position. Any other
    /// position keeps the label above the bar.
    /// </summary>
    [TestFixture]
    public class ChartColumnDataLabelTests
    {
        [TestCase (ChartSubTypeEnum.Plain, DataLabelPositionEnum.Center, true)]
        [TestCase (ChartSubTypeEnum.Plain, DataLabelPositionEnum.Auto, false)]
        [TestCase (ChartSubTypeEnum.Plain, DataLabelPositionEnum.Top, false)]
        [TestCase (ChartSubTypeEnum.Stacked, DataLabelPositionEnum.Auto, true)]
        [TestCase (ChartSubTypeEnum.PercentStacked, DataLabelPositionEnum.Top, true)]
        public void ALabel_IsInItsBar_WhenStackedOrCentred (object subtype, object position, bool inBar)
        {
            Assert.That (ChartColumn.LabelInBar ((ChartSubTypeEnum) subtype, (DataLabelPositionEnum) position), Is.EqualTo (inBar));
        }

        private const string Rdl2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";

        private static string Report (string label) => $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<Report xmlns=""{Rdl2005}"">
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>DS1</DataSourceName><CommandText>/* Local Query */</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field><Field Name=""Amount""><DataField>Amount</DataField><TypeName>System.Double</TypeName></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>3in</Height><ReportItems>
    <Chart Name=""Chart1""><DataSetName>Data</DataSetName><Top>0in</Top><Left>0in</Left><Width>4in</Width><Height>2.5in</Height>
      <Type>Column</Type><Subtype>Plain</Subtype>
      <CategoryGroupings><CategoryGrouping><DynamicCategories>
        <Grouping Name=""Names""><GroupExpressions><GroupExpression>=Fields!Name.Value</GroupExpression></GroupExpressions></Grouping>
        <Label>=Fields!Name.Value</Label>
      </DynamicCategories></CategoryGrouping></CategoryGroupings>
      <CategoryAxis><Axis><Visible>true</Visible></Axis></CategoryAxis>
      <ValueAxis><Axis><Visible>true</Visible></Axis></ValueAxis>
      <ChartData><ChartSeries><DataPoints><DataPoint><DataValues><DataValue><Value>=Sum(Fields!Amount.Value)</Value></DataValue></DataValues>{label}</DataPoint></DataPoints></ChartSeries></ChartData>
    </Chart>
  </ReportItems></Body>
  <Width>6in</Width>
</Report>";

        private static async Task<(string[] Errors, byte[] Output)> Render (string label)
        {
            RdlEngineConfig.RdlEngineConfigInit ();
            var parser = new RDLParser (Report (label)) { SkipDatabaseSchemaValidation = true };
            using var report = await parser.Parse ();
            Assert.That (report.ErrorMaxSeverity, Is.LessThanOrEqualTo (4),
                string.Join (" | ", report.ErrorItems?.Cast<string> () ?? Enumerable.Empty<string> ()));
            var table = new DataTable ();
            table.Columns.Add ("Name", typeof (string));
            table.Columns.Add ("Amount", typeof (double));
            table.Rows.Add ("A", 120.0);
            table.Rows.Add ("B", 241.0);
            await report.DataSets["Data"].SetData (table);
            await report.RunGetData (null);
            using var memory = new MemoryStreamGen ();
            await report.RunRender (memory, OutputPresentationType.PDF);
            var errors = report.ErrorItems?.Cast<string> ().ToArray () ?? new string[0];
            return (errors, ((System.IO.MemoryStream) memory.GetStream ()).ToArray ());
        }

        [Test]
        public async Task ACentredLabel_IsDrawnElsewhereThanAnAutoOne ()
        {
            const string style = "<Style><TextAlign>Center</TextAlign><VerticalAlign>Middle</VerticalAlign></Style>";
            var auto = await Render ($"<DataLabel>{style}<Visible>true</Visible></DataLabel>");
            var top = await Render ($"<DataLabel>{style}<Visible>true</Visible><Position>Top</Position></DataLabel>");
            var centre = await Render ($"<DataLabel>{style}<Visible>true</Visible><Position>Center</Position></DataLabel>");

            Assert.That (auto.Errors.Concat (centre.Errors).Where (e => e.Contains ("Chart drawing stopped early")), Is.Empty);
            Assert.That (top.Output.Length, Is.EqualTo (auto.Output.Length), "a position other than Center moved the label");
            Assert.That (centre.Output.Length, Is.Not.EqualTo (auto.Output.Length), "Center left the label above the bar");
        }
    }
}
