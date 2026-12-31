#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RoslynCode;
using NUnit.Framework;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A Code function called with different case from its declaration is found, as Visual
    /// Basic finds it (ENG-34a).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class CodeFunctionCaseTests
    {
        private readonly bool _native;

        public CodeFunctionCaseTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            RoslynCodeCompiler.Register();
        }

        [Test]
        public async Task ACodeMethodCalledInAnotherCase_IsFound()
        {
            const string rdl = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition"">
  <Width>200pt</Width><PageHeight>100pt</PageHeight><PageWidth>300pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""Qty""><DataField>Qty</DataField><TypeName>Int32</TypeName></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>80pt</Height><ReportItems>
    <Textbox Name=""A""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun>
      <Value>=code.divide(10, 4)</Value>
      <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style>
    </TextRun></TextRuns></Paragraph></Paragraphs><Top>0pt</Top><Left>0pt</Left><Height>20pt</Height><Width>150pt</Width></Textbox>
  </ReportItems></Body>
  <Code>Public Function Divide(a As Decimal, b As Decimal) As Decimal
 Return a / b
End Function</Code>
</Report>";

            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            await report.DataSets["Data"].SetData(new DataTable());
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            string[] texts = pages.Cast<Page>()
                .SelectMany(p => p.Cast<PageItem>())
                .OfType<PageText>()
                .Select(t => t.Text)
                .ToArray();

            Assert.That(texts, Is.EqualTo(new[] { "2.5" }));
        }
    }
}
#endif
