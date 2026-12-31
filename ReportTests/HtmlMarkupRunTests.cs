#if NET8_0_OR_GREATER
using System;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A TextRun marked MarkupType HTML is rendered as HTML markup rather than printed
    /// literally with its tags.
    /// </summary>
    [TestFixture]
    public class HtmlMarkupRunTests
    {
        private static string Rdl(string value) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2010/01/reportdefinition"">
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>DS1</DataSourceName><CommandText>/* Local Query */</CommandText></Query><Fields>
    <Field Name=""Name""><DataField>Name</DataField></Field>
  </Fields></DataSet></DataSets>
  <ReportSections><ReportSection><Body><ReportItems>
    <Textbox Name=""A""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{value}</Value><MarkupType>HTML</MarkupType><Style /></TextRun></TextRuns></Paragraph></Paragraphs><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>6cm</Width><Style /></Textbox>
  </ReportItems><Height>10cm</Height></Body><Width>18cm</Width>
  <Page><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth><LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin><TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin></Page></ReportSection></ReportSections>
  <Language>en-US</Language>
</Report>";

        private static async Task<string[]> Runs(string value)
        {
            RdlEngineConfig.RdlEngineConfigInit();
            using var report = await new RDLParser(Rdl(value)) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            report.ErrorReset();
            var data = new DataTable();
            data.Columns.Add("Name", typeof(string));
            data.Rows.Add("a");
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            return html.Cast<PageItem>().OfType<PageText>().Skip(1)
                .Where(t => t.Text.Trim().Length > 0).Select(t => t.Text.Trim()).ToArray();
        }

        [Test]
        public async Task AnHtmlTextRun_IsNotPrintedAsMarkup()
        {
            Assert.That(await Runs("&lt;font size='4'&gt;123456&lt;/font&gt; &lt;b&gt;bold&lt;/b&gt;"),
                Is.EqualTo(new[] { "123456", "bold" }));
        }

        [Test]
        public async Task AnHtmlMarkupRun_DoesNotFetchImages()
        {
            string image = Path.Combine(Path.GetTempPath(), "reporttests-" + Guid.NewGuid().ToString("N") + ".png");
            // A 1x1 transparent PNG.
            File.WriteAllBytes(image, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M/wHwAF/gL+X1I7AAAAAElFTkSuQmCC"));
            try
            {
                RdlEngineConfig.RdlEngineConfigInit();
                string src = new Uri(image).AbsoluteUri;
                using var report = await new RDLParser(Rdl(System.Security.SecurityElement.Escape($"<img src=\"{src}\">Text"))) { SkipDatabaseSchemaValidation = true }.Parse();
                var data = new DataTable();
                data.Columns.Add("Name", typeof(string));
                data.Rows.Add("a");
                await report.DataSets["Data"].SetData(data);
                await report.RunGetData(null);
                var pages = await report.BuildPages();
                var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
                await html.Build(pages.G);

                Assert.That(html.Cast<PageItem>().OfType<PageImage>().Count(), Is.EqualTo(0));
                Assert.That(html.Cast<PageItem>().OfType<PageText>().Any(t => t.Text.Contains("Text")), Is.True);
            }
            finally
            {
                File.Delete(image);
            }
        }

        [Test]
        public async Task AStrayLessThanInHtmlText_StillPrints()
        {
            Assert.That(await Runs("5 &lt; 6"), Is.EqualTo(new[] { "5 < 6" }));
        }
    }
}
#endif
