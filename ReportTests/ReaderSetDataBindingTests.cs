#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Collections;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A host-supplied IDataReader binds by column name when the name exists, and falls back to
    /// the field's position when it does not, logging the missing field (issue review, PR 840
    /// blocker 3).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class ReaderSetDataBindingTests
    {
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";
        private readonly bool _native;

        public ReaderSetDataBindingTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Report => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2008}"">
  <Width>300pt</Width><PageHeight>200pt</PageHeight><PageWidth>400pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      <Field Name=""Price""><DataField>Price</DataField><TypeName>Int32</TypeName></Field>
      <Field Name=""Qty""><DataField>Qty</DataField><TypeName>Int32</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>
    <Tablix Name=""T"">
      <TablixBody>
        <TablixColumns><TablixColumn><Width>100pt</Width></TablixColumn></TablixColumns>
        <TablixRows><TablixRow><Height>20pt</Height><TablixCells>
          <TablixCell><CellContents><Textbox Name=""T0""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>=Fields!Price.Value * Fields!Qty.Value</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell>
        </TablixCells></TablixRow></TablixRows>
      </TablixBody>
      <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
      <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""Details"" /></TablixMember></TablixMembers></TablixRowHierarchy>
      <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>100pt</Width><Height>20pt</Height>
    </Tablix>
  </ReportItems></Body>
</Report>";

        private async Task<(string[] Texts, Report Report)> Render(IDataReader reader)
        {
            var report = await new RDLParser(Report) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            await report.DataSets["Data"].SetData(reader);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            string[] texts = pages.Cast<Page>()
                .SelectMany(p => p.Cast<PageItem>())
                .OfType<PageText>()
                .OrderBy(t => t.Y)
                .ThenBy(t => t.X)
                .Select(t => t.Text)
                .ToArray();
            return (texts, report);
        }

        [Test]
        public async Task ReaderColumnsWithDifferentNames_FallBackToFieldPositionAndLog()
        {
            var table = new DataTable();
            table.Columns.Add("ColA", typeof(int));
            table.Columns.Add("ColB", typeof(int));
            table.Rows.Add(10, 3);

            var (texts, report) = await Render(table.CreateDataReader());

            Assert.That(texts, Is.EqualTo(new[] { "30" }));
            var errors = report.ErrorItems.Cast<string>().ToList();
            Assert.That(errors, Has.Some.Contains("DataField 'Price' not returned by query of DataSet 'Data'."));
        }

        [Test]
        public async Task ReaderColumnsWithMatchingNames_BindByName()
        {
            var table = new DataTable();
            table.Columns.Add("Qty", typeof(int));
            table.Columns.Add("Price", typeof(int));
            table.Rows.Add(7, 6);

            var (texts, _) = await Render(table.CreateDataReader());

            Assert.That(texts, Is.EqualTo(new[] { "42" }));
        }
    }
}
#endif
