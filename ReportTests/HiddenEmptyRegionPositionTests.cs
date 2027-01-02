#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A hidden or empty table or List gives up its space: the items below it move up by its
    /// designed height instead of keeping a blank gap where it would have printed (ENG-16a).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class HiddenEmptyRegionPositionTests
    {
        private const string Ns2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";
        private const float TopMargin = 20f;
        private const float RegionTop = 20f;
        private const float RegionHeight = 60f;
        private const float BelowTop = 100f;
        private const float ExpectedBelowY = TopMargin + BelowTop - RegionHeight;

        private readonly bool _native;

        public HiddenEmptyRegionPositionTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private const string DataSets = @"<DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField><TypeName>String</TypeName></Field></Fields>
  </DataSet></DataSets>";

        private static string Below => $@"<Textbox Name=""Below""><Top>{BelowTop}pt</Top><Left>0pt</Left><Width>100pt</Width><Height>10pt</Height><Value>BELOW</Value></Textbox>";

        private static string TablixRdl(bool hidden) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2008}"">
  <Width>300pt</Width><PageHeight>400pt</PageHeight><PageWidth>400pt</PageWidth>
  <TopMargin>{TopMargin}pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  {DataSets}
  <Body><Height>300pt</Height><ReportItems>
    <Tablix Name=""T"">
      <TablixBody>
        <TablixColumns><TablixColumn><Width>100pt</Width></TablixColumn></TablixColumns>
        <TablixRows><TablixRow><Height>20pt</Height><TablixCells><TablixCell><CellContents>
          <Textbox Name=""A""><Width>100pt</Width><Height>20pt</Height><Value>=Fields!Name.Value</Value></Textbox>
        </CellContents></TablixCell></TablixCells></TablixRow></TablixRows>
      </TablixBody>
      <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
      <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""Details"" /></TablixMember></TablixMembers></TablixRowHierarchy>
      <DataSetName>Data</DataSetName><Top>{RegionTop}pt</Top><Left>0pt</Left><Width>100pt</Width><Height>{RegionHeight}pt</Height>
      {(hidden ? "<Visibility><Hidden>=1 = 1</Hidden></Visibility>" : "")}
    </Tablix>
    {Below}
  </ReportItems></Body>
</Report>";

        private static string ListRdl(bool hidden) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2005}"">
  <Width>300pt</Width><PageHeight>400pt</PageHeight><PageWidth>400pt</PageWidth>
  <TopMargin>{TopMargin}pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  {DataSets}
  <Body><Height>300pt</Height><ReportItems>
    <List Name=""L""><DataSetName>Data</DataSetName><Top>{RegionTop}pt</Top><Left>0pt</Left><Width>100pt</Width><Height>{RegionHeight}pt</Height>
      {(hidden ? "<Visibility><Hidden>=1 = 1</Hidden></Visibility>" : "")}
      <ReportItems><Textbox Name=""A""><Top>0pt</Top><Left>0pt</Left><Width>100pt</Width><Height>20pt</Height><Value>=Fields!Name.Value</Value></Textbox></ReportItems>
    </List>
    {Below}
  </ReportItems></Body>
</Report>";

        private async Task<float> BelowY(string rdl, bool withRows)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4));
            var table = new DataTable();
            table.Columns.Add("Name", typeof(string));
            if (withRows)
                table.Rows.Add("a");
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>().Single(t => t.Text == "BELOW").Y;
        }

        [Test]
        public async Task AnItemBelowAHiddenTablix_MovesUpByItsHeight()
        {
            Assert.That(await BelowY(TablixRdl(hidden: true), withRows: true), Is.EqualTo(ExpectedBelowY).Within(0.05f));
        }

        [Test]
        public async Task AnItemBelowAnEmptyTablix_MovesUpByItsHeight()
        {
            Assert.That(await BelowY(TablixRdl(hidden: false), withRows: false), Is.EqualTo(ExpectedBelowY).Within(0.05f));
        }

        [Test]
        public async Task AnItemBelowAHiddenList_MovesUpByItsHeight()
        {
            Assert.That(await BelowY(ListRdl(hidden: true), withRows: true), Is.EqualTo(ExpectedBelowY).Within(0.05f));
        }

        [Test]
        public async Task AnItemBelowAnEmptyList_MovesUpByItsHeight()
        {
            Assert.That(await BelowY(ListRdl(hidden: false), withRows: false), Is.EqualTo(ExpectedBelowY).Within(0.05f));
        }
    }
}
#endif
