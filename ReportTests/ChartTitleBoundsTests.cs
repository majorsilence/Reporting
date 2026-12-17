using System.Threading.Tasks;
using NUnit.Framework;
using static ReportTests.ColumnChartReport;

namespace ReportTests
{
    /// <summary>
    /// Bounds on a chart's title or an axis's centre it on a place in the chart, as they place the
    /// plot area and the legend.
    /// </summary>
    [TestFixture]
    public class ChartTitleBoundsTests
    {
        private static readonly (string, string, double)[] One = { ("A", "x", 10) };
        private const string Plot = "<PlotArea><Bounds>5% 5% 30% 30%</Bounds></PlotArea>";
        private const string Style = "<Style><FontSize>12pt</FontSize></Style>";

        [Test]
        public async Task ATitleWithBounds_IsCentredOnThem()
        {
            using var b = await Draw(One, Plot + $"<Title><Caption>HHHH</Caption>{Style}<Bounds>40% 60% 80% 70%</Bounds></Title>");
            var ink = Box(b, IsDark);
            Assert.Multiple(() =>
            {
                Assert.That((ink.Left + ink.Right) / 2.0 / b.Width, Is.EqualTo(0.6).Within(0.02));
                Assert.That((ink.Top + ink.Bottom) / 2.0 / b.Height, Is.EqualTo(0.65).Within(0.02));
            });
        }

        [Test]
        public async Task AnAxisTitleWithBounds_IsCentredOnThem()
        {
            using var b = await Draw(One, Plot + "<CategoryAxis><Axis><Visible>false</Visible><Title><Caption>HHHH</Caption>"
                + Style + "<Bounds>40% 60% 80% 70%</Bounds></Title></Axis></CategoryAxis>");
            var ink = Box(b, IsDark);
            Assert.Multiple(() =>
            {
                Assert.That((ink.Left + ink.Right) / 2.0 / b.Width, Is.EqualTo(0.6).Within(0.02));
                Assert.That((ink.Top + ink.Bottom) / 2.0 / b.Height, Is.EqualTo(0.65).Within(0.02));
            });
        }
    }
}
