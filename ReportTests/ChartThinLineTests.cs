using System.Threading.Tasks;
using NUnit.Framework;
using static ReportTests.ColumnChartReport;

namespace ReportTests
{
    /// <summary>
    /// A chart's border or grid line thinner than a pixel is drawn at its own width on a page,
    /// where a chart is drawn finer than a pixel, and not as thin as the device can.
    /// </summary>
    [TestFixture]
    public class ChartThinLineTests
    {
        // How much ink the grid line half way up the chart has: 1 is a line one pixel wide, at 96
        // to the inch.
        private static async Task<double> LineWidth(string width)
        {
            using var b = await Draw(new[] { ("A", "x", 10.0) }, WholePlot + "<PointWidth>50</PointWidth>"
                + "<ValueAxis><Axis><Visible>true</Visible><Min>0</Min><Max>10</Max><MajorInterval>5</MajorInterval><MajorGridLines><ShowGridLines>true</ShowGridLines>"
                + $"<Style><BorderStyle><Default>Solid</Default></BorderStyle><BorderWidth><Default>{width}</Default></BorderWidth></Style></MajorGridLines></Axis></ValueAxis>");
            double ink = 0;
            for (int y = (int)(b.Height * 0.47); y < b.Height * 0.53; y++)
                ink += (255 - b.GetPixel((int)(b.Width * 0.2), y).Green) / 255.0;
            return ink / (b.Width / 384.0);
        }

        [Test]
        public async Task ALineThinnerThanAPixel_HasItsOwnWidth()
        {
            double whole = await LineWidth("1pt");
            double half = await LineWidth("0.36pt");
            double most = await LineWidth("0.6pt");
            Assert.Multiple(() =>
            {
                Assert.That(whole, Is.EqualTo(1).Within(0.1));
                Assert.That(half / whole, Is.EqualTo(0.48).Within(0.06));
                Assert.That(most / whole, Is.EqualTo(0.8).Within(0.06));
            });
        }
    }
}
