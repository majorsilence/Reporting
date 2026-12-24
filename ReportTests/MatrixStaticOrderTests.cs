#if NET8_0_OR_GREATER
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using static ReportTests.PivotGroupOrderTests;
using Axis = ReportTests.PivotGroupOrderTests.Axis;

namespace ReportTests
{
    /// <summary>The static rows and the static columns of a 2005 Matrix print in the order they are written, however many there are.</summary>
    [TestFixture]
    public class MatrixStaticOrderTests
    {
        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private static string Repeat(int count, System.Func<int, string> part) => string.Concat(Enumerable.Range(0, count).Select(part));

        [Test]
        public async Task StaticRowsAndColumns_PrintInTheOrderTheyAreWritten([Values] Axis axis, [Values(3, 30)] int count)
        {
            int rows = axis == Axis.Rows ? count : 1, columns = axis == Axis.Columns ? count : 1;
            string Grouping(string grouping, string size, string fixedPart, int n, bool labelled) => $@"<{grouping}s><{grouping}><{size}>20pt</{size}><{fixedPart}s>{
                Repeat(n, i => $"<{fixedPart}><ReportItems>{Text($"{fixedPart}{i}", labelled ? $"s{i}" : "-")}</ReportItems></{fixedPart}>")}</{fixedPart}s></{grouping}></{grouping}s>";
            string matrix = $@"<Matrix Name=""M""><DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left>
                {Grouping("ColumnGrouping", "Height", "StaticColumn", columns, axis == Axis.Columns)}{Grouping("RowGrouping", "Width", "StaticRow", rows, axis == Axis.Rows)}
                <MatrixColumns>{Repeat(columns, _ => "<MatrixColumn><Width>20pt</Width></MatrixColumn>")}</MatrixColumns>
                <MatrixRows>{Repeat(rows, r => $"<MatrixRow><Height>20pt</Height><MatrixCells>{Repeat(columns, c => $"<MatrixCell><ReportItems>{Text($"Cell{r}x{c}", $"c{r + c}")}</ReportItems></MatrixCell>")}</MatrixCells></MatrixRow>")}</MatrixRows>
              </Matrix>";

            string[] texts = await Labels(Report("2005", "String", "String", matrix), true, typeof(Matrix), axis, new[] { new Record("x", null, "a") });

            Assert.That(texts, Is.EqualTo(Enumerable.Range(0, count).SelectMany(i => new[] { $"s{i}", $"c{i}" })));
        }
    }
}
#endif
