using System.Threading.Tasks;
using NUnit.Framework;
using static ReportTests.ColumnChartReport;

namespace ReportTests
{
    /// <summary>
    /// ColorBy Category gives a column chart's colours to its categories: the columns of one
    /// category are in one colour, whatever their series, and the legend lists the categories.
    /// </summary>
    [TestFixture]
    public class ChartColorByCategoryTests
    {
        private static readonly (string, string, double)[] TwoByTwo =
            { ("A", "x", 10), ("A", "y", 10), ("B", "x", 10), ("B", "y", 10) };

        [Test]
        public async Task EveryColumnOfACategory_IsInItsColour()
        {
            using var bySeries = await Draw(TwoByTwo, WholePlot);
            using var byCategory = await Draw(TwoByTwo, WholePlot + "<ColorBy>Category</ColorBy>");
            Assert.Multiple(() =>
            {
                Assert.That(Box(bySeries, IsBlue, 0, 0.5).Count, Is.GreaterThan(1000), "by series, both colours are in each category");
                Assert.That(Box(byCategory, IsRed, 0, 0.5).Count, Is.GreaterThan(1000));
                Assert.That(Box(byCategory, IsBlue, 0, 0.5).Count, Is.Zero);
                Assert.That(Box(byCategory, IsBlue, 0.5).Count, Is.GreaterThan(1000));
                Assert.That(Box(byCategory, IsRed, 0.5).Count, Is.Zero);
            });
        }

        [Test]
        public async Task TheLegend_ListsTheCategories()
        {
            const string parts = "<PlotArea><Bounds>5% 10% 60% 90%</Bounds></PlotArea>"
                + "<Legend><Visible>true</Visible><Position>RightCenter</Position><Layout>Column</Layout><Bounds>70% 30% 98% 70%</Bounds><Style><FontSize>10pt</FontSize></Style></Legend>";
            (string, string, double)[] rows = { ("A", "x", 10), ("B", "x", 10), ("C", "x", 10) };
            using var bySeries = await Draw(rows, parts);
            using var byCategory = await Draw(rows, parts + "<ColorBy>Category</ColorBy>");
            Assert.Multiple(() =>
            {
                Assert.That(Box(bySeries, IsBlue, 0.65).Count, Is.Zero, "by series there is one entry, in red");
                Assert.That(Box(byCategory, IsRed, 0.65).Count, Is.GreaterThan(50));
                Assert.That(Box(byCategory, IsBlue, 0.65).Count, Is.GreaterThan(50));
                Assert.That(Box(byCategory, IsGreen, 0.65).Count, Is.GreaterThan(50));
            });
        }
    }
}
