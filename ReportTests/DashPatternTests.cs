using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Pdf;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using ReportTests.Utils;
using UglyToad.PdfPig.Graphics.Operations;
using UglyToad.PdfPig.Graphics.Operations.PathConstruction;
using UglyToad.PdfPig.Graphics.Operations.General;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;

namespace ReportTests
{
    // <Custom><DashPattern>12 4</DashPattern></Custom> on a Report sets the lengths its PDF draws
    // Dashed lines with. Crystal Reports draws a border's dashes 12pt long with 4pt between them, a
    // hairline's 11 and 5, and counts a bottom border's from its right end.
    [TestFixture]
    public class DashPatternTests
    {
        [SetUp]
        public void Prepare() => RdlEngineConfig.RdlEngineConfigInit();

        private const string Crystal = "<DashPattern>12 4</DashPattern><HairlineDashPattern>11 5</HairlineDashPattern>";

        // Each dashed or dotted line of the page: its pattern, and where it starts and ends.
        private static async Task<List<(string Dash, double X1, double Y1, double X2, double Y2)>> Lines(string name, string custom, string items,
            PageItem extra = null)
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
  <Custom>{custom}</Custom>
  <Body><Height>3in</Height><ReportItems>{items}</ReportItems></Body>
</Report>");

            Report report = await RdlUtils.GetReport(new Uri(rdlPath));
            report.Folder = outputFolder.LocalPath;
            await report.RunGetData(null);
            string output = Path.Combine(outputFolder.LocalPath, name + ".pdf");
            using (var sg = new OneFileStreamGen(output, true))
            {
                Pages pages = await report.BuildPages();
                if (extra != null) pages[0].AddObject(extra);
                await report.RunRenderPdf(sg, pages);
            }

            using var pdf = PdfPigDocument.Open(output);
            var lines = new List<(string, double, double, double, double)>();
            string dash = "";
            BeginNewSubpath from = null;
            foreach (IGraphicsStateOperation op in pdf.GetPages().Single().Operations)
            {
                if (op is SetLineDashPattern d) dash = string.Join(" ", d.Pattern.Array);
                else if (op is BeginNewSubpath m) from = m;
                else if (op is AppendStraightLineSegment l && dash != "")
                    lines.Add((dash, Math.Round((double)from.X, 1), Math.Round(792 - (double)from.Y, 1),
                        Math.Round((double)l.X, 1), Math.Round(792 - (double)l.Y, 1)));
                else if (op is AppendDualControlPointBezierCurve c && dash != "")
                    lines.Add((dash, Math.Round((double)from.X, 1), Math.Round(792 - (double)from.Y, 1),
                        Math.Round((double)c.X3, 1), Math.Round(792 - (double)c.Y3, 1)));
            }
            return lines;
        }

        private static string Line(string width, string style = "Dashed") => $@"
    <Line Name=""L""><Top>72pt</Top><Left>72pt</Left><Width>300pt</Width><Height>0pt</Height>
      <Style><BorderStyle><Default>{style}</Default></BorderStyle><BorderWidth><Default>{width}</Default></BorderWidth></Style></Line>";

        private const string Box = @"
    <Rectangle Name=""R""><Top>72pt</Top><Left>72pt</Left><Width>300pt</Width><Height>34pt</Height>
      <Style><BorderStyle><Default>Dashed</Default></BorderStyle><BorderWidth><Default>1pt</Default></BorderWidth></Style></Rectangle>";

        [TestCase("1pt", "12 4")]
        [TestCase("0.25pt", "11 5")]
        public async Task ALine_TakesTheReportsDashes(string width, string dash)
        {
            var line = (await Lines("DashPattern_line_" + dash.Replace(' ', '_'), Crystal, Line(width))).Single();
            Assert.That(line, Is.EqualTo((dash, 108.0, 108.0, 408.0, 108.0)));
        }

        [Test]
        public async Task AHairline_TakesTheOneDashPatternGiven()
        {
            var line = (await Lines("DashPattern_one", "<DashPattern>12 4</DashPattern>", Line("0.25pt"))).Single();
            Assert.That(line.Dash, Is.EqualTo("12 4"));
        }

        // The box is 300pt by 34pt at (108, 108), each edge half its width longer at both ends.
        [Test]
        public async Task ABoxsBottomEdge_StartsItsDashesAtTheRight()
        {
            Assert.That(await Lines("DashPattern_box", Crystal, Box), Is.EquivalentTo(new[]
            {
                ("12 4", 107.5, 108.0, 408.5, 108.0),
                ("12 4", 408.0, 107.5, 408.0, 142.5),
                ("12 4", 108.0, 107.5, 108.0, 142.5),
                ("12 4", 408.5, 142.0, 107.5, 142.0),
            }));
        }

        [TestCase("")]
        [TestCase("<DashPattern>long</DashPattern>")]
        [TestCase("<DashPattern>12 0</DashPattern>")]
        [TestCase("<DashPattern>0.0001 0.0001</DashPattern>")]     // a PDF writes three decimals
        [TestCase("<DashPattern>Infinity 4</DashPattern>")]
        public async Task WithoutADashPattern_TheDashesAreAsBefore(string custom)
        {
            var lines = await Lines("DashPattern_none", custom, Box);
            Assert.That(lines.Select(l => l.Dash), Is.EqualTo(new[] { "6 3", "6 3", "6 3", "6 3" }));
            Assert.That(lines.All(l => l.X1 <= l.X2 && l.Y1 <= l.Y2), "every edge starts at its left or top end");
        }

        [Test]
        public async Task ADottedLine_KeepsItsDots()
        {
            Assert.That((await Lines("DashPattern_dotted", Crystal, Line("1pt", "Dotted"))).Single().Dash, Is.EqualTo("1 3"));
        }

        [Test]
        public async Task ACurve_TakesTheReportsDashes()
        {
            var curve = new PageCurve
            {
                Points = new[] { new PointF(100, 100), new PointF(200, 150), new PointF(300, 100) },
                SI = new StyleInfo { BStyleTop = BorderStyleEnum.Dashed, BColorTop = Color.Black },
            };
            var lines = await Lines("DashPattern_curve", Crystal, Line("1pt", "Solid"), curve);
            Assert.That(lines, Is.Not.Empty);
            Assert.That(lines.Select(l => l.Dash), Is.All.EqualTo("12 4"));
        }

        [Test]
        public async Task ARoundedRectangle_TakesTheReportsDashes()
        {
            var lines = await Lines("DashPattern_rounded", Crystal,
                Box.Replace("</BorderWidth>", "</BorderWidth><CornerRadius>9pt</CornerRadius>"));
            Assert.That(lines, Is.Not.Empty);
            Assert.That(lines.Select(l => l.Dash), Is.All.EqualTo("12 4"));
        }

        [TestCase(0f, 4f)]
        [TestCase(12f, 0.0001f)]
        [TestCase(-12f, 4f)]
        [TestCase(float.NaN, 4f)]
        [TestCase(12f, float.PositiveInfinity)]
        public void AStyle_RefusesLengthsAPdfCannotHold(float dash, float gap)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => StrokeStyle.Default.WithDashPattern(dash, gap));
            Assert.Throws<ArgumentOutOfRangeException>(() => ShapeStyle.Stroked(PdfColor.Black).WithDashPattern(dash, gap));
        }

        // The rounded outline is one path, drawn with the shape's style.
        [Test]
        public void AShape_TakesItsStylesDashPattern()
        {
            var style = ShapeStyle.Stroked(PdfColor.Black).Dashed().WithDashPattern(12f, 4f);
            using var pdf = PdfPigDocument.Open(PdfDocument.Create()
                .AddPage(PageSizes.A4, c => c.DrawRoundedRectangle(100, 100, 200, 50, 9, 9, style)).ToBytes());
            Assert.That(pdf.GetPage(1).Operations.OfType<SetLineDashPattern>().First().Pattern.Array, Is.EqualTo(new[] { 12, 4 }));
        }
    }
}
