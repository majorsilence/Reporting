using System;
using System.Data;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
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

        /// <summary>The records of a category are those of one value too: 1.0 and 1.00 are one category, times half a second apart two.</summary>
        [TestCase("A", 1)]
        [TestCase("B", 2)]
        public async Task ACategory_HoldsTheRecordsOfOneValue(string field, int categories)
        {
            RdlEngineConfig.RdlEngineConfigInit();
            string rdl = PivotGroupOrderTests.Report("2005", "Decimal", "DateTime", $@"<Chart Name=""C""><DataSetName>Data</DataSetName><Top>0in</Top><Left>0in</Left><Width>4in</Width><Height>3in</Height><Type>Column</Type>
                <CategoryGroupings><CategoryGrouping><DynamicCategories><Grouping Name=""G""><GroupExpressions><GroupExpression>=Fields!{field}.Value</GroupExpression></GroupExpressions></Grouping></DynamicCategories></CategoryGrouping></CategoryGroupings>
                <ChartData><ChartSeries><DataPoints><DataPoint><DataValues><DataValue><Value>=Count(Fields!Id.Value)</Value></DataValue></DataValues></DataPoint></DataPoints></ChartSeries></ChartData></Chart>");
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true }.Parse();
            var time = new DateTime(2026, 3, 1, 10, 0, 0);
            var data = new DataTable { Columns = { { "A", typeof(decimal) }, { "B", typeof(DateTime) }, { "Id", typeof(string) } } };
            data.Rows.Add(1.0m, time, "a");
            data.Rows.Add(1.00m, time, "b");
            data.Rows.Add(1.00m, time.AddMilliseconds(500), "c");
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);

            var chart = (Chart)report.ReportDefinition.Body.ReportItems.Items[0];
            chart.ChartMatrix.RunReset(report);
            chart.ChartMatrix.SetMyData(report, await chart.GetFilteredData(report, null));
            var (_, rows, _) = await chart.ChartMatrix.RunBuild(report);

            Assert.That(rows, Is.EqualTo(1 + categories), "a row for the series' heading, and one for each category");
        }
    }
}
