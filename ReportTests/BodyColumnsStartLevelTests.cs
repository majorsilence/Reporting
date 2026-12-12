#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A body in more than one column whose report asks for
    /// <c>&lt;Custom&gt;&lt;ColumnsStartLevel&gt;true&lt;/ColumnsStartLevel&gt;&lt;/Custom&gt;</c> starts each
    /// column after the first level with the first, where the body's table starts on the page, below a
    /// title above the table, as Crystal Reports prints details in columns under its report header. A
    /// later page has nothing above the table, so its columns start at the top. Without it a column
    /// starts at the top of the page's body, above where the first column's table starts, as before.
    /// </summary>
    [TestFixture]
    public class BodyColumnsStartLevelTests
    {
        // Three 2in columns 0.25in apart between half-inch margins, a half-inch title above the table,
        // one-inch records, and a 4in page: two records in a column on page 1 and three on page 2.
        private const float Left = 36f, Top = 36f, Step = (2f + 0.25f) * 72f, Line = 72f, Title = 36f;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Rdl(int records, bool startLevel)
        {
            var rows = new StringBuilder();
            for (int i = 1; i <= records; i++)
                rows.Append($"<Row><Name>L{i}</Name></Row>");
            string custom = startLevel ? "<Custom><ColumnsStartLevel>true</ColumnsStartLevel></Custom>" : "";
            return $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"" xmlns:rd=""http://schemas.microsoft.com/SQLServer/reporting/reportdesigner"">
  {custom}
  <Width>2in</Width><PageWidth>8.5in</PageWidth><PageHeight>4in</PageHeight>
  <TopMargin>0.5in</TopMargin><BottomMargin>0.5in</BottomMargin><LeftMargin>0.5in</LeftMargin><RightMargin>0.5in</RightMargin>
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>xxx</DataProvider><ConnectString>none</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets>
    <DataSet Name=""Data"">
      <Query><DataSourceName>DS1</DataSourceName><CommandText></CommandText></Query>
      <Fields><Field Name=""Name""><DataField>Name</DataField><rd:TypeName>System.String</rd:TypeName></Field></Fields>
      <fyi:Rows xmlns:fyi=""http://www.fyireporting.com/schemas"">{rows}</fyi:Rows>
    </DataSet>
  </DataSets>
  <Body>
    <Height>1.5in</Height>
    <Columns>3</Columns><ColumnSpacing>0.25in</ColumnSpacing>
    <ReportItems>
      <Textbox Name=""Title""><Top>0in</Top><Left>0in</Left><Width>2in</Width><Height>0.5in</Height><Value>TITLE</Value></Textbox>
      <Table Name=""Labels"">
        <DataSetName>Data</DataSetName>
        <Top>0.5in</Top><Left>0in</Left><Width>2in</Width>
        <TableColumns><TableColumn><Width>2in</Width></TableColumn></TableColumns>
        <Details><TableRows><TableRow><Height>1in</Height><TableCells>
          <TableCell><ReportItems><Textbox Name=""Label""><Value>=Fields!Name.Value</Value></Textbox></ReportItems></TableCell>
        </TableCells></TableRow></TableRows></Details>
      </Table>
    </ReportItems>
  </Body>
</Report>";
        }

        // Each text on each page: (page index, x, y) by its text.
        private static async Task<Dictionary<string, (int Page, float X, float Y)>> Placed(string rdl)
        {
            using var report = await new RDLParser(rdl).Parse();
            await report.RunGetData();
            Pages pages = await report.BuildPages();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(8));
            var placed = new Dictionary<string, (int, float, float)>();
            var all = pages.Cast<Page>().ToList();
            for (int p = 0; p < all.Count; p++)
                foreach (PageText t in all[p].OfType<PageText>())
                    placed[t.Text] = (p, t.X, t.Y);
            return placed;
        }

        [Test]
        public async Task LaterColumns_StartLevelWithTheFirst_BelowWhatIsAboveTheTable()
        {
            var placed = await Placed(Rdl(10, true));
            Assert.Multiple(() =>
            {
                Assert.That(placed["TITLE"], Is.EqualTo((0, Left, Top)).Using<(int, float, float)>(Near), "TITLE");
                Assert.That(placed["L1"], Is.EqualTo((0, Left, Top + Title)).Using<(int, float, float)>(Near), "L1");
                Assert.That(placed["L2"], Is.EqualTo((0, Left, Top + Title + Line)).Using<(int, float, float)>(Near), "L2");
                Assert.That(placed["L3"], Is.EqualTo((0, Left + Step, Top + Title)).Using<(int, float, float)>(Near), "L3");
                Assert.That(placed["L5"], Is.EqualTo((0, Left + 2 * Step, Top + Title)).Using<(int, float, float)>(Near), "L5");
                Assert.That(placed["L7"], Is.EqualTo((1, Left, Top)).Using<(int, float, float)>(Near), "L7");
                Assert.That(placed["L10"], Is.EqualTo((1, Left + Step, Top)).Using<(int, float, float)>(Near), "L10");
            });
        }

        [Test]
        public async Task WithoutIt_LaterColumnsStartAtTheTopOfTheBody()
        {
            var placed = await Placed(Rdl(4, false));
            Assert.Multiple(() =>
            {
                Assert.That(placed["L1"], Is.EqualTo((0, Left, Top + Title)).Using<(int, float, float)>(Near), "L1");
                Assert.That(placed["L3"], Is.EqualTo((0, Left + Step, Top)).Using<(int, float, float)>(Near), "L3");
            });
        }

        private static bool Near((int Page, float X, float Y) a, (int Page, float X, float Y) b) =>
            a.Page == b.Page && System.Math.Abs(a.X - b.X) < 0.5f && System.Math.Abs(a.Y - b.Y) < 0.5f;
    }
}
#endif
