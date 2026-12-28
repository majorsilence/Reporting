#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// In a rectangle (or a List cell) an item with nothing above it starts at its own Top,
    /// beside any taller item to its left; it used to be placed from wherever the item before it
    /// ended, so a table beside a panel pushed the panel down (ENG-23).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class RectangleSideBySideTests
    {
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";
        private const float Cm = 72f / 2.54f;

        private readonly bool _native;

        public RectangleSideBySideTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Textbox(string name, string value, string top, string left, string width, string height) => $@"
          <Textbox Name=""{name}""><CanGrow>true</CanGrow>
            <Paragraphs><Paragraph><TextRuns><TextRun><Value>{value}</Value></TextRun></TextRuns></Paragraph></Paragraphs>
            <Top>{top}</Top><Left>{left}</Left><Height>{height}</Height><Width>{width}</Width><Style /></Textbox>";

        private static string StaticTablix(string name, string textbox, string value, string top, string left)
            => $@"<Tablix Name=""{name}"">
              <TablixBody>
                <TablixColumns><TablixColumn><Width>6cm</Width></TablixColumn></TablixColumns>
                <TablixRows><TablixRow><Height>0.6cm</Height><TablixCells><TablixCell><CellContents>
                  {Textbox(textbox, value, "0cm", "0cm", "6cm", "0.6cm")}
                </CellContents></TablixCell></TablixCells></TablixRow></TablixRows>
              </TablixBody>
              <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
              <TablixRowHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixRowHierarchy>
              <DataSetName>Data</DataSetName><Top>{top}</Top><Left>{left}</Left><Height>0.6cm</Height><Width>6cm</Width>
            </Tablix>";

        private static string GroupedTablix(string name, string textbox, string value, string top, string left)
            => $@"<Tablix Name=""{name}"">
              <TablixBody>
                <TablixColumns><TablixColumn><Width>6cm</Width></TablixColumn></TablixColumns>
                <TablixRows><TablixRow><Height>0.6cm</Height><TablixCells><TablixCell><CellContents>
                  {Textbox(textbox, value, "0cm", "0cm", "6cm", "0.6cm")}
                </CellContents></TablixCell></TablixCells></TablixRow></TablixRows>
              </TablixBody>
              <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
              <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""D"" /></TablixMember></TablixMembers></TablixRowHierarchy>
              <DataSetName>Data</DataSetName><Top>{top}</Top><Left>{left}</Left><Height>0.6cm</Height><Width>6cm</Width>
            </Tablix>";

        private static string SideBySideItems() =>
            GroupedTablix("A", "LeftItem", "=Fields!Name.Value", "0.1cm", "0cm") +
            StaticTablix("Rt", "RightItem", "RIGHT", "0.1cm", "8cm") +
            Textbox("X", "BESIDE", "0.3cm", "14.5cm", "3cm", "0.6cm");

        private static string Rectangle(string top, string inner) => $@"
          <Rectangle Name=""R""><Top>{top}</Top><Left>0cm</Left><Height>4cm</Height><Width>18cm</Width>
            <ReportItems>{inner}</ReportItems><Style /></Rectangle>";

        private static string Report(string items) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2008}"">
  <Width>18cm</Width>
  <DataSources><DataSource Name=""Src""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>Src</DataSourceName><CommandText /></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>10cm</Height><ReportItems>{items}</ReportItems></Body>
  <Page><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth>
    <LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin>
    <TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin></Page>
  <Language>en-US</Language>
</Report>";

        private async Task<List<PageText>> Printed(string rdl)
        {
            var parser = new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native };
            using var report = await parser.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            var data = new DataTable("Data");
            data.Columns.Add("Name", typeof(string));
            foreach (string n in new[] { "a", "b", "c", "d" })
                data.Rows.Add(n);
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>()
                .Where(t => !string.IsNullOrEmpty(t.Text)).ToList();
        }

        [Test]
        public async Task AnItemBesideATableInARectangle_StartsAtItsOwnTop()
        {
            var printed = await Printed(Report(Rectangle("1cm", SideBySideItems())));
            var a = printed.First(t => t.Text == "a");
            var right = printed.Single(t => t.Text == "RIGHT");
            var beside = printed.Single(t => t.Text == "BESIDE");

            Assert.That(right.Y, Is.EqualTo(a.Y).Within(0.1f));
            Assert.That(beside.Y, Is.EqualTo(2.3f * Cm).Within(0.1f));
        }

        [Test]
        public async Task AnItemBesideATableInAListCell_StartsAtItsOwnTop()
        {
            string list = $@"<Tablix Name=""L"">
              <TablixBody>
                <TablixColumns><TablixColumn><Width>18cm</Width></TablixColumn></TablixColumns>
                <TablixRows><TablixRow><Height>4cm</Height><TablixCells><TablixCell><CellContents>
                  {Rectangle("0cm", SideBySideItems())}
                </CellContents></TablixCell></TablixCells></TablixRow></TablixRows>
              </TablixBody>
              <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
              <TablixRowHierarchy><TablixMembers><TablixMember>
                <Group Name=""All""><GroupExpressions><GroupExpression>=1</GroupExpression></GroupExpressions></Group>
              </TablixMember></TablixMembers></TablixRowHierarchy>
              <DataSetName>Data</DataSetName><Top>0cm</Top><Left>0cm</Left><Height>4cm</Height><Width>18cm</Width>
            </Tablix>";
            var printed = await Printed(Report(list));
            var a = printed.First(t => t.Text == "a");
            var right = printed.Single(t => t.Text == "RIGHT");

            Assert.That(right.Y, Is.EqualTo(a.Y).Within(0.1f));
        }
    }
}
#endif
