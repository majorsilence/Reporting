#if NET8_0_OR_GREATER
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using ReportTests.Utils;
using UglyToad.PdfPig;

namespace ReportTests
{
    /// <summary>
    /// Rich (html) text in a textbox that may not grow and carries
    /// &lt;Custom&gt;&lt;NoWrap&gt;true&lt;/NoWrap&gt;&lt;/Custom&gt; is set on one line and cut at the
    /// box's sides, as plain text there is. It was wrapped, and the words past the first line lost.
    /// </summary>
    [TestFixture]
    public class HtmlNoWrapTests
    {
        private const float Left = 72, Width = 100;

        [SetUp]
        public void Prepare() => RdlEngineConfig.RdlEngineConfigInit();

        private static async Task<Report> Parsed(string html, string align = "Left", bool noWrap = true, bool canGrow = false, float width = Width)
        {
            var report = await new RDLParser($@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <PageWidth>500pt</PageWidth><PageHeight>400pt</PageHeight><Width>500pt</Width>
  <Body><Height>300pt</Height><ReportItems>
    <Textbox Name=""Rich"">
      <Top>10pt</Top><Left>{Left}pt</Left><Width>{width}pt</Width><Height>12pt</Height>
      <Value>{System.Security.SecurityElement.Escape(html)}</Value>
      <CanGrow>{(canGrow ? "true" : "false")}</CanGrow>
      {(noWrap ? "<Custom><NoWrap>true</NoWrap></Custom>" : "")}
      <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize><Format>html</Format><TextAlign>{align}</TextAlign>
        <PaddingLeft>0pt</PaddingLeft><PaddingRight>0pt</PaddingRight><PaddingTop>0pt</PaddingTop><PaddingBottom>0pt</PaddingBottom>
      </Style>
    </Textbox>
  </ReportItems></Body>
</Report>") { SkipDatabaseSchemaValidation = true }.Parse();
            await report.RunGetData(null);
            return report;
        }

        // The runs drawn, after the box's own background item.
        private static async Task<PageText[]> Runs(string html, string align = "Left", bool noWrap = true, bool canGrow = false, float width = Width)
        {
            using var report = await Parsed(html, align, noWrap, canGrow, width);
            var pages = await report.BuildPages();
            var box = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageTextHtml>().Single();
            await box.Build(pages.G);
            return box.Cast<PageItem>().OfType<PageText>().Skip(1).Where(t => t.Text.Trim().Length > 0).ToArray();
        }

        private static string Text(PageText[] runs) => string.Concat(runs.Select(r => r.Text));

        private const string Long = "<b>Alpha Bravo</b> Charlie Delta Echo Foxtrot";

        [Test]
        public async Task ALineTooWide_StaysOnOneLineAndIsCutAtTheRight()
        {
            var runs = await Runs(Long);

            Assert.Multiple(() =>
            {
                Assert.That(Text(runs), Is.EqualTo("Alpha Bravo Charlie Delta Echo Foxtrot"));
                Assert.That(runs[0].X, Is.EqualTo(Left).Within(0.01f));
                Assert.That(runs[0].ClipSides, Is.False, "the bold words fit");
                Assert.That(runs[^1].ClipSides && runs[^1].NoWrap && !runs[^1].NoClip, Is.True);
                Assert.That(runs[^1].X + runs[^1].W, Is.EqualTo(Left + Width).Within(0.01f));
                Assert.That(runs[^1].SI.TextAlign, Is.EqualTo(TextAlignEnum.Left));
            });
        }

        [Test]
        public async Task RightAligned_IsCutAtTheLeft()
        {
            var runs = await Runs("Alpha Bravo Charlie Delta <b>Echo</b> ", "Right");

            Assert.Multiple(() =>
            {
                Assert.That(runs[0].X, Is.EqualTo(Left).Within(0.01f));
                Assert.That(runs[0].ClipSides, Is.True);
                Assert.That(runs[0].SI.TextAlign, Is.EqualTo(TextAlignEnum.Right));
                Assert.That(runs[^1].Text, Is.EqualTo("Echo"));
                Assert.That(runs[^1].X + runs[^1].W, Is.EqualTo(Left + Width).Within(0.5f));
                // the space before the bold word is not drawn, and keeps its room
                Assert.That(runs[0].Text, Does.EndWith("Delta"));
                Assert.That(runs[^1].X - (runs[0].X + runs[0].W), Is.EqualTo(2.8f).Within(0.5f));
            });
        }

        // One run past both sides is drawn as two, each cut at one.
        [Test]
        public async Task Centred_IsCutAtBothSides()
        {
            var runs = await Runs("Alpha Bravo Charlie Delta Echo Foxtrot Golf", "Center");

            Assert.Multiple(() =>
            {
                Assert.That(runs.Select(r => r.ClipSides), Is.EqualTo(new[] { true, true }));
                Assert.That(runs[0].X, Is.EqualTo(Left).Within(0.01f));
                Assert.That(runs[1].X, Is.EqualTo(runs[0].X + runs[0].W).Within(0.5f));
                Assert.That(runs[1].X + runs[1].W, Is.EqualTo(Left + Width).Within(0.01f));
            });
        }

        [Test]
        public async Task ARunPastTheSide_IsLeftOut()
        {
            var runs = await Runs("Alpha Bravo Charlie Delta Echo Foxtrot <b>Golf</b>");

            Assert.That(Text(runs), Does.Not.Contain("Golf"));
        }

        [Test]
        public async Task ALineThatFits_IsDrawnAsItWas()
        {
            var runs = await Runs(Long, width: 300);
            var wrapped = await Runs(Long, width: 300, noWrap: false);

            Assert.That(runs.Select(r => (r.Text, r.X, r.Y, r.W, r.NoClip)), Is.EqualTo(wrapped.Select(r => (r.Text, r.X, r.Y, r.W, r.NoClip))));
        }

        // Its own line breaks still end a line, and a box one line tall shows the first.
        [Test]
        public async Task ALineBreak_LeavesTheFirstLine() =>
            Assert.That(Text(await Runs("<b>Alpha</b> Bravo<br/>Charlie")).Trim(), Is.EqualTo("Alpha Bravo"));

        // A smaller run starts lower on the line, and reached the box's foot: it was taken for a
        // line that did not fit.
        [TestCase(true)]
        [TestCase(false)]
        public async Task ASmallerRunOnTheFirstLine_IsKept(bool noWrap)
        {
            var runs = await Runs("<span style=\"font-size:16pt\">Big</span> <span style=\"font-size:8pt\">small</span>", noWrap: noWrap);

            Assert.Multiple(() =>
            {
                Assert.That(Text(runs), Does.Contain("Big").And.Contain("small"));
                Assert.That(runs[^1].Y, Is.GreaterThan(runs[0].Y));
            });
        }

        [Test]
        public async Task WithoutNoWrap_OrInABoxThatMayGrow_ItStillWraps()
        {
            var off = await Runs(Long, noWrap: false);
            var grows = await Runs(Long, canGrow: true);

            Assert.Multiple(() =>
            {
                Assert.That(Text(off), Does.Not.Contain("Echo"));
                Assert.That(grows.Select(r => r.Y).Distinct().Count(), Is.GreaterThan(1));
            });
        }

        [Test]
        public async Task ThePdf_DrawsOneLineFromTheBoxsEdge()
        {
            using var report = await Parsed(Long);
            string path = Path.Combine(GeneralUtils.OutputTestsFolder().LocalPath, "HtmlNoWrap.pdf");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var sg = new OneFileStreamGen(path, true))
                await report.RunRender(sg, OutputPresentationType.PDF);

            using var pdf = PdfDocument.Open(path);
            var letters = pdf.GetPages().Single().Letters.Where(l => char.IsLetter(l.Value[0])).ToList();
            Assert.Multiple(() =>
            {
                Assert.That(string.Concat(letters.Select(l => l.Value)), Is.EqualTo("AlphaBravoCharlieDeltaEchoFoxtrot"));
                Assert.That(letters.Select(l => System.Math.Round(l.StartBaseLine.Y, 1)).Distinct().Count(), Is.EqualTo(1));
                Assert.That(letters[0].StartBaseLine.X, Is.EqualTo(Left).Within(0.5));
                Assert.That(letters.Zip(letters.Skip(1)).All(p => p.Second.StartBaseLine.X > p.First.StartBaseLine.X), Is.True);
            });
        }
    }
}
#endif
