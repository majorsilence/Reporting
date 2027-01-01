#if NET8_0_OR_GREATER
using System.Collections;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// Not, And and Or convert their operands to Boolean at run time as Visual Basic does,
    /// instead of refusing an operand whose declared type is not Boolean.
    /// </summary>
    [TestFixture]
    public class BooleanOperatorTests
    {
        private static string Rdl(string items) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2010/01/reportdefinition"">
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>DS1</DataSourceName><CommandText>/* Local Query */</CommandText></Query><Fields>
    <Field Name=""Name""><DataField>Name</DataField></Field>
  </Fields></DataSet></DataSets>
  <ReportSections><ReportSection><Body><ReportItems>{items}</ReportItems><Height>10cm</Height></Body><Width>18cm</Width>
  <Page><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth><LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin><TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin></Page></ReportSection></ReportSections>
  <ReportParameters>
    <ReportParameter Name=""N""><DataType>String</DataType><Prompt>N</Prompt></ReportParameter>
    <ReportParameter Name=""A""><DataType>String</DataType><Prompt>A</Prompt></ReportParameter>
    <ReportParameter Name=""B""><DataType>String</DataType><Prompt>B</Prompt></ReportParameter>
  </ReportParameters><Language>en-US</Language>
</Report>";

        private static string Textbox(string name, string value) => $@"<Textbox Name=""{name}""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{value}</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>6cm</Width><Style /></Textbox>";

        private static async Task<string[]> Texts(string items, params (string, object)[] parameters)
        {
            RdlEngineConfig.RdlEngineConfigInit();
            using var report = await new RDLParser(Rdl(items)) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            report.ErrorReset();
            var data = new DataTable();
            data.Columns.Add("Name", typeof(string));
            data.Rows.Add("a");
            await report.DataSets["Data"].SetData(data);
            var values = new Hashtable();
            foreach (var (name, value) in parameters) values[name] = value;
            await report.RunGetData(values);
            var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>().OfType<PageText>()
                .Where(t => !string.IsNullOrEmpty(t.Text)).Select(t => t.Text)).ToArray();
        }

        [Test]
        public async Task NotOnAStringParameter_ConvertsToBoolean()
        {
            string items = Textbox("A", "=IIf(Not Parameters!N.Value, \"OFF\", \"ON\")");

            Assert.That(await Texts(items, ("N", "True")), Is.EqualTo(new[] { "ON" }));
            Assert.That(await Texts(items, ("N", "False")), Is.EqualTo(new[] { "OFF" }));
        }

        [Test]
        public async Task AndAndOrOnStringParameters_ConvertToBoolean()
        {
            string items = Textbox("A", "=IIf(Parameters!A.Value And Parameters!B.Value, \"AND-ON\", \"AND-OFF\")")
                + Textbox("B", "=IIf(Parameters!A.Value Or Parameters!B.Value, \"OR-ON\", \"OR-OFF\")");

            Assert.That(await Texts(items, ("A", "True"), ("B", "False")), Is.EqualTo(new[] { "AND-OFF", "OR-ON" }));
        }
        [Test]
        public async Task RightHandConstant_DoesNotSkipLeftStringConversion()
        {
            string items = Textbox("A", "=IIf(Parameters!A.Value And False, \"TRUE\", \"FALSE\")")
                + Textbox("B", "=IIf(Parameters!A.Value Or True, \"TRUE\", \"FALSE\")");

            Assert.That(await Texts(items, ("A", "invalid")),
                Is.EqualTo(new[] { "#Error", "#Error" }));
        }
    }
}
#endif
