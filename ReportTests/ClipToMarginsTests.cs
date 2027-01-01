using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Graphics.Operations;
using UglyToad.PdfPig.Graphics.Operations.ClippingPaths;
using UglyToad.PdfPig.Graphics.Operations.PathConstruction;
using UglyToad.PdfPig.Graphics.Operations.SpecialGraphicsState;

namespace ReportTests
{
    /// <summary>
    /// A report whose Custom asks for <c>&lt;ClipToMargins&gt;true&lt;/ClipToMargins&gt;</c> prints nothing
    /// in its PDF's margins: a rule wider than the page ends at the right margin. Without it the rule
    /// runs on to the edge of the paper, as before.
    /// </summary>
    [TestFixture]
    public class ClipToMarginsTests
    {
        [SetUp]
        public void SetUp() => RdlEngineConfig.RdlEngineConfigInit();

        // Margins of 36, 54, 18 and 72pt, left, right, top and bottom, on an 8.5 by 11in page, and
        // a rule and a fill 10in wide. A page break makes a second page of the second rule.
        private static string Rdl(string custom, string leftMargin = "36pt") => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  {custom}
  <PageWidth>612pt</PageWidth><PageHeight>792pt</PageHeight>
  <LeftMargin>{leftMargin}</LeftMargin><RightMargin>54pt</RightMargin><TopMargin>18pt</TopMargin><BottomMargin>72pt</BottomMargin>
  <Width>522pt</Width>
  <Body><Height>100pt</Height><ReportItems>
    <Rectangle Name=""First""><Top>0pt</Top><Left>0pt</Left><Width>720pt</Width><Height>40pt</Height>
      <Style><BackgroundColor>#C0C0C0</BackgroundColor></Style><PageBreakAtEnd>true</PageBreakAtEnd></Rectangle>
    <Line Name=""Rule""><Top>60pt</Top><Left>0pt</Left><Width>720pt</Width><Height>0pt</Height>
      <Style><BorderStyle><Default>Solid</Default></BorderStyle><BorderWidth><Default>1pt</Default></BorderWidth></Style></Line>
  </ReportItems></Body>
</Report>";

        // Of every path started on each page but the clips' own, the clips it is drawn in.
        private static async Task<List<List<AppendRectangle>>> ClipsAroundEachPath(string rdl)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(8));
            await report.RunGetData(null);
            var sg = new MemoryStreamGen(null, null, "pdf");
            await report.RunRender(sg, OutputPresentationType.PDF);
            using var pdf = PdfDocument.Open(((MemoryStream)sg.GetStream()).ToArray());

            var drawn = new List<List<AppendRectangle>>();
            foreach (var page in pdf.GetPages())
            {
                var clips = new List<AppendRectangle>();
                var saved = new Stack<List<AppendRectangle>>();
                AppendRectangle pending = null;
                foreach (IGraphicsStateOperation op in page.Operations)
                {
                    if (op is ModifyClippingByNonZeroWindingIntersect)
                    {
                        clips.Add(pending);
                        pending = null;
                        continue;
                    }
                    if (pending != null && op is not AppendRectangle)
                    {
                        drawn.Add(new List<AppendRectangle>(clips));
                        pending = null;
                    }
                    switch (op)
                    {
                        case Push: saved.Push(new List<AppendRectangle>(clips)); break;
                        case Pop: clips = saved.Pop(); break;
                        case AppendRectangle re: pending = re; break;
                        case BeginNewSubpath: drawn.Add(new List<AppendRectangle>(clips)); break;
                    }
                }
                Assert.That(saved, Is.Empty, "every saved state is restored");
            }
            return drawn;
        }

        [Test]
        public async Task EverythingOnEveryPage_IsCutAtTheMargins()
        {
            var drawn = await ClipsAroundEachPath(Rdl("<Custom><ClipToMargins>true</ClipToMargins></Custom>"));

            Assert.That(drawn, Has.Count.GreaterThanOrEqualTo(2), "the fill and the rule");
            foreach (var clips in drawn)
            {
                Assert.That(clips, Has.Count.EqualTo(1));
                Assert.That((double)clips[0].LowerLeftX, Is.EqualTo(36).Within(0.05));
                Assert.That((double)clips[0].LowerLeftY, Is.EqualTo(72).Within(0.05));
                Assert.That((double)clips[0].Width, Is.EqualTo(612 - 36 - 54).Within(0.05));
                Assert.That((double)clips[0].Height, Is.EqualTo(792 - 18 - 72).Within(0.05));
            }
        }

        [TestCase("<Custom><HorizontalPaging>false</HorizontalPaging></Custom>", "36pt", TestName = "WithoutClipToMargins_NothingIsCut")]
        [TestCase("<Custom><ClipToMargins>true</ClipToMargins></Custom>", "600pt", TestName = "MarginsThatLeaveNoPage_AreIgnored")]
        public async Task NothingIsCut(string custom, string leftMargin)
        {
            var drawn = await ClipsAroundEachPath(Rdl(custom, leftMargin));

            Assert.That(drawn, Is.Not.Empty);
            Assert.That(drawn.SelectMany(c => c), Is.Empty);
        }
    }
}
