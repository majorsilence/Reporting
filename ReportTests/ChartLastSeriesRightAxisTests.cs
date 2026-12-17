using System.Threading.Tasks;
using NUnit.Framework;
using static ReportTests.ColumnChartReport;

namespace ReportTests
{
    /// <summary>
    /// A YAxis of LastRight reads the last of the series a series grouping makes on an axis of its
    /// own at the right, and the others on the one at the left.
    /// </summary>
    [TestFixture]
    public class ChartLastSeriesRightAxisTests
    {
        private const string Axis = WholePlot + "<ValueAxis><Axis><Visible>true</Visible><Scale>Crystal</Scale></Axis></ValueAxis>";

        private static int Height((int Left, int Top, int Right, int Bottom, int Count) box) => box.Bottom - box.Top;

        [Test]
        public async Task TheLastSeries_HasItsOwnScale()
        {
            (string, string, double)[] rows = { ("A", "x", 120), ("A", "y", 240), ("A", "z", 900) };
            using var b = await Draw(rows, Axis, seriesParts: "<YAxis>LastRight</YAxis>");
            double plot = b.Height * 0.8;
            Assert.Multiple(() =>
            {
                // The left axis runs to 240 by 40, and the right one to 1000 by 200.
                Assert.That(Height(Box(b, IsRed)) / plot, Is.EqualTo(0.5).Within(0.02));
                Assert.That(Height(Box(b, IsBlue)) / plot, Is.EqualTo(1.0).Within(0.02));
                Assert.That(Height(Box(b, IsGreen)) / plot, Is.EqualTo(0.9).Within(0.02));
                Assert.That(Box(b, IsDark, 0.91).Count, Is.GreaterThan(100), "the right axis is labelled");
            });
        }

        [Test]
        public async Task AChartWithOneSeries_HasOneAxis()
        {
            using var b = await Draw(new[] { ("A", "x", 120.0) }, Axis, seriesParts: "<YAxis>LastRight</YAxis>");
            Assert.That(Box(b, IsDark, 0.92).Count, Is.Zero);
        }
    }
}
