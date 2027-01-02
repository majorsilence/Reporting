#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A Between page break on a List group breaks between instances, not after the last one,
    /// and the last instance does not start another page just because the next would not fit
    /// (ENG-21a).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class ListBetweenBreakTests
    {
        private readonly bool _native;

        public ListBetweenBreakTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        [Test]
        public async Task BetweenBreakOnAListGroup_DoesNotBreakAfterTheLastInstance()
        {
            const string rdl = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition"">
  <Width>200pt</Width><PageHeight>200pt</PageHeight><PageWidth>300pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField><TypeName>String</TypeName></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>150pt</Height><ReportItems>
    <Tablix Name=""T"">
      <TablixBody>
        <TablixColumns><TablixColumn><Width>100pt</Width></TablixColumn></TablixColumns>
        <TablixRows><TablixRow><Height>20pt</Height><TablixCells><TablixCell><CellContents>
          <Textbox Name=""A""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun>
            <Value>=Fields!Name.Value</Value>
            <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style>
          </TextRun></TextRuns></Paragraph></Paragraphs></Textbox>
        </CellContents></TablixCell></TablixCells></TablixRow></TablixRows>
      </TablixBody>
      <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
      <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""G"">
        <PageBreak><BreakLocation>Between</BreakLocation></PageBreak>
        <GroupExpressions><GroupExpression>=Fields!Name.Value</GroupExpression></GroupExpressions>
      </Group></TablixMember></TablixMembers></TablixRowHierarchy>
      <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>100pt</Width><Height>20pt</Height>
    </Tablix>
    <Textbox Name=""B""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun>
      <Value>TOTAL</Value>
      <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style>
    </TextRun></TextRuns></Paragraph></Paragraphs><Top>80pt</Top><Left>0pt</Left><Height>20pt</Height><Width>100pt</Width></Textbox>
  </ReportItems></Body>
</Report>";

            var data = new DataTable();
            data.Columns.Add("Name", typeof(string));
            data.Rows.Add("a");
            data.Rows.Add("b");

            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();

            Assert.That(pages.Count, Is.EqualTo(2));
            Assert.That(pages[0].Cast<PageItem>().OfType<PageText>().Select(t => t.Text), Does.Contain("a"));
            Assert.That(pages[1].Cast<PageItem>().OfType<PageText>().Select(t => t.Text), Does.Contain("b").And.Contain("TOTAL"));
        }
    }
}
#endif
