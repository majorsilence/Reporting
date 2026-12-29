using System;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A report with one column chart, 4 by 3 inches, whose plot area takes the middle 80% of it,
    /// drawn to a bitmap. Its palette is red, then blue, then green.
    /// </summary>
    internal static class ColumnChartReport
    {
        internal const string NoOutline = "<Style><BorderStyle><Default>None</Default></BorderStyle></Style>";
        internal const string WholePlot = "<PlotArea><Bounds>10% 10% 90% 90%</Bounds></PlotArea>";

        private static string Report(string chartParts, string dataPointParts, string seriesParts, string categoryParts = "") => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <PageWidth>8.5in</PageWidth><PageHeight>11in</PageHeight>
  <Width>7.5in</Width>
  <DataSources><DataSource Name=""DS""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString></ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>DS</DataSourceName><CommandText>select</CommandText></Query>
    <Fields>
      <Field Name=""C""><DataField>C</DataField><TypeName>System.String</TypeName></Field>
      <Field Name=""S""><DataField>S</DataField><TypeName>System.String</TypeName></Field>
      <Field Name=""V""><DataField>V</DataField><TypeName>System.Double</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <Body><Height>4in</Height><ReportItems>
    <Chart Name=""Columns""><Top>0in</Top><Left>0in</Left><Width>4in</Width><Height>3in</Height>
      <DataSetName>Data</DataSetName><Type>Column</Type>
      <Palette>Custom</Palette><CustomPaletteColors><CustomPaletteColor>#FF0000</CustomPaletteColor><CustomPaletteColor>#0000FF</CustomPaletteColor><CustomPaletteColor>#00FF00</CustomPaletteColor></CustomPaletteColors>
      <CategoryGroupings><CategoryGrouping><DynamicCategories>
        <Grouping Name=""ByC""><GroupExpressions><GroupExpression>=Fields!C.Value</GroupExpression></GroupExpressions>{categoryParts}</Grouping>
        <Label>=Fields!C.Value</Label>
      </DynamicCategories></CategoryGrouping></CategoryGroupings>
      <SeriesGroupings><SeriesGrouping><DynamicSeries>
        <Grouping Name=""ByS""><GroupExpressions><GroupExpression>=Fields!S.Value</GroupExpression></GroupExpressions></Grouping>
        <Label>=Fields!S.Value</Label>
      </DynamicSeries></SeriesGrouping></SeriesGroupings>
      {chartParts}
      <ChartData><ChartSeries><DataPoints><DataPoint><DataValues><DataValue><Value>=Sum(Fields!V.Value)</Value></DataValue></DataValues>{dataPointParts}</DataPoint></DataPoints>{seriesParts}</ChartSeries></ChartData>
    </Chart>
  </ReportItems></Body>
</Report>";

        internal static async Task<SkiaSharp.SKBitmap> Draw((string C, string S, double V)[] rows, string chartParts,
            string dataPointParts = NoOutline, string seriesParts = "", string categoryParts = "")
        {
            RdlEngineConfig.RdlEngineConfigInit();
            var report = await new RDLParser(Report(chartParts, dataPointParts, seriesParts, categoryParts)).Parse();
            Assert.That(report.ErrorItems?.Cast<string>().Where(e => e.Contains("nknown")) ?? Enumerable.Empty<string>(), Is.Empty);
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4));
            var data = new System.Data.DataTable();
            data.Columns.Add("C", typeof(string));
            data.Columns.Add("S", typeof(string));
            data.Columns.Add("V", typeof(double));
            foreach (var (c, s, v) in rows)
                data.Rows.Add(c, s, v);
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return SkiaSharp.SKBitmap.Decode(pages[0].OfType<PageImage>().Single().GetImageData());
        }

        internal static bool IsRed(SkiaSharp.SKColor c) => c.Red > 240 && c.Green < 20 && c.Blue < 20;
        internal static bool IsBlue(SkiaSharp.SKColor c) => c.Blue > 240 && c.Green < 20 && c.Red < 20;
        internal static bool IsGreen(SkiaSharp.SKColor c) => c.Green > 240 && c.Red < 20 && c.Blue < 20;
        internal static bool IsDark(SkiaSharp.SKColor c) => c.Red < 100 && c.Green < 100 && c.Blue < 100;

        /// <summary>
        /// The box round the pixels of a colour, right and bottom exclusive, and how many there are,
        /// in the part of the picture between two fractions of its width.
        /// </summary>
        internal static (int Left, int Top, int Right, int Bottom, int Count) Box(SkiaSharp.SKBitmap b,
            Func<SkiaSharp.SKColor, bool> colour, double from = 0, double to = 1)
        {
            int left = int.MaxValue, top = int.MaxValue, right = 0, bottom = 0, count = 0;
            for (int y = 0; y < b.Height; y++)
                for (int x = (int)(b.Width * from); x < (int)(b.Width * to); x++)
                {
                    if (!colour(b.GetPixel(x, y)))
                        continue;
                    left = Math.Min(left, x); right = Math.Max(right, x + 1);
                    top = Math.Min(top, y); bottom = Math.Max(bottom, y + 1);
                    count++;
                }
            return (left, top, right, bottom, count);
        }
    }
}
