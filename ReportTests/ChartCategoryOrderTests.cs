using System.Threading.Tasks;
using NUnit.Framework;
using static ReportTests.ColumnChartReport;

namespace ReportTests
{
    /// <summary>
    /// The categories and the series of a chart that have no sort are in the order of their values, as the
    /// groups of a matrix are: "g1" before "g10".
    /// </summary>
    [TestFixture]
    public class ChartCategoryOrderTests
    {
        [Test]
        public async Task Categories_AreInTheOrderOfTheirValues()
        {
            using var chart = await Draw(new[] { ("g10", "x", 10.0), ("g1", "x", 5.0) }, WholePlot);

            Assert.That(Box(chart, IsRed, 0, 0.5).Top, Is.GreaterThan(Box(chart, IsRed, 0.5).Top + 20), "the column of g1, half as tall, is the first");
        }

        [Test]
        public async Task Series_AreInTheOrderOfTheirValues()
        {
            using var chart = await Draw(new[] { ("A", "s10", 10.0), ("A", "s1", 5.0) }, WholePlot);

            // The palette is red, then blue.
            Assert.That(Box(chart, IsRed).Top, Is.GreaterThan(Box(chart, IsBlue).Top + 20), "the column of s1, half as tall, is the first");
        }
    }
}
