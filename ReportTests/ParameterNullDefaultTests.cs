#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A parameter whose default comes from a dataset field that is null is Nothing, not "".
    /// Converting DBNull to the parameter's String type used to give "" (ENG-02e).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class ParameterNullDefaultTests
    {
        private const string Ns = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";
        private readonly bool _native;

        public ParameterNullDefaultTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Report() => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns}"">
  <Width>18cm</Width>
  <DataSources><DataSource Name=""Src""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>Src</DataSourceName><CommandText /></Query>
    <Fields><Field Name=""Nul""><DataField>Nul</DataField></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>10cm</Height><ReportItems>
    <Textbox Name=""A""><CanGrow>true</CanGrow>
      <Paragraphs><Paragraph><TextRuns><TextRun><Value>=IIf(Parameters!Cur.Value Is Nothing, ""NOTHING"", ""["" &amp; Parameters!Cur.Value &amp; ""]"")</Value></TextRun></TextRuns></Paragraph></Paragraphs>
      <Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>6cm</Width><Style /></Textbox>
  </ReportItems></Body>
  <Page><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth>
    <LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin>
    <TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin></Page>
  <ReportParameters>
    <ReportParameter Name=""Cur""><DataType>String</DataType><Nullable>true</Nullable><Prompt>Cur</Prompt>
      <DefaultValue><DataSetReference><DataSetName>Data</DataSetName><ValueField>Nul</ValueField></DataSetReference></DefaultValue>
    </ReportParameter>
  </ReportParameters>
  <Language>en-US</Language>
</Report>";

        [Test]
        public async Task ANullParameterDefault_IsNothing()
        {
            var report = await new RDLParser(Report()) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            var data = new DataTable("Data");
            data.Columns.Add("Nul", typeof(string));
            data.Rows.Add(DBNull.Value);
            data.Rows.Add(DBNull.Value);
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            using var _ = report;
            var pages = await report.BuildPages();
            var texts = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>()
                .Select(t => t.Text).Where(t => !string.IsNullOrEmpty(t)).ToArray();

            Assert.That(texts, Is.EqualTo(new[] { "NOTHING" }));
        }
    }
}
#endif
