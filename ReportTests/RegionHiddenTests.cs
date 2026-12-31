#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A data region's own Visibility/Hidden expression that counts its rows (CountRows() or
    /// RowNumber()) is evaluated with the first of the region's filtered rows, or with no row
    /// when it has none. It previously ran before the region had any rows, so the table's
    /// CountRows() saw zero and hid a table that had rows (ENG-02c).
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class RegionHiddenTests
    {
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";
        private const string CountRowsHidden = "<Visibility><Hidden>=CountRows() &lt;= 0</Hidden></Visibility>";
        private const string RowNumberHidden = "<Visibility><Hidden>=IIf(RowNumber(\"Data\") = 0, True, False)</Hidden></Visibility>";
        private const string NoRowsFilter = "<Filters><Filter><FilterExpression>=Fields!Name.Value</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>zzz</FilterValue></FilterValues></Filter></Filters>";

        private readonly bool _native;

        public RegionHiddenTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Report(string items) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2008}"">
  <Width>6in</Width>
  <DataSources><DataSource Name=""Src""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>Src</DataSourceName><CommandText /></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>10cm</Height><ReportItems>{items}</ReportItems></Body>
</Report>";

        private static string Textbox(string name, string value) => $@"<Textbox Name=""{name}""><CanGrow>true</CanGrow>
          <Paragraphs><Paragraph><TextRuns><TextRun><Value>{value}</Value></TextRun></TextRuns></Paragraph></Paragraphs>
          <Style /></Textbox>";

        private static string Tablix(string name, string textboxName, string value, string hidden, string filters = "", string noRows = "", string top = "0cm")
        {
            return $@"<Tablix Name=""{name}"">
              <TablixBody>
                <TablixColumns><TablixColumn><Width>6cm</Width></TablixColumn></TablixColumns>
                <TablixRows><TablixRow><Height>0.6cm</Height><TablixCells><TablixCell><CellContents>
                  {Textbox(textboxName, value)}
                </CellContents></TablixCell></TablixCells></TablixRow></TablixRows>
              </TablixBody>
              <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
              <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""D"" /></TablixMember></TablixMembers></TablixRowHierarchy>
              <DataSetName>Data</DataSetName><Top>{top}</Top><Left>0cm</Left><Height>0.6cm</Height><Width>6cm</Width>
              {hidden}{filters}{noRows}
            </Tablix>";
        }

        private static string GroupedTablix(string hidden)
        {
            return $@"<Tablix Name=""L"">
              <TablixBody>
                <TablixColumns><TablixColumn><Width>6cm</Width></TablixColumn></TablixColumns>
                <TablixRows><TablixRow><Height>0.6cm</Height><TablixCells><TablixCell><CellContents>
                  {Textbox("ListItem", "=Fields!Name.Value")}
                </CellContents></TablixCell></TablixCells></TablixRow></TablixRows>
              </TablixBody>
              <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
              <TablixRowHierarchy><TablixMembers><TablixMember>
                <Group Name=""ByName""><GroupExpressions><GroupExpression>=Fields!Name.Value</GroupExpression></GroupExpressions></Group>
              </TablixMember></TablixMembers></TablixRowHierarchy>
              <DataSetName>Data</DataSetName><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>6cm</Width>
              {hidden}
            </Tablix>";
        }

        private async Task<Report> Load(string rdl)
        {
            var parser = new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native };
            var report = await parser.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            var data = new DataTable("Data");
            data.Columns.Add("Name", typeof(string));
            foreach (string n in new[] { "a", "b", "c", "d" })
                data.Rows.Add(n);
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            return report;
        }

        private async Task<string[]> Texts(string rdl)
        {
            using var report = await Load(rdl);
            var pages = await report.BuildPages();
            return pages.Cast<Page>()
                .SelectMany(p => p.Cast<PageItem>()).OfType<PageText>()
                .OrderBy(t => t.Y).ThenBy(t => t.X)
                .Select(t => t.Text).Where(t => !string.IsNullOrEmpty(t)).ToArray();
        }

        [Test]
        public async Task ARegionsOwnHidden_CountsTheRegionsRows()
        {
            string rdl = Report(
                Tablix("T", "A", "=Fields!Name.Value", CountRowsHidden) +
                Tablix("U", "B", "=\"u\" &amp; Fields!Name.Value", RowNumberHidden, top: "6cm"));

            Assert.That(await Texts(rdl), Is.EqualTo(new[] { "a", "b", "c", "d", "ua", "ub", "uc", "ud" }));
        }

        [TestCase(CountRowsHidden)]
        [TestCase(RowNumberHidden)]
        public async Task AOneCellGroupedTablix_WithTheSameHidden_PrintsItsRows(string hidden)
        {
            Assert.That(await Texts(Report(GroupedTablix(hidden))), Is.EqualTo(new[] { "a", "b", "c", "d" }));
        }

        [Test]
        public async Task AHiddenRegionWhoseFiltersRemoveEveryRow_PrintsNothing()
        {
            string rdl = Report(Tablix("T", "A", "=Fields!Name.Value", CountRowsHidden, NoRowsFilter,
                "<NoRowsMessage>EMPTY</NoRowsMessage>"));

            Assert.That(await Texts(rdl), Is.Empty);
        }

        private async Task<string[]> HtmlWords(string rdl)
        {
            using var report = await Load(rdl);
            using var memory = new MemoryStreamGen();
            await report.RunRender(memory, OutputPresentationType.HTML);
            string text = Regex.Replace(memory.GetText(), "<style.*?</style>|<script.*?</script>|<[^>]+>", "", RegexOptions.Singleline);
            return Regex.Split(text, @"\s+").Where(w => w.Length > 0).ToArray();
        }

        [Test]
        public async Task ARegionHiddenByItsOwnRows_PrintsItsRowsInHtml()
        {
            string rdl = Report(
                Tablix("T", "A", "=Fields!Name.Value", CountRowsHidden) +
                Tablix("U", "B", "=\"u\" &amp; Fields!Name.Value", RowNumberHidden, top: "6cm"));
            var words = await HtmlWords(rdl);

            Assert.That(words, Is.EquivalentTo(new[] { "a", "b", "c", "d", "ua", "ub", "uc", "ud" }));
        }

        // HTML cannot open a toggle, so a hidden region that names a ToggleItem is still written
        // out: omitting it would lose the region and leave nothing that could reveal it.
        [Test]
        public async Task AHiddenRegionWithAToggleItem_IsStillWrittenInHtml()
        {
            string hidden = "<Visibility><Hidden>true</Hidden><ToggleItem>Tog</ToggleItem></Visibility>";
            string toggle = @"<Textbox Name=""Tog""><Top>0cm</Top><Left>0cm</Left><Width>2cm</Width><Height>0.6cm</Height>
              <Paragraphs><Paragraph><TextRuns><TextRun><Value>Tog</Value></TextRun></TextRuns></Paragraph></Paragraphs><Style /></Textbox>";
            string rdl = Report(
                toggle +
                Tablix("T", "A", "=Fields!Name.Value", hidden, top: "2cm"));
            var words = await HtmlWords(rdl);

            Assert.That(words, Is.EquivalentTo(new[] { "Tog", "a", "b", "c", "d" }));
        }

        [Test]
        public async Task AHiddenRegionWithoutAToggleItem_IsLeftOutOfHtml()
        {
            string hidden = "<Visibility><Hidden>true</Hidden></Visibility>";
            string rdl = Report(Tablix("T", "A", "=Fields!Name.Value", hidden));

            Assert.That(await HtmlWords(rdl), Is.Empty);
        }
    }
}
#endif
