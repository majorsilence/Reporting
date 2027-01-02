using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A heading row that is kept with the group after it does not stay alone at the foot of a
    /// page: it starts the next page with the first detail row it is kept with. Checked in both
    /// the native Tablix path and the 2005 Table it is converted to.
    /// </summary>
    [TestFixture(false)]
    [TestFixture(true)]
    public class HeaderRowNotOrphanedTests
    {
        private readonly bool _native;

        public HeaderRowNotOrphanedTests(bool native)
        {
            _native = native;
        }

        private const string Ns = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        [SetUp]
        public void SetUp()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            Majorsilence.Reporting.RoslynCode.RoslynCodeCompiler.Register();
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("en-US");
        }

        private static DataTable Data()
        {
            var table = new DataTable();
            table.Columns.Add("Name", typeof(string));
            table.Rows.Add("a");
            table.Rows.Add("b");
            table.Rows.Add("c");
            table.Rows.Add("d");
            return table;
        }

        private const string Rdl = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition"">
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>DS1</DataSourceName><CommandText>/* Local Query */</CommandText></Query><Fields><Field Name=""Name""><DataField>Name</DataField></Field></Fields></DataSet></DataSets>
  <Body><ReportItems>
    <Textbox Name=""Above""><Value>ABOVE</Value><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>6cm</Width></Textbox>
    <Tablix Name=""T"">
      <TablixBody>
        <TablixColumns><TablixColumn><Width>6cm</Width></TablixColumn></TablixColumns>
        <TablixRows>
          <TablixRow><Height>4cm</Height><TablixCells><TablixCell><CellContents><Textbox Name=""H""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>COLHEAD</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow>
          <TablixRow><Height>4cm</Height><TablixCells><TablixCell><CellContents><Textbox Name=""A""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>=Fields!Name.Value</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow>
        </TablixRows>
      </TablixBody>
      <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
      <TablixRowHierarchy><TablixMembers>
        <TablixMember><KeepWithGroup>After</KeepWithGroup><RepeatOnNewPage>true</RepeatOnNewPage></TablixMember>
        <TablixMember><Group Name=""D"" /></TablixMember>
      </TablixMembers></TablixRowHierarchy>
      <DataSetName>Data</DataSetName>
      <Top>22cm</Top><Left>0cm</Left><Height>8cm</Height><Width>6cm</Width>
    </Tablix>
  </ReportItems><Height>30cm</Height></Body>
  <Width>18cm</Width>
  <Page><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth><TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin><LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin></Page>
</Report>";

        private async Task<List<(string Text, int Page)>> Printed()
        {
            var parser = new RDLParser(Rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native };
            using var report = await parser.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            report.ErrorReset();
            await report.DataSets["Data"].SetData(Data());
            await report.RunGetData(new Dictionary<string, object>());
            var pages = await report.BuildPages();
            return pages.Cast<Page>()
                .SelectMany(p => p.Cast<PageItem>().OfType<PageText>()
                    .Where(t => !string.IsNullOrEmpty(t.Text))
                    .Select(t => (t.Text, p.PageNumber)))
                .ToList();
        }

        [Test]
        public async Task AHeadingRow_IsNotLeftAloneAtTheFootOfAPage()
        {
            var items = await Printed();

            Assert.That(items.Select(i => (i.Text, i.Page)), Is.EqualTo(new[]
            {
                ("ABOVE", 1), ("COLHEAD", 2), ("a", 2), ("b", 2), ("c", 2), ("d", 2),
            }));
        }
    }
}
