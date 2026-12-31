#if NET8_0_OR_GREATER
using System.Threading.Tasks;
using NUnit.Framework;
using static ReportTests.ColumnChartReport;

namespace ReportTests
{
    /// <summary>
    /// Running functions in a Chart expression keep the chart dataset scope for RowNumber and
    /// RunningValue, including when category rows are filtered.
    /// </summary>
    [TestFixture]
    public class ChartRunningScopeTests
    {
        private const string RowNumberFilter =
            "<Filters><Filter><FilterExpression>=RowNumber(\"Data\") = 1</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>True</FilterValue></FilterValues></Filter></Filters>";

        private const string RunningValueFilter =
            "<Filters><Filter><FilterExpression>=RunningValue(Fields!V.Value, Sum, \"Data\") &lt;= 250</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>True</FilterValue></FilterValues></Filter></Filters>";

        [Test]
        public async Task FilteredChart_UsesDatasetScopeForRowNumberAndRunningValue()
        {
            var rows = new[] { ("A", "x", 100.0), ("B", "x", 200.0) };
            const string parts = WholePlot + "<ColorBy>Category</ColorBy>";

            using var all = await Draw(rows, parts);
            using var byRowNumber = await Draw(rows, parts, categoryParts: RowNumberFilter);
            using var byRunningValue = await Draw(rows, parts, categoryParts: RunningValueFilter);

            Assert.That(Box(all, IsBlue).Count, Is.GreaterThan(500), "both categories draw by default");
            Assert.Multiple(() =>
            {
                Assert.That(Box(byRowNumber, IsBlue).Count, Is.Zero, "RowNumber filter keeps only the first category");
                Assert.That(Box(byRowNumber, IsRed).Count, Is.GreaterThan(500));
                Assert.That(Box(byRunningValue, IsBlue).Count, Is.Zero, "RunningValue filter keeps only the first category");
                Assert.That(Box(byRunningValue, IsRed).Count, Is.GreaterThan(500));
            });
        }
    }
}
#endif
