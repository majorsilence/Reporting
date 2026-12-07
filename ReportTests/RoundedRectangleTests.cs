using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using ReportTests.Utils;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Graphics.Operations.PathConstruction;

namespace ReportTests
{
    // A Rectangle whose Style has a CornerRadius is drawn with rounded corners: one size for a
    // circular corner, two for the radius along the top and bottom edges and then along the sides.
    [TestFixture]
    public class RoundedRectangleTests
    {
        [SetUp]
        public void Prepare() => RdlEngineConfig.RdlEngineConfigInit();

        // The rectangle is 244pt by 34pt with its top left corner at (108, 108) from the page's top left.
        private static async Task<List<AppendDualControlPointBezierCurve>> Curves(string name, string styleXml)
        {
            var outputFolder = GeneralUtils.OutputTestsFolder();
            Directory.CreateDirectory(outputFolder.LocalPath);

            string rdlPath = Path.Combine(outputFolder.LocalPath, name + ".rdl");
            File.WriteAllText(rdlPath, $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <PageWidth>8.5in</PageWidth><PageHeight>11in</PageHeight>
  <LeftMargin>0.5in</LeftMargin><RightMargin>0.5in</RightMargin>
  <TopMargin>0.5in</TopMargin><BottomMargin>0.5in</BottomMargin>
  <Width>7.5in</Width>
  <Body><Height>3in</Height><ReportItems>
    <Rectangle Name=""R"">
      <Top>72pt</Top><Left>72pt</Left><Width>244pt</Width><Height>34pt</Height>
      <Style>{styleXml}</Style>
    </Rectangle>
  </ReportItems></Body>
</Report>");

            Report report = await RdlUtils.GetReport(new Uri(rdlPath));
            report.Folder = outputFolder.LocalPath;
            await report.RunGetData(null);

            string output = Path.Combine(outputFolder.LocalPath, name + ".pdf");
            using (var sg = new OneFileStreamGen(output, true))
            {
                await report.RunRender(sg, OutputPresentationType.PDF);
            }

            using var pdf = PdfDocument.Open(output);
            return pdf.GetPages().Single().Operations.OfType<AppendDualControlPointBezierCurve>().ToList();
        }

        private const string Frame = "<BorderStyle><Default>Solid</Default></BorderStyle><BorderWidth><Default>2pt</Default></BorderWidth>";

        private static double[] Xs(List<AppendDualControlPointBezierCurve> curves) =>
            curves.Select(c => Math.Round((double)c.X3, 1)).OrderBy(v => v).ToArray();

        private static double[] Ys(List<AppendDualControlPointBezierCurve> curves) =>
            curves.Select(c => Math.Round(792 - (double)c.Y3, 1)).OrderBy(v => v).ToArray();

        [Test]
        public async Task CornerRadius_OfTwoSizes_RoundsEachCornerAsAQuarterEllipse()
        {
            var curves = await Curves("RoundedRectangle_ellipse", Frame + "<CornerRadius>12.5pt 5pt</CornerRadius>");
            Assert.That(curves, Has.Count.EqualTo(4));
            Assert.That(Xs(curves), Is.EqualTo(new[] { 108.0, 120.5, 339.5, 352.0 }));
            Assert.That(Ys(curves), Is.EqualTo(new[] { 108.0, 113.0, 137.0, 142.0 }));
        }

        [Test]
        public async Task CornerRadius_OfOneSize_RoundsEachCornerAsAQuarterCircle()
        {
            var curves = await Curves("RoundedRectangle_circle",
                "<BackgroundColor>Silver</BackgroundColor><CornerRadius>9pt</CornerRadius>");
            Assert.That(curves, Has.Count.EqualTo(4));
            Assert.That(Xs(curves), Is.EqualTo(new[] { 108.0, 117.0, 343.0, 352.0 }));
            Assert.That(Ys(curves), Is.EqualTo(new[] { 108.0, 117.0, 133.0, 142.0 }));
        }

        [Test]
        public async Task NoCornerRadius_DrawsSquareCorners()
        {
            Assert.That(await Curves("RoundedRectangle_square", Frame), Is.Empty);
        }

        // A rectangle with an edge left open has no closed outline to round.
        [Test]
        public async Task CornerRadius_WithAnOpenEdge_DrawsSquareCorners()
        {
            var curves = await Curves("RoundedRectangle_open",
                "<BorderStyle><Default>Solid</Default><Top>None</Top></BorderStyle><CornerRadius>9pt</CornerRadius>");
            Assert.That(curves, Is.Empty);
        }
    }
}
