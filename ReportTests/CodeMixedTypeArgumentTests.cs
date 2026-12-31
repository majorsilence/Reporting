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
    /// A mixed-type IIf/Switch/Choose passed to a Code method resolves at run time, as it did
    /// through the first branch's type on main (issue review, PR 840 blocker 4).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    [NonParallelizable]
    public class CodeMixedTypeArgumentTests
    {
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";
        private readonly bool _native;

        public CodeMixedTypeArgumentTests(bool native) => _native = native;

        [SetUp]
        public void SetUp()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            RoslynCodeCompiler.Register();
        }

        [TearDown]
        public void TearDown() => RdlEngineConfig.RegisterCodeCompiler(null);

        private const string Code = @"
Public Function Fmt(ByVal d As Decimal) As String
  Return d.ToString(""0.00"")
End Function";

        private static string Report(string expression) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2008}"">
  <Width>300pt</Width><PageHeight>200pt</PageHeight><PageWidth>400pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      <Field Name=""Qty""><DataField>Qty</DataField><TypeName>Int32</TypeName></Field>
      <Field Name=""Amount""><DataField>Amount</DataField><TypeName>Decimal</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>
    <Tablix Name=""T"">
      <TablixBody>
        <TablixColumns><TablixColumn><Width>100pt</Width></TablixColumn></TablixColumns>
        <TablixRows><TablixRow><Height>20pt</Height><TablixCells>
          <TablixCell><CellContents><Textbox Name=""T0""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{expression}</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell>
        </TablixCells></TablixRow></TablixRows>
      </TablixBody>
      <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
      <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""Details"" /></TablixMember></TablixMembers></TablixRowHierarchy>
      <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>100pt</Width><Height>20pt</Height>
    </Tablix>
  </ReportItems></Body>
  <Code>{Code}</Code>
</Report>";

        [Test]
        public async Task AMixedTypeIifPassedToACodeMethod_BindsAtRunTime()
        {
            var report = await new RDLParser(Report(@"=Code.Fmt(IIf(Fields!Qty.Value = 0, 0, Fields!Amount.Value))"))
            {
                SkipDatabaseSchemaValidation = true,
                NativeTablix = _native
            }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));

            var data = new DataTable();
            data.Columns.Add("Qty", typeof(int));
            data.Columns.Add("Amount", typeof(decimal));
            data.Rows.Add(0, 12.5m);
            data.Rows.Add(1, 12.5m);
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);

            var pages = await report.BuildPages();
            string[] texts = pages.Cast<Page>()
                .SelectMany(p => p.Cast<PageItem>())
                .OfType<PageText>()
                .OrderBy(t => t.Y)
                .ThenBy(t => t.X)
                .Select(t => t.Text)
                .ToArray();
            Assert.That(texts, Is.EqualTo(new[] { "0.00", "12.50" }));
        }
    }
}
#endif
