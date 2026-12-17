using System.Threading.Tasks;
using NUnit.Framework;
using static ReportTests.ColumnChartReport;

namespace ReportTests
{
    /// <summary>
    /// PointWidth says how much of its category's width a column chart's columns share, and
    /// PointGap how much of its share each leaves empty; a data point whose border style is None
    /// has no outline; and ThreeDProperties with a DepthRatio draws the columns, and the walls
    /// behind them, in depth.
    /// </summary>
    [TestFixture]
    public class ChartColumnWidthAndDepthTests
    {
        private static readonly (string, string, double)[] One = { ("A", "x", 10) };
        private const string Placed = WholePlot + "<PointWidth>88</PointWidth><PointGap>7.5</PointGap>";

        [Test]
        public async Task ALoneColumn_TakesItsPartOfTheCategory_InTheMiddleOfIt()
        {
            using var b = await Draw(One, Placed);
            var bar = Box(b, IsRed);
            double plot = b.Width * 0.8;
            Assert.Multiple(() =>
            {
                Assert.That((bar.Right - bar.Left) / plot, Is.EqualTo(0.88 * 0.925).Within(0.01));
                Assert.That((bar.Left + bar.Right) / 2.0, Is.EqualTo(b.Width / 2.0).Within(5));
            });
        }

        [Test]
        public async Task SeveralColumns_ShareThatPart_WithAGapBetweenThem()
        {
            using var b = await Draw(new[] { ("A", "x", 10.0), ("A", "y", 10.0), ("A", "z", 10.0) }, Placed);
            var first = Box(b, IsRed);
            var second = Box(b, IsBlue);
            var third = Box(b, IsGreen);
            double share = b.Width * 0.8 * 0.88 / 3;
            Assert.Multiple(() =>
            {
                Assert.That(second.Right - second.Left, Is.EqualTo(share * 0.925).Within(4));
                Assert.That(second.Left - first.Left, Is.EqualTo(share).Within(4));
                Assert.That(third.Left - second.Left, Is.EqualTo(share).Within(4));
                Assert.That(second.Left - first.Right, Is.EqualTo(share * 0.075).Within(3));
            });
        }

        [Test]
        public async Task AColumnIsOutlined_UnlessItsBorderStyleIsNone()
        {
            using var outlined = await Draw(One, Placed, dataPointParts: "");
            using var plain = await Draw(One, Placed);
            Assert.Multiple(() =>
            {
                Assert.That(Box(outlined, IsDark).Count, Is.GreaterThan(500));
                Assert.That(Box(plain, IsDark).Count, Is.Zero);
            });
        }

        // The colour a face has at a part of the front's brightness.
        private static bool Shade(SkiaSharp.SKColor c, int red) => c.Green < 5 && c.Blue < 5 && System.Math.Abs(c.Red - red) < 6;

        [Test]
        public async Task AColumnInDepth_HasASideAndATop_GoingBackByTheDepthRatio()
        {
            using var b = await Draw(One, Placed + "<ThreeDProperties><Enabled>true</Enabled><DepthRatio>5</DepthRatio></ThreeDProperties>");
            var front = Box(b, IsRed);
            var side = Box(b, c => Shade(c, 203));
            var top = Box(b, c => Shade(c, 153));
            Assert.Multiple(() =>
            {
                Assert.That(side.Left, Is.EqualTo(front.Right).Within(3), "the side starts at the front's right edge");
                Assert.That(side.Right - side.Left, Is.EqualTo(b.Width * 0.05).Within(5));
                Assert.That(top.Bottom, Is.EqualTo(front.Top).Within(3), "the top starts at the front's top edge");
                Assert.That(top.Bottom - top.Top, Is.EqualTo(b.Height * 0.05).Within(5));
            });
        }

        [Test]
        public async Task TheWallBehind_IsThePlotArea_MovedByTheDepth()
        {
            const string axis = "<ValueAxis><Axis><Visible>true</Visible><MajorGridLines><ShowGridLines>true</ShowGridLines>"
                + "<Style><BorderStyle><Default>Solid</Default></BorderStyle></Style></MajorGridLines></Axis></ValueAxis>";
            const string depth = "<ThreeDProperties><Enabled>true</Enabled><DepthRatio>5</DepthRatio></ThreeDProperties>";
            using var flat = await Draw(One, Placed + axis);
            using var deep = await Draw(One, Placed + axis + depth);
            var without = Box(flat, IsDark, 0.5);
            var with = Box(deep, IsDark, 0.5);
            Assert.Multiple(() =>
            {
                Assert.That(with.Right - without.Right, Is.EqualTo(deep.Width * 0.05).Within(5));
                Assert.That(without.Top - with.Top, Is.EqualTo(deep.Height * 0.05).Within(5));
            });
        }

        [Test]
        public async Task ThreeDPropertiesWithoutADepthRatio_LeaveTheColumnsFlat()
        {
            using var b = await Draw(One, Placed + "<ThreeDProperties><Enabled>true</Enabled><Rotation>30</Rotation></ThreeDProperties>");
            Assert.That(Box(b, c => Shade(c, 203)).Count, Is.Zero);
        }
    }
}
