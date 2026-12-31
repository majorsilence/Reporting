#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A details group's Variables are kept and evaluated once per detail row, so an expression
    /// reading Variables!LineAverage.Value works in the details row (ENG-12).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class DetailsGroupVariablesTests
    {
        private readonly bool _native;

        public DetailsGroupVariablesTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        [Test]
        public async Task VariablesOfADetailsGroup_AreVisibleInTheDetailsRow()
        {
            const string rdl = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition"">
  <Width>300pt</Width><PageHeight>300pt</PageHeight><PageWidth>400pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""Qty""><DataField>Qty</DataField><TypeName>Int32</TypeName></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>200pt</Height><ReportItems>
    <Tablix Name=""T"">
      <TablixBody>
        <TablixColumns><TablixColumn><Width>100pt</Width></TablixColumn></TablixColumns>
        <TablixRows><TablixRow><Height>20pt</Height><TablixCells><TablixCell><CellContents>
          <Textbox Name=""G""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun>
            <Value>=Variables!Avgs.Value</Value>
            <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style>
          </TextRun></TextRuns></Paragraph></Paragraphs></Textbox>
        </CellContents></TablixCell></TablixCells></TablixRow></TablixRows>
      </TablixBody>
      <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
      <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""Details"">
        <Variables><Variable Name=""Avgs""><Value>=Fields!Qty.Value * 2</Value></Variable></Variables>
      </Group></TablixMember></TablixMembers></TablixRowHierarchy>
      <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>100pt</Width><Height>20pt</Height>
    </Tablix>
  </ReportItems></Body>
</Report>";

            var data = new DataTable();
            data.Columns.Add("Qty", typeof(int));
            data.Rows.Add(1);
            data.Rows.Add(2);
            data.Rows.Add(3);
            data.Rows.Add(4);

            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            string[] texts = pages.Cast<Page>()
                .SelectMany(p => p.Cast<PageItem>())
                .OfType<PageText>()
                .OrderBy(t => t.Y).ThenBy(t => t.X)
                .Select(t => t.Text)
                .ToArray();

            Assert.That(texts, Is.EqualTo(new[] { "2", "4", "6", "8" }));
        }
    }
}
#endif
