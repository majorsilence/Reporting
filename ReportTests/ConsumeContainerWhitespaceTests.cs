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
    /// ConsumeContainerWhitespace on the report lets its contents grow into the blank space at
    /// the bottom of a container before the container grows: a List row keeps its height while a
    /// growing textbox inside it fits, and the body keeps its designed height while its items do.
    /// Without it the design's space below the items is kept and the container grows by the item's
    /// growth. The property was deleted before the report read it, so every report behaved as
    /// though it were false.
    /// </summary>
    [TestFixture(false)]
    [TestFixture(true)]
    public class ConsumeContainerWhitespaceTests
    {
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";
        private const string Ns2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";
        private const string Consume = "<ConsumeContainerWhitespace>true</ConsumeContainerWhitespace>";

        private readonly bool _native;

        public ConsumeContainerWhitespaceTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Report(string ns, string consume, string body) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{ns}"">
  {consume}
  <Width>18cm</Width>
  <PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth>
  <TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin>
  <LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>10cm</Height>{body}</Body>
</Report>";

        private static string Tablix() => @"<ReportItems>
            <Tablix Name=""T"">
              <TablixBody>
                <TablixColumns><TablixColumn><Width>6cm</Width></TablixColumn></TablixColumns>
                <TablixRows><TablixRow><Height>2cm</Height><TablixCells><TablixCell><CellContents>
                  <Rectangle Name=""RC""><ReportItems>
                    <Textbox Name=""A""><Top>0.25cm</Top><Left>0cm</Left><Width>6cm</Width><Height>0.2cm</Height>
                      <CanGrow>true</CanGrow><Value>=Fields!Name.Value</Value>
                      <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></Textbox>
                  </ReportItems><Style /></Rectangle>
                </CellContents></TablixCell></TablixCells></TablixRow></TablixRows>
              </TablixBody>
              <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
              <TablixRowHierarchy><TablixMembers><TablixMember>
                <Group Name=""G""><GroupExpressions><GroupExpression>=Fields!Name.Value</GroupExpression></GroupExpressions></Group>
              </TablixMember></TablixMembers></TablixRowHierarchy>
              <DataSetName>Data</DataSetName><Top>0cm</Top><Left>0cm</Left><Height>2cm</Height><Width>6cm</Width>
            </Tablix>
          </ReportItems>";

        private static string ListRow() => @"<ReportItems>
            <List Name=""L"">
              <DataSetName>Data</DataSetName><Top>0cm</Top><Left>0cm</Left><Width>6cm</Width><Height>2cm</Height>
              <Grouping Name=""G""><GroupExpressions><GroupExpression>=Fields!Name.Value</GroupExpression></GroupExpressions></Grouping>
              <ReportItems>
                <Textbox Name=""A""><Top>0.25cm</Top><Left>0cm</Left><Width>6cm</Width><Height>0.2cm</Height>
                  <CanGrow>true</CanGrow><Value>=Fields!Name.Value</Value>
                  <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></Textbox>
              </ReportItems>
            </List>
          </ReportItems>";

        private async Task<PageText[]> Printed(string rdl)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(8));
            var table = new DataTable();
            table.Columns.Add("Name", typeof(string));
            table.Rows.Add("a");
            table.Rows.Add("b");
            table.Rows.Add("c");
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>()
                .Where(t => t.Text.Length == 1).OrderBy(t => t.Y).ToArray();
        }

        [Test]
        public async Task ATablixRow_WithIt_GrowsIntoTheSpaceBelowItsItems()
        {
            var texts = await Printed(Report(Ns2008, Consume, Tablix()));
            Assert.That(texts.Select(t => t.Text), Is.EqualTo(new[] { "a", "b", "c" }));
            float pitch = 2f * 72f / 2.54f;
            foreach (int i in new[] { 0, 1 })
                Assert.That(texts[i + 1].Y - texts[i].Y, Is.EqualTo(pitch).Within(0.1f), $"record {i + 1}");
        }

        [Test]
        public async Task ATablixRow_WithoutIt_KeepsTheSpaceBelowItsItems()
        {
            var texts = await Printed(Report(Ns2008, "", Tablix()));
            Assert.That(texts.Select(t => t.Text), Is.EqualTo(new[] { "a", "b", "c" }));
            float pitch = 2f * 72f / 2.54f;
            Assert.That(texts[1].Y - texts[0].Y, Is.GreaterThan(pitch + 1f));
        }

        [Test]
        public async Task AListRow_WithIt_GrowsIntoTheSpaceBelowItsItems()
        {
            var texts = await Printed(Report(Ns2005, Consume, ListRow()));
            Assert.That(texts.Select(t => t.Text), Is.EqualTo(new[] { "a", "b", "c" }));
            float pitch = 2f * 72f / 2.54f;
            foreach (int i in new[] { 0, 1 })
                Assert.That(texts[i + 1].Y - texts[i].Y, Is.EqualTo(pitch).Within(0.1f), $"record {i + 1}");
        }

        private static string StyledBody(string consume, string items) =>
            Report(Ns2005, consume, $@"<Style><BorderStyle><Default>Solid</Default></BorderStyle></Style><ReportItems>{items}</ReportItems>");

        private const string GrowingItem = @"<Textbox Name=""Growing""><Top>0pt</Top><Left>0pt</Left><Width>100pt</Width><Height>10pt</Height>
            <CanGrow>true</CanGrow><Value>one&#10;two</Value></Textbox>";
        private const string HiddenItem = @"<Rectangle Name=""Hidden""><Top>150pt</Top><Left>0pt</Left><Width>50pt</Width><Height>20pt</Height>
            <Visibility><Hidden>true</Hidden></Visibility></Rectangle>";

        private static async Task<float> BodyHeight(string rdl)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageRectangle>().Single().H;
        }

        [Test]
        public async Task TheBody_WithIt_KeepsItsDesignedHeightAsItsItemsGrow()
        {
            // Body 200pt, hidden item ending at 170pt: without the flag the body shrinks to the
            // growing item's bottom plus the 30pt designed below that hidden item.
            float height = await BodyHeight(StyledBody(Consume, GrowingItem + HiddenItem).Replace("<Height>10cm</Height>", "<Height>200pt</Height>"));
            Assert.That(height, Is.EqualTo(200f).Within(0.1f));
        }

        [Test]
        public async Task TheBody_WithoutIt_GrowsByItsItemsGrowthAndKeepsTheSpaceBelow()
        {
            float height = await BodyHeight(StyledBody("", GrowingItem + HiddenItem).Replace("<Height>10cm</Height>", "<Height>200pt</Height>"));
            Assert.That(height, Is.GreaterThan(30f).And.LessThan(100f));
        }
    }
}
#endif
