#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A run of html text is as wide as the font the PDF draws it in makes it. It was measured by the
    /// graphics library, which gives a glyph whole pixels on Linux and a family the machine lacks the
    /// system's own fallback font, while the PDF draws neither: lines broke early there, and a run
    /// was placed off the end of the one before it.
    /// </summary>
    [TestFixture]
    public class HtmlRunWidthTests
    {
        private static async Task<PageText[]> Runs(string family, string value)
        {
            RdlEngineConfig.RdlEngineConfigInit();
            using var report = await new RDLParser($@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>400pt</Width>
  <Body><Height>300pt</Height><ReportItems>
    <Textbox Name=""Rich"">
      <Top>0pt</Top><Left>0pt</Left><Width>390pt</Width><Height>50pt</Height>
      <Value>{System.Security.SecurityElement.Escape(value)}</Value>
      <Style><FontFamily>{family}</FontFamily><FontSize>8.95pt</FontSize><Format>html</Format></Style>
    </Textbox>
  </ReportItems></Body>
  <PageHeight>400pt</PageHeight><PageWidth>500pt</PageWidth>
</Report>") { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            var html = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await html.Build(pages.G);
            return html.Cast<PageItem>().OfType<PageText>().Skip(1).Where(t => t.Text.Trim().Length > 0).ToArray();
        }

        [TestCase("Arial")]
        [TestCase("No Such Family")]
        public async Task ARun_IsAsWideAsThePdfDrawsIt(string family)
        {
            const string plain = "garden willow old their before ", bold = "down to a foxes";
            var runs = await Runs(family, $"{plain}<b>{bold}</b>");
            var font = RenderPdf_Raw.DrawnFont(family, false, false);
            var boldFont = RenderPdf_Raw.DrawnFont(family, true, false);
            Assume.That(font, Is.Not.Null, "no font to draw it in");

            Assert.That(runs.Select(r => r.Text), Is.EqualTo(new[] { plain, bold }));
            Assert.Multiple(() =>
            {
                Assert.That(runs[0].W, Is.EqualTo(font.GetWidthPoint(plain, 8.95f)).Within(0.01));
                Assert.That(runs[1].W, Is.EqualTo(boldFont.GetWidthPoint(bold, 8.95f)).Within(0.01));
                Assert.That(runs[1].X - runs[0].X, Is.EqualTo(runs[0].W).Within(0.02), "it starts where the one before ends");
            });
        }
    }
}
#endif
