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
    /// A Rectangle or a table with KeepTogether true that does not fit in what is left of its
    /// page moves whole to the top of the next page (ENG-21b, ENG-29). One that is taller than
    /// a page stays where it is and runs across the break.
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class KeepTogetherTests
    {
        private const string Ns2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";
        private const string Ns = "http://schemas.microsoft.com/sqlserver/reporting/2010/01/reportdefinition";
        private const float Cm = 72f / 2.54f;
        private readonly bool _native;

        public KeepTogetherTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private const string DataSets = @"
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>DS1</DataSourceName><CommandText>/* Local Query */</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField><TypeName>System.String</TypeName></Field></Fields>
  </DataSet></DataSets>";

        private static string Report(string body) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns}"">
  {DataSets}
  <ReportSections><ReportSection><Body><ReportItems>{body}</ReportItems><Height>36cm</Height></Body><Width>18cm</Width>
  <Page><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth><LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin><TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin></Page></ReportSection></ReportSections>
  <Language>en-US</Language>
</Report>";

        private const string Above =
            @"<Textbox Name=""Z""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>ABOVE</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>6cm</Width><Style></Style></Textbox>";

        private static string TextBox(string name, string text, string top) =>
            $@"<Textbox Name=""{name}""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{text}</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Top>{top}</Top><Left>0cm</Left><Height>0.6cm</Height><Width>6cm</Width><Style></Style></Textbox>";

        // rectangle-keep-together.rdl: the rectangle at 15 cm with a 20 cm height does not fit
        // under ABOVE and fits on an empty page.
        private static readonly string RectangleKeptTogether = Report(Above +
            @"<Rectangle Name=""R""><ReportItems>" + TextBox("A", "FIRST", "0cm") + TextBox("B", "LAST", "19cm") +
            @"</ReportItems><KeepTogether>true</KeepTogether><Top>15cm</Top><Left>0cm</Left><Height>20cm</Height><Width>10cm</Width></Rectangle>");

        private static string TablixRow(string height) =>
            $@"<TablixRow><Height>{height}</Height><TablixCells><TablixCell><CellContents><Textbox Name=""A""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>=Fields!Name.Value</Value><Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Style></Style></Textbox></CellContents></TablixCell></TablixCells></TablixRow>";

        private static string TablixKeptTogether(string rowHeight, string top = "20cm", string height = "3cm", string below = null) => Report(Above +
            $@"<Tablix Name=""T""><TablixBody><TablixColumns><TablixColumn><Width>6cm</Width></TablixColumn></TablixColumns>
<TablixRows>{TablixRow(rowHeight)}</TablixRows></TablixBody>
<TablixColumnHierarchy><TablixMembers><TablixMember/></TablixMembers></TablixColumnHierarchy>
<TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""D""/></TablixMember></TablixMembers></TablixRowHierarchy>
<DataSetName>Data</DataSetName><Top>{top}</Top><Left>0cm</Left><Height>{height}</Height><Width>6.0cm</Width><KeepTogether>true</KeepTogether></Tablix>" + (below ?? ""));

        // A shape taller than a page that stays where it began, with an item below it.
        private static readonly string TallRectangleKeptTogether = Report(Above +
            @"<Rectangle Name=""R""><ReportItems>" + TextBox("A", "FIRST", "0cm") + TextBox("B", "LAST", "29cm") +
            @"</ReportItems><KeepTogether>true</KeepTogether><Top>5cm</Top><Left>0cm</Left><Height>30cm</Height><Width>10cm</Width></Rectangle>" +
            TextBox("X", "BELOW", "35cm"));

        private static readonly string TallListKeptTogether = Report(Above +
            @"<List Name=""L""><DataSetName>Data</DataSetName><Top>5cm</Top><Left>0cm</Left><Width>6cm</Width><Height>30cm</Height><KeepTogether>true</KeepTogether><ReportItems>" +
            TextBox("A", "FIRST", "0cm") + TextBox("B", "LAST", "29cm") +
            @"</ReportItems></List>" + TextBox("X", "BELOW", "35cm"));

        // U-21b-grow: the rectangle at 5 cm, 20 cm high, holds a 4-row Tablix of 1 cm design
        // height and 2 cm rows at its foot: it grows to 27 cm, too tall for page 1, and fits
        // on page 2.
        private static readonly string RectangleThatGrowsPastThePage = Report(Above +
            @"<Rectangle Name=""R""><ReportItems>" + TextBox("A", "FIRST", "0cm") +
            $@"<Tablix Name=""T2""><TablixBody><TablixColumns><TablixColumn><Width>6cm</Width></TablixColumn></TablixColumns>
<TablixRows>{TablixRow("2cm")}</TablixRows></TablixBody>
<TablixColumnHierarchy><TablixMembers><TablixMember/></TablixMembers></TablixColumnHierarchy>
<TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""D""/></TablixMember></TablixMembers></TablixRowHierarchy>
<DataSetName>Data</DataSetName><Top>19cm</Top><Left>0cm</Left><Height>1cm</Height><Width>6.0cm</Width></Tablix>" +
            @"</ReportItems><KeepTogether>true</KeepTogether><Top>5cm</Top><Left>0cm</Left><Height>20cm</Height><Width>10cm</Width></Rectangle>");

        private static string Table2005(string rowHeight, string top, string height, string below = null) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2005}"">
  <Width>18cm</Width><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth>
  <LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin><TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin>
  {DataSets}
  <Body><Height>36cm</Height><ReportItems>
    <Textbox Name=""Z""><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>6cm</Width><Value>ABOVE</Value></Textbox>
    <Table Name=""T""><KeepTogether>true</KeepTogether><DataSetName>Data</DataSetName><Top>{top}</Top><Left>0cm</Left><Width>6cm</Width><Height>{height}</Height>
      <TableColumns><TableColumn><Width>6cm</Width></TableColumn></TableColumns>
      <Details><TableRows><TableRow><Height>{rowHeight}</Height><TableCells><TableCell><ReportItems>
        <Textbox Name=""A""><Value>=Fields!Name.Value</Value></Textbox>
      </ReportItems></TableCell></TableCells></TableRow></TableRows></Details>
    </Table>
    {below ?? ""}
  </ReportItems></Body>
</Report>";

        // Tablix of 30 rows, 2 cm each, at the left of the body: it runs over pages 1-3. Beside
        // it, with no YParent because both start at the top, a KeepTogether rectangle taller than
        // the page used to take back the pages the table had started.
        private static readonly string LongTableBesideKeptTogetherRectangle = Report(
            $@"<Tablix Name=""T""><TablixBody><TablixColumns><TablixColumn><Width>6cm</Width></TablixColumn></TablixColumns>
<TablixRows>{TablixRow("2cm")}</TablixRows></TablixBody>
<TablixColumnHierarchy><TablixMembers><TablixMember/></TablixMembers></TablixColumnHierarchy>
<TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""D""/></TablixMember></TablixMembers></TablixRowHierarchy>
<DataSetName>Data</DataSetName><Top>0cm</Top><Left>0cm</Left><Height>60cm</Height><Width>6.0cm</Width></Tablix>" +
            @"<Rectangle Name=""R""><ReportItems>" + TextBox("K", "KEEP", "0cm") +
            @"</ReportItems><KeepTogether>true</KeepTogether><Top>0cm</Top><Left>8cm</Left><Height>30cm</Height><Width>6cm</Width></Rectangle>");

        private async Task<List<(int Page, string Text, float X, float Y, float H)>> Printed(string rdl, string[] names = null)
        {
            var parser = new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native };
            var report = await parser.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            var table = new DataTable();
            table.Columns.Add("Name", typeof(string));
            foreach (string name in names ?? new[] { "a", "b", "c", "d" })
                table.Rows.Add(name);
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>().OfType<PageText>()
                .Where(t => !string.IsNullOrEmpty(t.Text))
                .Select(t => (p.PageNumber, t.Text, t.X, t.Y, t.H))).ToList();
        }

        [Test]
        public async Task ARectangleKeptTogether_MovesWholeToTheNextPage()
        {
            var items = await Printed(RectangleKeptTogether);
            var above = items.Single(i => i.Text == "ABOVE");
            var first = items.Single(i => i.Text == "FIRST");
            var last = items.Single(i => i.Text == "LAST");

            Assert.That((above.Page, first.Page, last.Page), Is.EqualTo((1, 2, 2)));
            Assert.That(first.Y, Is.EqualTo(1 * Cm).Within(0.1f));
            Assert.That(last.Y - first.Y, Is.EqualTo(19 * Cm).Within(0.1f));
        }

        [Test]
        public async Task ATablixKeptTogether_MovesWholeToTheNextPage()
        {
            var items = await Printed(TablixKeptTogether("3cm"));
            Assert.That(items.Select(i => (i.Text, i.Page)),
                Is.EqualTo(new[] { ("ABOVE", 1), ("a", 2), ("b", 2), ("c", 2), ("d", 2) }));
        }

        [Test]
        public async Task ATablixTallerThanAPage_StartsWhereItIs()
        {
            // At 5 cm down, a first row fits on page 1, the fourth does not: the table is taller
            // than a page, so KeepTogether leaves it where it is to run across the break.
            var items = await Printed(TablixKeptTogether("9cm", top: "5cm", height: "9cm"));
            Assert.That(items.Single(i => i.Text == "a").Page, Is.EqualTo(1));
        }

        [Test]
        public async Task ATablixTallerThanAPage_LeavesTheItemBelowItAfterItsLastRow()
        {
            var items = await Printed(TablixKeptTogether("9cm", top: "5cm", height: "9cm",
                below: TextBox("X", "BELOW", "14cm")));
            var lastRow = items.Single(i => i.Text == "d");
            var below = items.Single(i => i.Text == "BELOW");

            Assert.That(below.Page, Is.EqualTo(lastRow.Page));
            Assert.That(below.Y, Is.GreaterThanOrEqualTo(lastRow.Y + 9 * Cm - 0.5f));
        }

        [Test]
        public async Task A2005TableKeptTogether_MovesWholeToTheNextPage()
        {
            var items = await Printed(Table2005("3cm", "20cm", "3cm"));
            Assert.That(items.Select(i => (i.Text, i.Page)),
                Is.EqualTo(new[] { ("ABOVE", 1), ("a", 2), ("b", 2), ("c", 2), ("d", 2) }));
        }

        [Test]
        public async Task A2005TableTallerThanAPage_StartsWhereItIs()
        {
            var items = await Printed(Table2005("9cm", "5cm", "9cm"));
            Assert.That(items.Single(i => i.Text == "a").Page, Is.EqualTo(1));
        }

        [Test]
        public async Task A2005TableTallerThanAPage_LeavesTheItemBelowItAfterItsLastRow()
        {
            var belowRdl = @"<Textbox Name=""X""><Top>14cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>6cm</Width><Value>BELOW</Value></Textbox>";
            var items = await Printed(Table2005("9cm", "5cm", "9cm", below: belowRdl));
            var lastRow = items.Single(i => i.Text == "d");
            var below = items.Single(i => i.Text == "BELOW");

            Assert.That(below.Page, Is.EqualTo(lastRow.Page));
            Assert.That(below.Y, Is.GreaterThanOrEqualTo(lastRow.Y + 9 * Cm - 0.5f));
        }

        [Test]
        public async Task ATallRectangle_LeavesTheItemBelowItAfterItsLastItem()
        {
            var items = await Printed(TallRectangleKeptTogether);
            var lastItem = items.Single(i => i.Text == "LAST");
            var below = items.Single(i => i.Text == "BELOW");

            Assert.That(below.Page, Is.EqualTo(lastItem.Page));
            Assert.That(below.Y, Is.GreaterThanOrEqualTo(lastItem.Y + lastItem.H - 0.01f));
        }

        [Test]
        public async Task ATallList_LeavesTheItemBelowItAfterItsLastItem()
        {
            var items = await Printed(TallListKeptTogether, new[] { "a" });
            var lastItem = items.Single(i => i.Text == "LAST");
            var below = items.Single(i => i.Text == "BELOW");

            Assert.That(below.Page, Is.EqualTo(lastItem.Page));
            Assert.That(below.Y, Is.GreaterThanOrEqualTo(lastItem.Y + lastItem.H - 0.01f));
        }

        [Test]
        public async Task ARectangleThatGrowsPastThePage_MovesWholeToTheNextPage()
        {
            var items = await Printed(RectangleThatGrowsPastThePage);
            Assert.That(items.Select(i => i.Text), Is.EqualTo(new[] { "ABOVE", "FIRST", "a", "b", "c", "d" }));
            Assert.That(items.Where(i => i.Text != "ABOVE").Select(i => i.Page),
                Is.All.EqualTo(2));
        }

        [Test]
        public async Task AKeptTogetherRectangleThatMoves_LeavesItsNameLabelAndNumberingOnTheNewPage()
        {
            string rdl = Report(Above +
                @"<Rectangle Name=""R""><ReportItems>" + TextBox("A", "FIRST", "0cm") +
                @"</ReportItems><KeepTogether>true</KeepTogether><PageName>R</PageName><Label>RLABEL</Label><Custom><ResetPageNumberAfter>true</ResetPageNumberAfter></Custom><Top>15cm</Top><Left>0cm</Left><Height>20cm</Height><Width>10cm</Width></Rectangle>");
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            var table = new DataTable();
            table.Columns.Add("Name", typeof(string));
            table.Rows.Add("a");
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);
            Pages pages = await report.BuildPages();

            Assert.That(pages[0].PageName, Is.Null);
            Assert.That(pages[1].PageName, Is.EqualTo("R"));
            Assert.That(pages[0].EndsPageNumbering, Is.False);
            Assert.That(pages.GetDocumentMap().Select(e => e.Label), Is.EqualTo(new[] { "RLABEL" }));
            Assert.That(pages.GetDocumentMap()[0].PageIndex, Is.EqualTo(1));
        }

        [Test]
        public async Task AKeptTogetherRectangleBesideALongTable_LeavesTheTablesPages()
        {
            string[] names = Enumerable.Range(1, 30).Select(i => $"R{i:00}").ToArray();
            var items = await Printed(LongTableBesideKeptTogetherRectangle, names);

            Assert.That(items.Where(i => i.Text.StartsWith("R")).Select(i => i.Text),
                Is.EqualTo(names));
        }
    }
}
#endif
