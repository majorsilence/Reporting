using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// An item in a Rectangle in the body moves to the next page when it does not fit, as the same
    /// item placed straight in the body does (#709). Only an item directly in the body was moved: a
    /// Textbox in a Rectangle stayed on its page at whatever position the rows above pushed it to,
    /// past the bottom of the body and under the page footer, while the table below it in the same
    /// Rectangle moved on, so the next page started with a table without its heading.
    /// </summary>
    [TestFixture]
    public class RectangleItemPageBreakTests
    {
        [SetUp]
        public void SetUp() => RdlEngineConfig.RdlEngineConfigInit();

        // A 4in page with 0.25in margins and a 0.5in footer: the body ends at 3.25in, 234pt.
        private const float BodyBottom = 234f;

        private const string Head = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>6in</Width><PageHeight>4in</PageHeight><PageWidth>6in</PageWidth>
  <TopMargin>0.25in</TopMargin><BottomMargin>0.25in</BottomMargin><LeftMargin>0.25in</LeftMargin><RightMargin>0.25in</RightMargin>
  <DataSources><DataSource Name=""DS""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString/></ConnectionProperties></DataSource></DataSources>
  <DataSets>
    <DataSet Name=""Lead""><Query><DataSourceName>DS</DataSourceName><CommandText>SELECT 1</CommandText></Query>
      <Fields><Field Name=""Name""><DataField>Name</DataField></Field></Fields></DataSet>
    <DataSet Name=""Tail""><Query><DataSourceName>DS</DataSourceName><CommandText>SELECT 1</CommandText></Query>
      <Fields><Field Name=""Name""><DataField>Name</DataField></Field></Fields></DataSet>
  </DataSets>
  <Body><Height>1.5in</Height><ReportItems>";

        private const string Tail = @"
  </ReportItems></Body>
  <PageFooter><Height>0.5in</Height><PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage>
    <ReportItems><Textbox Name=""Footer""><Top>0in</Top><Left>0in</Left><Height>0.25in</Height><Width>2in</Width><Value>FOOTER</Value></Textbox></ReportItems>
  </PageFooter>
</Report>";

        private static string Table(string name, string dataSet, string top) => $@"
        <Table Name=""{name}"">
          <DataSetName>{dataSet}</DataSetName><Top>{top}</Top><Left>0in</Left>
          <TableColumns><TableColumn><Width>4in</Width></TableColumn></TableColumns>
          <Details><TableRows><TableRow><Height>0.25in</Height><TableCells>
            <TableCell><ReportItems><Textbox Name=""{name}Cell""><Value>=Fields!Name.Value</Value></Textbox></ReportItems></TableCell>
          </TableCells></TableRow></TableRows></Details>
        </Table>";

        private static string Heading(string top) => $@"
        <Textbox Name=""Heading""><Top>{top}</Top><Left>0in</Left><Height>0.25in</Height><Width>2in</Width><Value>HEADING</Value></Textbox>";

        // The rows of the lead table push down what is below it.
        private static readonly string Lead = Table("LeadTable", "Lead", "0.25in");

        // The heading and its table straight in the body, at the places the rectangle puts them.
        private static string Flat() => Head + Lead + Heading("0.75in") + Table("TailTable", "Tail", "1in") + Tail;

        // The same heading and table in a bordered rectangle at 0.75in, designed 0.5in high.
        private static string InRectangle(bool keepTogether) => Head + Lead + $@"
    <Rectangle Name=""Box"">
      <Top>0.75in</Top><Left>0in</Left><Height>0.5in</Height><Width>4in</Width>{(keepTogether ? "<KeepTogether>true</KeepTogether>" : "")}
      <Style><BorderStyle><Default>Solid</Default></BorderStyle></Style>
      <ReportItems>" + Heading("0in") + Table("TailTable", "Tail", "0.25in") + @"
      </ReportItems>
    </Rectangle>" + Tail;

        private static async Task<List<Page>> Pages(string rdl, int leadRows, int tailRows = 3)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(8), string.Join(" | ", report.ErrorItems?.Cast<string>() ?? Enumerable.Empty<string>()));
            await report.DataSets["Lead"].SetData(Rows("LEAD-", leadRows));
            await report.DataSets["Tail"].SetData(Rows("TAIL-", tailRows));
            await report.RunGetData(null);
            return (await report.BuildPages()).Cast<Page>().ToList();
        }

        private static DataTable Rows(string prefix, int count)
        {
            var dt = new DataTable();
            dt.Columns.Add("Name", typeof(string));
            for (int i = 0; i < count; i++) dt.Rows.Add(prefix + i);
            return dt;
        }

        private static (int Page, PageText Text) Find(List<Page> pages, string text)
            => pages.SelectMany(p => p.Cast<PageItem>().OfType<PageText>().Where(t => t.Text == text).Select(t => (p.PageNumber, t))).Single();

        // 8 lead rows leave room for the heading but not its first row; 9 and 10 leave room for
        // neither, and the heading runs onto the bottom of the body.
        [TestCase(8)]
        [TestCase(9)]
        [TestCase(10)]
        public async Task A_textbox_in_a_body_rectangle_moves_to_the_next_page_as_it_does_without_the_rectangle(int leadRows)
        {
            var flat = await Pages(Flat(), leadRows);
            var boxed = await Pages(InRectangle(false), leadRows);
            var flatHeading = Find(flat, "HEADING");
            var boxedHeading = Find(boxed, "HEADING");
            var flatRow = Find(flat, "TAIL-0");
            var boxedRow = Find(boxed, "TAIL-0");

            Assert.Multiple(() =>
            {
                Assert.That(boxedHeading.Page, Is.EqualTo(flatHeading.Page), "the heading's page");
                Assert.That(boxedHeading.Text.Y, Is.EqualTo(flatHeading.Text.Y).Within(0.5f), "the heading's position on that page");
                Assert.That(boxedRow.Page, Is.EqualTo(flatRow.Page), "the first row's page");
                Assert.That(boxedRow.Text.Y, Is.EqualTo(flatRow.Text.Y).Within(0.5f), "the first row's position on that page");
                Assert.That(boxedHeading.Text.Y + boxedHeading.Text.H, Is.LessThanOrEqualTo(BodyBottom + 0.5f), "the heading ends above the footer");
            });
        }

        // A rectangle kept together that does not fit in what is left of a page moves whole to
        // the top of the next one, its heading and table together (ENG-21b).
        [TestCase(8)]
        [TestCase(9)]
        [TestCase(10)]
        public async Task A_kept_together_rectangle_moves_whole_to_the_next_page(int leadRows)
        {
            var boxed = await Pages(InRectangle(true), leadRows);
            var heading = Find(boxed, "HEADING");
            var row = Find(boxed, "TAIL-0");

            Assert.Multiple(() =>
            {
                Assert.That(heading.Page, Is.EqualTo(2), "the heading's page");
                Assert.That(heading.Text.Y, Is.EqualTo(18f).Within(0.5f), "the heading at the top of the page");
                Assert.That(row.Page, Is.EqualTo(2), "the first row's page");
            });
        }

        // The rectangle moves with the heading when nothing it holds is left on the first page,
        // rather than draw an empty box down past the bottom of the body there.
        [TestCase(9)]
        [TestCase(10)]
        public async Task A_body_rectangle_whose_items_all_moved_to_the_next_page_starts_there(int leadRows)
        {
            var pages = await Pages(InRectangle(false), leadRows);
            var heading = Find(pages, "HEADING");
            var boxes = pages.SelectMany(p => p.Cast<PageItem>().OfType<PageRectangle>()
                .Where(r => System.Math.Abs(r.W - 288f) < 1f).Select(r => (p.PageNumber, Box: r))).ToList();

            Assert.Multiple(() =>
            {
                Assert.That(boxes.Select(b => b.PageNumber), Is.EqualTo(new[] { heading.Page }), "the pages the rectangle is drawn on");
                var box = boxes.Single().Box;
                Assert.That(box.Y, Is.EqualTo(heading.Text.Y).Within(0.5f), "the rectangle's top, at its heading");
                Assert.That(box.SI.BStyleTop, Is.EqualTo(BorderStyleEnum.Solid), "the rectangle's top border");
                Assert.That(box.SI.BStyleBottom, Is.EqualTo(BorderStyleEnum.Solid), "the rectangle's bottom border");
            });
        }

        // A rectangle at the top of the body's first page holds a growing text box taller than the
        // page: moving it on would print it no higher, so it starts on the first page, as a text
        // box straight in the body does, and carries on onto the next.
        [Test]
        public async Task A_tall_textbox_in_a_rectangle_that_starts_the_page_is_not_moved_to_a_new_page()
        {
            string words = string.Join(" ", Enumerable.Range(0, 400).Select(i => "word" + i));
            string rdl = Head + $@"
    <Rectangle Name=""Box"">
      <Top>0in</Top><Left>0in</Left><Height>0.5in</Height><Width>4in</Width>
      <ReportItems>
        <Textbox Name=""Long""><Top>0in</Top><Left>0in</Left><Height>0.25in</Height><Width>4in</Width><CanGrow>true</CanGrow><Value>{words}</Value></Textbox>
      </ReportItems>
    </Rectangle>" + Tail;
            var pages = await Pages(rdl, 0, 0);
            var texts = pages.SelectMany(p => p.Cast<PageItem>().OfType<PageText>()
                .Where(t => t.Text != null && t.Text.Contains("word")).Select(t => (p.PageNumber, Text: t))).ToList();

            Assert.Multiple(() =>
            {
                Assert.That(texts.First().PageNumber, Is.EqualTo(1), "the text starts on the first page");
                Assert.That(texts.Select(t => t.PageNumber).Distinct().Count(), Is.GreaterThan(1), "the text carries on onto the next page");
                Assert.That(texts.All(t => t.Text.Y + t.Text.H <= BodyBottom + 0.5f), Is.True, "no part of the text runs under the footer");
            });
        }
    }
}
