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
    /// A static heading row above a table's details repeats on every page when its row member
    /// says RepeatOnNewPage, in the native Tablix path and in the 2005 Table it is converted to.
    /// </summary>
    [TestFixture(false)]
    [TestFixture(true)]
    public class RepeatedHeaderRowTests
    {
        private readonly bool _native;

        public RepeatedHeaderRowTests(bool native)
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

        private string Rdl(string rows, string members, string above = "")
        {
            return $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns}"">
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>DS1</DataSourceName><CommandText>/* Local Query */</CommandText></Query><Fields><Field Name=""Name""><DataField>Name</DataField></Field></Fields></DataSet></DataSets>
  <Body><ReportItems>
    {above}
    <Tablix Name=""T"">
      <TablixBody>
        <TablixColumns><TablixColumn><Width>200pt</Width></TablixColumn></TablixColumns>
        <TablixRows>{rows}</TablixRows>
      </TablixBody>
      <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
      <TablixRowHierarchy><TablixMembers>{members}</TablixMembers></TablixRowHierarchy>
      <DataSetName>Data</DataSetName>
      <Top>40pt</Top><Left>0pt</Left><Height>60pt</Height><Width>200pt</Width>
    </Tablix>
  </ReportItems><Height>300pt</Height></Body>
  <Width>300pt</Width>
  <Page><PageHeight>150pt</PageHeight><PageWidth>300pt</PageWidth><TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin></Page>
</Report>";
        }

        private const string HeaderRow = @"<TablixRow><Height>40pt</Height><TablixCells><TablixCell><CellContents><Textbox Name=""H""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>COLHEAD</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow>";
        private const string RepeatMember = @"<TablixMember><KeepWithGroup>After</KeepWithGroup><RepeatOnNewPage>true</RepeatOnNewPage></TablixMember>";
        private const string DetailMember = @"<TablixMember><Group Name=""D"" /></TablixMember>";
        private const string DetailRow = @"<TablixRow><Height>20pt</Height><TablixCells><TablixCell><CellContents><Textbox Name=""A""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>=Fields!Name.Value</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow>";

        private async Task<List<(string Text, int Page)>> Printed(string rows, string members, string above = "")
        {
            var parser = new RDLParser(Rdl(rows, members, above)) { SkipDatabaseSchemaValidation = true, NativeTablix = _native };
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
        public async Task AHeadingRowAskingToRepeat_PrintsOnEveryPage()
        {
            var items = await Printed(HeaderRow + DetailRow, RepeatMember + DetailMember);

            Assert.That(items.Where(i => i.Text == "COLHEAD").Select(i => i.Page), Is.EqualTo(new[] { 1, 2 }));
        }

        [Test]
        public async Task OnlyAHeadingRowAskingToRepeat_Repeats()
        {
            const string secondHeader = @"<TablixRow><Height>20pt</Height><TablixCells><TablixCell><CellContents><Textbox Name=""S""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>SUBHEAD</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow>";
            const string plainMember = @"<TablixMember><KeepWithGroup>After</KeepWithGroup></TablixMember>";

            var items = await Printed(HeaderRow + secondHeader + DetailRow,
                RepeatMember + plainMember + DetailMember);

            Assert.That(items.Where(i => i.Text == "COLHEAD").Select(i => i.Page), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(items.Where(i => i.Text == "SUBHEAD").Select(i => i.Page), Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public async Task AMixedRepeatingHeader_MovedToTheNextPage_StillPrintsItsOtherRows()
        {
            const string tallHeader = @"<TablixRow><Height>60pt</Height><TablixCells><TablixCell><CellContents><Textbox Name=""H""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>COLHEAD</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow>";
            const string tallOther = @"<TablixRow><Height>60pt</Height><TablixCells><TablixCell><CellContents><Textbox Name=""S""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>SUBHEAD</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow>";
            const string plainMember = @"<TablixMember><KeepWithGroup>After</KeepWithGroup></TablixMember>";
            const string above = @"<Textbox Name=""Top""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>ABOVE</Value></TextRun></TextRuns></Paragraph></Paragraphs><Top>0pt</Top><Left>0pt</Left><Height>30pt</Height><Width>200pt</Width></Textbox>";

            var items = await Printed(tallHeader + tallOther + DetailRow,
                RepeatMember + plainMember + DetailMember, above);

            Assert.That(items.Any(i => i.Text == "SUBHEAD"), Is.True, string.Join(", ", items));
        }

        [Test]
        public async Task AMixedHeaderStartingWithANonRepeatingRow_KeepsItsOrderWhenMoved()
        {
            const string tallHeader = @"<TablixRow><Height>60pt</Height><TablixCells><TablixCell><CellContents><Textbox Name=""H""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>COLHEAD</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow>";
            const string tallOther = @"<TablixRow><Height>60pt</Height><TablixCells><TablixCell><CellContents><Textbox Name=""S""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>SUBHEAD</Value></TextRun></TextRuns></Paragraph></Paragraphs></Textbox></CellContents></TablixCell></TablixCells></TablixRow>";
            const string plainMember = @"<TablixMember><KeepWithGroup>After</KeepWithGroup></TablixMember>";
            const string above = @"<Textbox Name=""Top""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>ABOVE</Value></TextRun></TextRuns></Paragraph></Paragraphs><Top>0pt</Top><Left>0pt</Left><Height>30pt</Height><Width>200pt</Width></Textbox>";

            var items = await Printed(tallOther + tallHeader + DetailRow,
                plainMember + RepeatMember + DetailMember, above);
            var page2 = items.Where(i => i.Page == 2).Select(i => i.Text).ToList();

            Assert.That(page2, Does.Contain("SUBHEAD"));
            Assert.That(page2, Does.Contain("COLHEAD"));
            Assert.That(page2.IndexOf("SUBHEAD"), Is.LessThan(page2.IndexOf("COLHEAD")));
        }
    }
}
