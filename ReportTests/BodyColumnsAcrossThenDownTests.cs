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
    /// <c>&lt;Custom&gt;&lt;ColumnDirection&gt;AcrossThenDown&lt;/ColumnDirection&gt;&lt;/Custom&gt;</c> prints a
    /// table's detail records across a line of columns before stepping down, as a sheet of labels
    /// prints: each record in the next column at the line's top, the next line below the tallest
    /// record, and a new page starting again in the first column. Without it the columns fill down
    /// then across, as before.
    /// </summary>
    [TestFixture]
    public class BodyColumnsAcrossThenDownTests
    {
        // Three 2in columns 0.25in apart between half-inch margins, one-inch records, and three
        // lines to a 4in page.
        private const float Left = 36f, Top = 36f, Step = (2f + 0.25f) * 72f, Line = 72f;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Rdl(int records, string direction, bool footer = false)
        {
            var rows = new StringBuilder();
            for (int i = 1; i <= records; i++)
                rows.Append($"<Row><Name>L{i}</Name></Row>");
            string custom = direction == null ? "" : $"<Custom><ColumnDirection>{direction}</ColumnDirection></Custom>";
            string footerRows = footer
                ? @"<Footer><TableRows><TableRow><Height>0.25in</Height><TableCells><TableCell><ReportItems><Textbox Name=""End""><Value>END</Value></Textbox></ReportItems></TableCell></TableCells></TableRow></TableRows></Footer>"
                : "";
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
    <Height>1in</Height>
    <Columns>3</Columns><ColumnSpacing>0.25in</ColumnSpacing>
    <ReportItems>
      <Table Name=""Labels"">
        <DataSetName>Data</DataSetName>
        <Top>0in</Top><Left>0in</Left><Width>2in</Width>
        <TableColumns><TableColumn><Width>2in</Width></TableColumn></TableColumns>
        <Details><TableRows><TableRow><Height>1in</Height><TableCells>
          <TableCell><ReportItems><Textbox Name=""Label""><Value>=Fields!Name.Value</Value></Textbox></ReportItems></TableCell>
        </TableCells></TableRow></TableRows></Details>
        {footerRows}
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
        public async Task Records_FillALineOfColumns_ThenStepDown_AndANewPageStartsInTheFirstColumn()
        {
            var placed = await Placed(Rdl(11, "AcrossThenDown"));
            Assert.Multiple(() =>
            {
                for (int i = 0; i < 9; i++)
                {
                    var (page, x, y) = placed[$"L{i + 1}"];
                    Assert.That(page, Is.EqualTo(0), $"L{i + 1} page");
                    Assert.That(x, Is.EqualTo(Left + i % 3 * Step).Within(0.5f), $"L{i + 1} x");
                    Assert.That(y, Is.EqualTo(Top + i / 3 * Line).Within(0.5f), $"L{i + 1} y");
                }
                Assert.That(placed["L10"], Is.EqualTo((1, Left, Top)).Using<(int, float, float)>(Near), "L10");
                Assert.That(placed["L11"], Is.EqualTo((1, Left + Step, Top)).Using<(int, float, float)>(Near), "L11");
            });
        }

        [Test]
        public async Task WhatFollowsTheRecords_PrintsBelowTheirLastLine_FromTheLeftEdge()
        {
            var placed = await Placed(Rdl(4, "AcrossThenDown", footer: true));
            Assert.Multiple(() =>
            {
                Assert.That(placed["L4"], Is.EqualTo((0, Left, Top + Line)).Using<(int, float, float)>(Near), "L4");
                Assert.That(placed["END"], Is.EqualTo((0, Left, Top + 2 * Line)).Using<(int, float, float)>(Near), "END");
            });
        }

        [Test]
        public async Task WithoutTheDirection_ColumnsFillDownThenAcross()
        {
            var placed = await Placed(Rdl(4, null));
            Assert.Multiple(() =>
            {
                Assert.That(placed["L2"], Is.EqualTo((0, Left, Top + Line)).Using<(int, float, float)>(Near), "L2");
                Assert.That(placed["L4"], Is.EqualTo((0, Left + Step, Top)).Using<(int, float, float)>(Near), "L4");
            });
        }

        private static bool Near((int Page, float X, float Y) a, (int Page, float X, float Y) b) =>
            a.Page == b.Page && System.Math.Abs(a.X - b.X) < 0.5f && System.Math.Abs(a.Y - b.Y) < 0.5f;
    }
}
#endif
