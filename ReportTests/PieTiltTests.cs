using System;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A pie with ThreeDProperties Enabled is drawn as a disc seen at an angle: Inclination tilts
    /// it, DepthRatio gives it a side, and Rotation says where its first slice starts. PointWidth
    /// sizes a pie in the room it has, and a pie whose plot area is given its place ends short of
    /// a legend that reaches into it.
    /// </summary>
    [TestFixture]
    public class PieTiltTests
    {
        [SetUp]
        public void Prepare() => RdlEngineConfig.RdlEngineConfigInit();

        // Slice A is three quarters of the pie, in red; B the last quarter, in blue.
        private static string Report(string chartParts, string legend = "") => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <PageWidth>8.5in</PageWidth><PageHeight>11in</PageHeight>
  <Width>7.5in</Width>
  <DataSources><DataSource Name=""DS""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString></ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>DS</DataSourceName><CommandText>select</CommandText></Query>
    <Fields>
      <Field Name=""G""><DataField>G</DataField><TypeName>System.String</TypeName></Field>
      <Field Name=""V""><DataField>V</DataField><TypeName>System.Double</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>4in</Height><ReportItems>
    <Chart Name=""Pie""><Top>0in</Top><Left>0in</Left><Width>4in</Width><Height>3in</Height>
      <DataSetName>Data</DataSetName><Type>Pie</Type>
      <Palette>Custom</Palette><CustomPaletteColors><CustomPaletteColor>#FF0000</CustomPaletteColor><CustomPaletteColor>#0000FF</CustomPaletteColor></CustomPaletteColors>
      {legend}
      <SeriesGroupings><SeriesGrouping><DynamicSeries>
        <Grouping Name=""ByG""><GroupExpressions><GroupExpression>=Fields!G.Value</GroupExpression></GroupExpressions></Grouping>
        <Label>=Fields!G.Value</Label>
      </DynamicSeries></SeriesGrouping></SeriesGroupings>
      {chartParts}
      <ChartData><ChartSeries><DataPoints><DataPoint><DataValues><DataValue><Value>=Sum(Fields!V.Value)</Value></DataValue></DataValues></DataPoint></DataPoints></ChartSeries></ChartData>
    </Chart>
  </ReportItems></Body>
</Report>";

        private static async Task<SkiaSharp.SKBitmap> Draw(string chartParts, string legend = "")
        {
            var report = await new RDLParser(Report(chartParts, legend)).Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<string>() ?? Enumerable.Empty<string>()));
            var data = new System.Data.DataTable();
            data.Columns.Add("G", typeof(string));
            data.Columns.Add("V", typeof(double));
            data.Rows.Add("A", 30.0);
            data.Rows.Add("B", 10.0);
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return SkiaSharp.SKBitmap.Decode(pages[0].OfType<PageImage>().Single().GetImageData());
        }

        private static bool IsPie(SkiaSharp.SKColor c) =>
            Math.Max(c.Red, Math.Max(c.Green, c.Blue)) - Math.Min(c.Red, Math.Min(c.Green, c.Blue)) > 100;

        // The box round the pie's colours, from the columns and rows that hold a good run of
        // them: a legend's swatches, a few pixels tall, are not the pie.
        private static (int Left, int Top, int Right, int Bottom) PieBox(SkiaSharp.SKBitmap b)
        {
            int[] columns = new int[b.Width], rows = new int[b.Height];
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                    if (IsPie(b.GetPixel(x, y))) { columns[x]++; rows[y]++; }
            int least = b.Height / 10;
            return (Array.FindIndex(columns, n => n > least), Array.FindIndex(rows, n => n > least),
                Array.FindLastIndex(columns, n => n > least), Array.FindLastIndex(rows, n => n > least));
        }

        [Test]
        public async Task ATiltedPie_IsAnEllipse_WithASideBelowIt()
        {
            using var b = await Draw("<ThreeDProperties><Enabled>true</Enabled><Inclination>45</Inclination><DepthRatio>5</DepthRatio></ThreeDProperties>");
            var box = PieBox(b);
            int width = box.Right - box.Left + 1, height = box.Bottom - box.Top + 1;
            // Flattened to half its width, then the side: 5% of the chart's width.
            Assert.That(height, Is.EqualTo(width * 0.5 + b.Width * 0.05).Within(4), $"{width} by {height} in {b.Width}");

            int darker = 0, black = 0;
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                {
                    var c = b.GetPixel(x, y);
                    if (c.Red is > 190 and < 210 && c.Green < 10 && c.Blue < 10) darker++;
                    if (c.Red < 60 && c.Green < 60 && c.Blue < 60) black++;
                }
            Assert.Multiple(() =>
            {
                Assert.That(darker, Is.GreaterThan(100), "the side is drawn in the slice's colour darkened");
                Assert.That(black, Is.Zero, "no slice is outlined");
            });
        }

        [TestCase(90, "red", "blue")]
        [TestCase(0, "blue", "red")]
        public async Task Rotation_IsWhereTheFirstSliceStarts_AnticlockwiseFromThreeOClock(int rotation, string upperRight, string upperLeft)
        {
            using var b = await Draw($"<ThreeDProperties><Enabled>true</Enabled><Rotation>{rotation}</Rotation></ThreeDProperties>");
            var box = PieBox(b);
            int cx = (box.Left + box.Right) / 2, cy = (box.Top + box.Bottom) / 2, r = (box.Right - box.Left) / 4;
            string At(int x, int y)
            {
                var c = b.GetPixel(x, y);
                return c.Red > 200 && c.Blue < 50 ? "red" : c.Blue > 200 && c.Red < 50 ? "blue" : c.ToString();
            }
            Assert.Multiple(() =>
            {
                Assert.That(At(cx + r, cy - r), Is.EqualTo(upperRight));
                Assert.That(At(cx - r, cy - r), Is.EqualTo(upperLeft));
                Assert.That(At(cx + r, cy + r), Is.EqualTo("red"));
            });
        }

        [Test]
        public async Task PointWidth_IsAPiesDiameter_AsAPercentageOfItsRoom()
        {
            using var whole = await Draw("<PlotArea><Bounds>0% 0% 100% 100%</Bounds></PlotArea>");
            using var most = await Draw("<PlotArea><Bounds>0% 0% 100% 100%</Bounds></PlotArea><PointWidth>60</PointWidth>");
            var a = PieBox(whole);
            var b = PieBox(most);
            Assert.That((b.Right - b.Left) / (double)(a.Right - a.Left), Is.EqualTo(0.6).Within(0.03));
        }

        [Test]
        public async Task APieInItsPlotAreasBounds_EndsShortOfALegendThatReachesIntoThem()
        {
            const string legend = "<Legend><Visible>true</Visible><Position>RightCenter</Position><Layout>Column</Layout>"
                + "<Bounds>70% 40% 100% 60%</Bounds><Style><FontSize>8pt</FontSize></Style></Legend>";
            const string placed = "<PlotArea><Bounds>0% 0% 100% 100%</Bounds></PlotArea>"
                + "<ThreeDProperties><Enabled>true</Enabled><Inclination>60</Inclination></ThreeDProperties>";
            using var alone = await Draw(placed);
            using var beside = await Draw(placed, legend);
            var without = PieBox(alone);
            var with = PieBox(beside);
            Assert.Multiple(() =>
            {
                Assert.That((without.Left + without.Right) / 2.0, Is.EqualTo(alone.Width / 2.0).Within(2), "centred in the whole chart without a legend");
                Assert.That((with.Left + with.Right) / 2.0, Is.LessThan(beside.Width * 0.45), "moved left, clear of the legend");
            });
        }
    }
}
