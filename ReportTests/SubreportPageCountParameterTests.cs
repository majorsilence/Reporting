using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A subreport that is passed the report's page count prints it. Its parameters are worked out
    /// while the pages are laid out, when the count still reads 1, so a "Page N of M" text built
    /// from them printed "Page 2 of 1".
    /// </summary>
    [TestFixture]
    public class SubreportPageCountParameterTests
    {
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            _folder = Path.Combine(Path.GetTempPath(), $"rdl-subreport-page-count-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_folder);
            File.WriteAllText(Path.Combine(_folder, "names.json"), Json("Name", "A", "B", "C"));
            File.WriteAllText(Path.Combine(_folder, "one.json"), Json("Line", "line"));
            File.WriteAllText(Path.Combine(_folder, "lines.json"),
                Json("Line", Enumerable.Range(1, 12).Select(i => $"line {i}").ToArray()));
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_folder, recursive: true); }
            catch (IOException) { }
        }

        private static string Json(string column, params string[] values) =>
            "[" + string.Join(",", values.Select(v => $"{{\"{column}\":\"{v}\"}}")) + "]";

        private string Data(string file, string column, string calculated = "") => $@"
  <DataSources><DataSource Name=""Json""><ConnectionProperties><DataProvider>Json</DataProvider>
    <ConnectString>file={Path.Combine(_folder, file)}</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>Json</DataSourceName><CommandText>columns={column}</CommandText></Query>
    <Fields><Field Name=""{column}""><DataField>{column}</DataField></Field>{calculated}</Fields></DataSet></DataSets>";

        private static string Calculated(string name, string value) =>
            $"<Field Name=\"{name}\"><Value>{value}</Value></Field>";

        private static string Box(string name, string value, string more = "") =>
            $"<Textbox Name=\"{name}\"><Value>{value}</Value>{more}</Textbox>";

        private static string Row(string items) =>
            $"<TableRow><Height>20pt</Height><TableCells><TableCell><ReportItems>{items}</ReportItems></TableCell></TableCells></TableRow>";

        private static string SubreportItem(string report, params (string Name, string Value)[] parameters) =>
            $"<Subreport Name=\"Run{report}\"><ReportName>{report}</ReportName><Parameters>" +
            string.Concat(parameters.Select(p => $"<Parameter Name=\"{p.Name}\"><Value>{p.Value}</Value></Parameter>")) +
            "</Parameters></Subreport>";

        // A subreport "Sub" with a table: a heading repeated on every page, and a row for each line.
        private void Sub(string heading, string calculated = "", string file = "one.json", string name = "Sub", string details = null) =>
            File.WriteAllText(Path.Combine(_folder, name + ".rdl"), $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>300pt</Width>
  {Data(file, "Line", calculated)}
  <ReportParameters>{string.Concat(new[] { ("Page", "Float"), ("Pages", "Float"), ("Title", "String") }.Select(p =>
      $"<ReportParameter Name=\"{p.Item1}\"><DataType>{p.Item2}</DataType><Nullable>true</Nullable><AllowBlank>true</AllowBlank></ReportParameter>"))}</ReportParameters>
  <Body><Height>20pt</Height><ReportItems>
    <Table Name=""T{name}""><DataSetName>Data</DataSetName>
      <TableColumns><TableColumn><Width>300pt</Width></TableColumn></TableColumns>
      <Header><TableRows>{Row(heading)}</TableRows><RepeatOnNewPage>true</RepeatOnNewPage></Header>
      <Details><TableRows>{Row(details ?? Box("Line" + name, "=Fields!Line.Value"))}</TableRows></Details>
    </Table>
  </ReportItems></Body>
</Report>");

        // Pages of 200pt, one for each of the names A, B and C, each with the subreport.
        private async Task<Pages> Run(string subreport, string calculated = "")
        {
            string rdl = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>300pt</Width>
  {Data("names.json", "Name", calculated)}
  <Body><Height>20pt</Height><ReportItems>
    <Table Name=""T""><DataSetName>Data</DataSetName>
      <TableColumns><TableColumn><Width>300pt</Width></TableColumn></TableColumns>
      <TableGroups><TableGroup>
        <Grouping Name=""G""><GroupExpressions><GroupExpression>=Fields!Name.Value</GroupExpression></GroupExpressions><PageBreakAtEnd>true</PageBreakAtEnd></Grouping>
        <Header><TableRows>{Row(subreport)}</TableRows></Header>
      </TableGroup></TableGroups>
    </Table>
  </ReportItems></Body>
  <PageHeight>200pt</PageHeight><PageWidth>400pt</PageWidth>
  <TopMargin>10pt</TopMargin><BottomMargin>10pt</BottomMargin>
</Report>";
            using var report = await new RDLParser(rdl) { Folder = _folder }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                report.ErrorItems == null ? "" : string.Join("\n", report.ErrorItems.Cast<object>()));
            await report.RunGetData(null);
            return await report.BuildPages();
        }

        private static string[] Texts(Pages pages, string holding) =>
            pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>().OfType<PageText>()
                .Where(t => t.Text != null && t.Text.Contains(holding)).Select(t => $"{p.PageNumber}: {t.Text}")).ToArray();

        private static readonly (string, string)[] PageAndCount =
            { ("Page", "=Globals!PageNumber"), ("Pages", "=Globals!TotalPages") };

        [Test]
        public async Task ParametersReadDirectly_PrintThePageCount()
        {
            Sub(Box("Head", @"=""Page "" &amp; Parameters!Page.Value &amp; "" of "" &amp; Parameters!Pages.Value"));

            var pages = await Run(SubreportItem("Sub", PageAndCount));

            Assert.That(Texts(pages, " of "), Is.EqualTo(new[] { "1: Page 1 of 3", "2: Page 2 of 3", "3: Page 3 of 3" }));
        }

        // The report passes calculated fields that read the page and the count, and the subreport
        // shows a calculated field of its own that reads another made from the parameters.
        [Test]
        public async Task ParametersReadThroughCalculatedFields_PrintThePageCount()
        {
            Sub(Box("Head", "=Fields!Shown.Value"),
                Calculated("Shown", "=Fields!NofM.Value &amp; \".\"") +
                Calculated("NofM", @"=""Page "" &amp; Parameters!Page.Value &amp; "" of "" &amp; Parameters!Pages.Value"));

            var pages = await Run(
                SubreportItem("Sub", ("Page", "=Fields!PageNo.Value"), ("Pages", "=Fields!PageCount.Value")),
                Calculated("PageNo", "=Globals!PageNumber") + Calculated("PageCount", "=Globals!TotalPages"));

            Assert.That(Texts(pages, " of "), Is.EqualTo(new[] { "1: Page 1 of 3.", "2: Page 2 of 3.", "3: Page 3 of 3." }));
        }

        // The subreport's other parameters are those of its own run, not of its last one.
        [Test]
        public async Task TheOtherParametersStayThoseOfTheRow()
        {
            Sub(Box("Head", @"=Parameters!Title.Value &amp; "" of "" &amp; (Parameters!Pages.Value * 10)"));

            var pages = await Run(SubreportItem("Sub", ("Pages", "=Globals!TotalPages"), ("Title", "=Fields!Name.Value")));

            Assert.That(Texts(pages, " of "), Is.EqualTo(new[] { "1: A of 30", "2: B of 30", "3: C of 30" }));
        }

        // Twelve lines take two pages: Crystal Reports prints the number of each page the
        // subreport is on, not of the one it started on, and the count of the whole report.
        [Test]
        public async Task ASubreportOfSeveralPages_PrintsTheNumberOfEachPage()
        {
            Sub(Box("Head", "=Parameters!Title.Value"), file: "lines.json");

            var pages = await Run(SubreportItem("Sub",
                ("Title", @"=""Page "" &amp; Globals!PageNumber &amp; "" of "" &amp; Globals!TotalPages")));

            Assert.That(Texts(pages, " of "), Is.EqualTo(new[]
            {
                "1: Page 1 of 6", "2: Page 2 of 6", "3: Page 3 of 6", "4: Page 4 of 6", "5: Page 5 of 6", "6: Page 6 of 6",
            }));
        }

        // The page number passed by itself, without the count, is each page's own too.
        [Test]
        public async Task ThePageNumberByItself_IsThatOfEachPage()
        {
            Sub(Box("Head", "=Fields!Shown.Value"), Calculated("Shown", @"=Parameters!Title.Value &amp; "" on page "" &amp; Parameters!Page.Value"),
                file: "lines.json");

            var pages = await Run(
                SubreportItem("Sub", ("Page", "=Fields!PageNo.Value"), ("Title", "=Fields!Name.Value")),
                Calculated("PageNo", "=Globals!PageNumber"));

            Assert.That(Texts(pages, " on page "), Is.EqualTo(new[]
            {
                "1: A on page 1", "2: A on page 2", "3: B on page 3", "4: B on page 4", "5: C on page 5", "6: C on page 6",
            }));
        }

        // Passed on to a subreport of the subreport.
        [Test]
        public async Task ASubreportOfTheSubreport_PrintsTheCountPassedOn()
        {
            Sub(Box("InnerHead", @"=Parameters!Title.Value &amp; "" of "" &amp; Parameters!Pages.Value"), name: "Inner");
            Sub(Box("Head", "=Parameters!Title.Value"),
                details: SubreportItem("Inner", ("Pages", "=Parameters!Pages.Value"), ("Title", "=Parameters!Title.Value")));

            var pages = await Run(SubreportItem("Sub", ("Pages", "=Globals!TotalPages"), ("Title", "=Fields!Name.Value")));

            Assert.That(Texts(pages, " of "), Is.EqualTo(new[] { "1: A of 3", "2: B of 3", "3: C of 3" }));
        }

        // A box that may grow was measured with a count of 1 and keeps that height, as such a box
        // in the report's own body does: a longer number never moves what is laid out below it.
        [Test]
        public async Task ABoxThatMayGrow_KeepsTheHeightItWasLaidOutWith()
        {
            string head = Box("Head", @"=""of "" &amp; (Parameters!Pages.Value * 1000000)", "<CanGrow>true</CanGrow>");
            Sub(head);
            var passed = await Run(SubreportItem("Sub", ("Pages", "=Globals!TotalPages")));
            Sub(head);
            var one = await Run(SubreportItem("Sub", ("Pages", "=1")));

            Assert.That(Texts(passed, "of "), Is.EqualTo(new[] { "1: of 3000000", "2: of 3000000", "3: of 3000000" }));
            float[] Heights(Pages pages) => pages.Cast<Page>()
                .SelectMany(p => p.Cast<PageItem>().OfType<PageText>().Select(t => t.H)).ToArray();
            Assert.That(Heights(passed), Is.EqualTo(Heights(one)));
        }

        // Lines broken by the report's own widths are broken so again with the count in them.
        [Test]
        public async Task ABoxThatDoesNotWrap_PrintsTheCountOnItsLine()
        {
            Sub(Box("Head", @"=""Page "" &amp; Parameters!Page.Value &amp; "" of "" &amp; Parameters!Pages.Value",
                "<CanGrow>false</CanGrow><Custom><NoWrap>true</NoWrap></Custom>"));

            var pages = await Run(SubreportItem("Sub", PageAndCount));

            var heads = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>().OfType<PageText>())
                .Where(t => t.Text.Contains(" of ")).ToArray();
            Assert.That(heads.Select(t => t.Text), Is.EqualTo(new[] { "Page 1 of 3", "Page 2 of 3", "Page 3 of 3" }));
            Assert.That(heads.Select(t => t.NoWrap), Is.All.True);
        }
    }
}
