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
    <Field Name=""Secret""><DataField>Secret</DataField></Field>
  </Fields></DataSet></DataSets>
  <ReportSections><ReportSection><Body><ReportItems>
    <Textbox Name=""A""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{value}</Value><MarkupType>HTML</MarkupType><Style /></TextRun></TextRuns></Paragraph></Paragraphs><Top>0cm</Top><Left>0cm</Left><Height>0.6cm</Height><Width>6cm</Width><Style /></Textbox>
  </ReportItems><Height>10cm</Height></Body><Width>18cm</Width>
  <Page><PageHeight>29.7cm</PageHeight><PageWidth>21cm</PageWidth><LeftMargin>1cm</LeftMargin><RightMargin>1cm</RightMargin><TopMargin>1cm</TopMargin><BottomMargin>1cm</BottomMargin></Page></ReportSection></ReportSections>
  <Language>en-US</Language>
</Report>";

        private static async Task<string[]> Runs(string value, string name = "a")
        {
            RdlEngineConfig.RdlEngineConfigInit();
            using var report = await new RDLParser(Rdl(value)) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            report.ErrorReset();
            var data = new DataTable();
            data.Columns.Add("Name", typeof(string));
            data.Columns.Add("Secret", typeof(string));
            data.Rows.Add(name, "SECRET");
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

        [Test]
        public void Sanitize_DropsStrayClosingTags()
        {
            Assert.That(FunctionHtmlEncode.Sanitize("x</div>y"), Is.EqualTo("xy"));
        }

        [Test]
        public void Sanitize_ClosesUnclosedInlineTags()
        {
            Assert.That(FunctionHtmlEncode.Sanitize("<b>text"), Is.EqualTo("<b>text</b>"));
        }

        [Test]
        public void Sanitize_ClosesOptionalParagraphEnds()
        {
            Assert.That(FunctionHtmlEncode.Sanitize("<p>One<p>Two"), Is.EqualTo("<p>One</p><p>Two</p>"));
        }

        [Test]
        public void Sanitize_DecodesAttributeEntitiesOnce()
        {
            string once = FunctionHtmlEncode.Sanitize("<a href=\"https://example.test/?a=1&amp;b=2\">x</a>");
            Assert.That(once, Is.EqualTo("<a href=\"https://example.test/?a=1&amp;b=2\">x</a>"));
            Assert.That(FunctionHtmlEncode.Sanitize(once), Is.EqualTo(once));
        }

        [Test]
        public void Sanitize_KeepsParagraphAlignment()
        {
            Assert.That(FunctionHtmlEncode.Sanitize("<p align=\"right\">x</p>"), Is.EqualTo("<p align=\"right\">x</p>"));
        }

        [Test]
        public void Sanitize_EscapesAnUnterminatedTagOnce()
        {
            Assert.That(FunctionHtmlEncode.Sanitize("<b<b"), Is.EqualTo("&lt;b&lt;b"));
        }

        [Test]
        public void Sanitize_EscapesALessThanThatCannotStartATag()
        {
            Assert.That(FunctionHtmlEncode.Sanitize("x<3 and y>z"), Is.EqualTo("x&lt;3 and y>z"));
        }

        [Test]
        public void Sanitize_KeepsUnderlineStrikeAndHeadings()
        {
            Assert.That(FunctionHtmlEncode.Sanitize("<u>U</u><s>S</s><h1>H</h1>"),
                Is.EqualTo("<u>U</u><s>S</s><h1>H</h1>"));
            Assert.That(FunctionHtmlEncode.Sanitize("<p>One<h1>H</h1>"),
                Is.EqualTo("<p>One</p><h1>H</h1>"));
        }

        [Test]
        public async Task HtmlMarkupSeq_KeepsInlineRunLineState()
        {
            var expr = new FunctionHtmlMarkup(new IExpr[]
            {
                new ConstantString("r"), new ConstantString("<b>Hello</b>"),
                new ConstantString("p"), new ConstantString(" world")
            });
            string html = await expr.EvaluateString(null, null);
            Assert.That(html, Is.EqualTo("<b>Hello</b> world"));
            Assert.That(html, Does.Not.Contain("&nbsp;"));
        }

        [Test]
        public async Task HtmlMarkupFieldContent_DoesNotEvaluateLegacyExpressions()
        {
            string[] runs = await Runs("=Fields!Name.Value", "<expr>=Fields!Secret.Value</expr>");
            Assert.That(string.Join(" ", runs), Does.Not.Contain("SECRET"));
            Assert.That(string.Join(" ", runs), Does.Contain("=Fields!Secret.Value"));
        }
    }
}
#endif
