using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A table row whose subreport runs on to a later page ends where the subreport ends on
    /// that page. The row added its whole designed height below the subreport's end there,
    /// as if it started on that page, and left a gap of that height above the row after it.
    /// </summary>
    [TestFixture]
    public class TableRowAfterSubreportPageTests
    {
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            _folder = Path.Combine(Path.GetTempPath(), $"rdl-row-after-subreport-page-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_folder);
            var lines = new StringBuilder("[");
            for (int i = 0; i < 50; i++)
                lines.Append(i == 0 ? "" : ",").Append($"{{\"Label\":\"L{i:D2}\"}}");
            lines.Append(']');
            File.WriteAllText(Path.Combine(_folder, "lines.json"), lines.ToString());
            File.WriteAllText(Path.Combine(_folder, "names.json"), "[{\"Name\":\"FIRST\"},{\"Name\":\"SECOND\"}]");
            File.WriteAllText(Path.Combine(_folder, "Lines.rdl"), $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>200pt</Width>
  <DataSources><DataSource Name=""Json""><ConnectionProperties><DataProvider>Json</DataProvider>
    <ConnectString>file={Path.Combine(_folder, "lines.json")}</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>Json</DataSourceName><CommandText>columns=Label</CommandText></Query>
    <Fields><Field Name=""Label""><DataField>Label</DataField></Field></Fields></DataSet></DataSets>
  <Body><Height>10pt</Height><ReportItems>
    <Table Name=""T"">
      <DataSetName>Data</DataSetName>
      <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>
      <Details><TableRows><TableRow><Height>10pt</Height><TableCells>
        <TableCell><ReportItems><Textbox Name=""L""><Value>=Fields!Label.Value</Value></Textbox></ReportItems></TableCell>
      </TableCells></TableRow></TableRows></Details>
    </Table>
  </ReportItems></Body>
</Report>");
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_folder, recursive: true); }
            catch (IOException) { }
        }

        // Records of one 60pt row: a name, and under it a subreport of fifty 10pt lines, too
        // many for a 400pt page.
        private string Rdl() => $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>200pt</Width>
  <PageHeight>400pt</PageHeight><PageWidth>300pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
  <DataSources><DataSource Name=""Json""><ConnectionProperties><DataProvider>Json</DataProvider>
    <ConnectString>file={Path.Combine(_folder, "names.json")}</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>Json</DataSourceName><CommandText>columns=Name</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field></Fields></DataSet></DataSets>
  <Body><Height>100pt</Height><ReportItems>
    <Table Name=""T"">
      <DataSetName>Data</DataSetName>
      <TableColumns><TableColumn><Width>200pt</Width></TableColumn></TableColumns>
      <Details><TableRows><TableRow><Height>60pt</Height><TableCells>
        <TableCell><ReportItems><Rectangle Name=""Band""><ReportItems>
          <Textbox Name=""D""><Top>0pt</Top><Left>0pt</Left><Width>50pt</Width><Height>10pt</Height><Value>=Fields!Name.Value</Value></Textbox>
          <Subreport Name=""Sub""><ReportName>Lines</ReportName>
            <Top>10pt</Top><Left>0pt</Left><Width>200pt</Width><Height>10pt</Height></Subreport>
        </ReportItems></Rectangle></ReportItems></TableCell>
      </TableCells></TableRow></TableRows></Details>
    </Table>
  </ReportItems></Body>
</Report>";

        private async Task<List<List<PageText>>> Printed(string rdl)
        {
            var report = await new RDLParser(rdl) { Folder = _folder }.Parse();
            report.Folder = _folder;
            await report.RunGetData(null);
            using var pages = await report.BuildPages();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4),
                report.ErrorItems == null ? "" : string.Join("; ", report.ErrorItems.Cast<object>()));
            return pages.Cast<Page>().Select(p => p.Cast<PageItem>().OfType<PageText>().ToList()).ToList();
        }

        [Test]
        public async Task TheRowAfterASubreportThatRanOnToTheNextPage_StartsWhereTheSubreportEnds()
        {
            var pages = await Printed(Rdl());
            int lastLinePage = pages.FindIndex(p => p.Any(t => t.Text == "L49"));
            Assert.That(lastLinePage, Is.GreaterThan(0), "the subreport runs on to a later page");
            var page = pages[lastLinePage];
            float lastLineBottom = page.First(t => t.Text == "L49").Y + 10;
            var second = page.FirstOrDefault(t => t.Text == "SECOND");

            Assert.That(second, Is.Not.Null, "the next record follows on the same page");
            Assert.That(second.Y, Is.EqualTo(lastLineBottom).Within(0.5f),
                "the row after started its whole height below the subreport's end");
        }
    }
}
