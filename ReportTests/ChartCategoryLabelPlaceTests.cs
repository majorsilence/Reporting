using System.Threading.Tasks;
using NUnit.Framework;
using static ReportTests.ColumnChartReport;

namespace ReportTests
{
    /// <summary>
    /// A column chart's category labels, when the category axis title is given its place: they have
    /// the room between the plot area and the title, and are set in it as their VerticalAlign says.
    /// </summary>
    [TestFixture]
    public class ChartCategoryLabelPlaceTests
    {
        private static readonly (string, string, double)[] One = { ("HHHH", "x", 10) };

        // The plot area ends half way down; the axis title's place is centred 85% of the way down.
        private const string Plot = "<PlotArea><Bounds>10% 10% 90% 50%</Bounds></PlotArea>";

        private static string Axis(string verticalAlign) =>
            "<CategoryAxis><Axis><Visible>true</Visible><Style><FontSize>12pt</FontSize>" + verticalAlign + "</Style>"
            + "<Title><Caption>T</Caption><Style><FontSize>12pt</FontSize><Color>Red</Color></Style>"
            + "<Bounds>40% 80% 60% 90%</Bounds></Title></Axis></CategoryAxis>";

        // The labels' ink: dark, between the plot area and the axis title.
        private static (int Top, int Bottom) Labels(SkiaSharp.SKBitmap b)
        {
            int top = int.MaxValue, bottom = 0;
            for (int y = b.Height / 2 + 2; y < (int)(b.Height * 0.8); y++)
                for (int x = (int)(b.Width * 0.2); x < (int)(b.Width * 0.8); x++)
                    if (IsDark(b.GetPixel(x, y)))
                    {
                        top = System.Math.Min(top, y);
                        bottom = System.Math.Max(bottom, y + 1);
                    }
            return (top, bottom);
        }

        // The top of the axis title's ink: red, below the plot area (whose first bar is red too).
        private static int TitleTop(SkiaSharp.SKBitmap b)
        {
            for (int y = b.Height / 2 + 2; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                {
                    var c = b.GetPixel(x, y);
                    if (c.Red > 200 && c.Green < 80 && c.Blue < 80)
                        return y;
                }
            return b.Height;
        }

        [Test]
        public async Task MiddleLabels_AreCentredBetweenThePlotAreaAndTheAxisTitle()
        {
            using var b = await Draw(One, Plot + Axis("<VerticalAlign>Middle</VerticalAlign>"));
            int titleTop = TitleTop(b);
            var labels = Labels(b);
            double plotBottom = b.Height * 0.5;
            Assert.That(labels.Bottom, Is.GreaterThan(labels.Top), "no label drawn");
            // The labels' box is centred in the room: what is left above it is what is left below,
            // give or take the text's own space above its capitals.
            double above = labels.Top - plotBottom, below = titleTop - labels.Bottom;
            Assert.That(above, Is.GreaterThan(b.Height * 0.06));
            Assert.That(below, Is.GreaterThan(b.Height * 0.06));
            Assert.That(above - below, Is.EqualTo(0).Within(b.Height * 0.03), $"above {above} below {below} labels {labels} title {titleTop} h {b.Height}");
        }

        [Test]
        public async Task LabelsWithoutVerticalAlign_StayUnderThePlotArea()
        {
            using var b = await Draw(One, Plot + Axis(""));
            var labels = Labels(b);
            Assert.That(labels.Bottom, Is.GreaterThan(labels.Top), "no label drawn");
            Assert.That(labels.Top - b.Height * 0.5, Is.LessThan(b.Height * 0.04));
        }
    }
}
