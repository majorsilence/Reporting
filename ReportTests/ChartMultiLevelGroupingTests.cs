using System;
using System.Data;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A chart with several category or series groupings (#702) draws one point per innermost group,
    /// named by its full path. It read the inner category headers as a series and the inner series
    /// headers as a category. Each test draws such a chart and the same data in one grouping on the
    /// joined path, and expects the same picture.
    /// </summary>
    [TestFixture]
    public class ChartMultiLevelGroupingTests
    {
        private static string Category (string name, string expression, string label = null)
            => $@"<CategoryGrouping><DynamicCategories><Grouping Name=""{name}""><GroupExpressions><GroupExpression>={expression}</GroupExpression></GroupExpressions></Grouping>{(label == null ? "" : $"<Label>={label}</Label>")}</DynamicCategories></CategoryGrouping>";

        private static string Series (string name, string expression, string label = null)
            => $@"<SeriesGrouping><DynamicSeries><Grouping Name=""{name}""><GroupExpressions><GroupExpression>={expression}</GroupExpression></GroupExpressions></Grouping><Label>={label ?? expression}</Label></DynamicSeries></SeriesGrouping>";

        private static string Point (string value)
            => $"<ChartSeries><DataPoints><DataPoint><DataValues>{string.Concat (value.Split ('|').Select (v => $"<DataValue><Value>={v}</Value></DataValue>"))}</DataValues></DataPoint></DataPoints></ChartSeries>";

        private const string Amount = "Sum(Fields!Amount.Value)";

        private static string Report (string type, string categories, string series = "", string points = null,
            string subtype = "Plain", string axisStyle = "", string parts = "") => $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>DS1</DataSourceName><CommandText>/* Local Query */</CommandText></Query>
    <Fields><Field Name=""Region""><DataField>Region</DataField></Field><Field Name=""Year""><DataField>Year</DataField><TypeName>System.Int32</TypeName></Field><Field Name=""Day""><DataField>Day</DataField><TypeName>System.DateTime</TypeName></Field><Field Name=""Team""><DataField>Team</DataField></Field><Field Name=""Amount""><DataField>Amount</DataField><TypeName>System.Double</TypeName></Field><Field Name=""Target""><DataField>Target</DataField><TypeName>System.Double</TypeName></Field></Fields>
  </DataSet></DataSets>
  <Body><Height>4in</Height><ReportItems>
    <Chart Name=""Chart1""><DataSetName>Data</DataSetName><Top>0in</Top><Left>0in</Left><Width>6in</Width><Height>3.5in</Height>
      <Type>{type}</Type><Subtype>{subtype}</Subtype>
      <CategoryGroupings>{categories}</CategoryGroupings>
      {(series == "" ? "" : $"<SeriesGroupings>{series}</SeriesGroupings>")}
      <Legend><Visible>true</Visible><Position>RightCenter</Position></Legend>
      <CategoryAxis><Axis><Visible>true</Visible>{axisStyle}</Axis></CategoryAxis>
      <ValueAxis><Axis><Visible>true</Visible></Axis></ValueAxis>{parts}
      <ChartData>{points ?? Point (Amount)}</ChartData>
    </Chart>
  </ReportItems></Body>
  <Width>6.5in</Width>
</Report>";

        private static DataTable Sales ()
        {
            var table = new DataTable ();
            table.Columns.Add ("Region", typeof (string));
            table.Columns.Add ("Year", typeof (int));
            table.Columns.Add ("Day", typeof (DateTime));
            table.Columns.Add ("Team", typeof (string));
            table.Columns.Add ("Amount", typeof (double));
            table.Columns.Add ("Target", typeof (double));
            void Add (string region, int year, string team, double amount, double target)
                => table.Rows.Add (region, year, new DateTime (year, 3, 1), team, amount, target);
            Add ("East", 2025, "New", 60, 50);
            Add ("East", 2025, "Renewal", 30, 35);
            Add ("East", 2026, "New", 80, 70);
            Add ("East", 2026, "Renewal", 40, 45);
            Add ("West", 2025, "New", 45, 55);
            Add ("West", 2025, "Renewal", 20, 15);
            Add ("West", 2026, "New", 50, 65);
            Add ("West", 2026, "Renewal", 25, 30);
            return table;
        }

        /// <summary>The chart as the PNG the HTML output inlines.</summary>
        private static async Task<string> Picture (string rdl, DataTable data = null)
        {
            RdlEngineConfig.RdlEngineConfigInit ();
            var parser = new RDLParser (rdl) { SkipDatabaseSchemaValidation = true };
            using var report = await parser.Parse ();
            await report.DataSets["Data"].SetData (data ?? Sales ());
            await report.RunGetData (null);
            using var memory = new MemoryStreamGen ();
            await report.RunRender (memory, OutputPresentationType.HTML);
            string errors = string.Join (" | ", report.ErrorItems?.Cast<string> () ?? Enumerable.Empty<string> ());
            Assert.That (report.ErrorMaxSeverity, Is.LessThanOrEqualTo (4), errors);
            // Two charts that stop halfway can look the same; that is only logged as a warning.
            Assert.That (errors, Does.Not.Contain ("Chart drawing stopped early"));
            var src = Regex.Match (memory.GetText (), "src=\"data:image/png;base64,([^\"]+)\"");
            Assert.That (src.Success, Is.True, "the chart is inlined as a PNG");
            return src.Groups[1].Value;
        }

        private static readonly string RegionThenYear = Category ("ByRegion", "Fields!Region.Value") + Category ("ByYear", "Fields!Year.Value");
        private static readonly string RegionYearPath = Category ("ByPath", "Fields!Region.Value &amp; \" / \" &amp; Fields!Year.Value");
        private static readonly string ByTeam = Series ("ByTeam", "Fields!Team.Value");

        [TestCase ("Column", "Plain")]
        [TestCase ("Column", "Stacked")]
        [TestCase ("Column", "PercentStacked")]
        [TestCase ("Bar", "Plain")]
        [TestCase ("Bar", "Stacked")]
        [TestCase ("Line", "Plain")]
        [TestCase ("Area", "Stacked")]
        [TestCase ("Pie", "Plain")]
        [TestCase ("Doughnut", "Plain")]
        public async Task TwoCategoryLevels_DrawAsTheirPathInOne (string type, string subtype)
        {
            string levels = await Picture (Report (type, RegionThenYear, ByTeam, subtype: subtype));
            string path = await Picture (Report (type, RegionYearPath, ByTeam, subtype: subtype));

            Assert.That (levels, Is.EqualTo (path));
        }

        [Test]
        public async Task TwoCategoryLevels_WithoutSeries_DrawAsTheirPathInOne ()
        {
            string levels = await Picture (Report ("Column", RegionThenYear));
            string path = await Picture (Report ("Column", RegionYearPath));

            Assert.That (levels, Is.EqualTo (path));
        }

        [Test]
        public async Task ThreeCategoryLevels_CarryEveryOuterLabelDown ()
        {
            string levels = await Picture (Report ("Bar", RegionThenYear + Category ("ByTeam", "Fields!Team.Value")));
            string path = await Picture (Report ("Bar", Category ("ByPath",
                "Fields!Region.Value &amp; \" / \" &amp; Fields!Year.Value &amp; \" / \" &amp; Fields!Team.Value")));

            Assert.That (levels, Is.EqualTo (path));
        }

        [Test]
        public async Task EachCategoryLevel_PrintsItsLabel ()
        {
            string levels = await Picture (Report ("Column",
                Category ("ByRegion", "Fields!Region.Value", "UCase(Fields!Region.Value)") + Category ("ByYear", "Fields!Year.Value", "\"FY\" &amp; Fields!Year.Value")));
            string path = await Picture (Report ("Column", Category ("ByPath",
                "UCase(Fields!Region.Value) &amp; \" / FY\" &amp; Fields!Year.Value")));

            Assert.That (levels, Is.EqualTo (path));
        }

        [Test]
        public async Task TheAxisFormat_GoesOnEachLevel ()
        {
            const string format = "<Style><FontSize>8pt</FontSize><Format>yyyy</Format></Style>";
            string levels = await Picture (Report ("Column",
                Category ("ByRegion", "Fields!Region.Value") + Category ("ByDay", "Fields!Day.Value"), axisStyle: format));
            string path = await Picture (Report ("Column", RegionYearPath, axisStyle: format));

            Assert.That (levels, Is.EqualTo (path));
        }

        [Test]
        public async Task TheMonthScale_ReadsTheInnermostLevel ()
        {
            var data = Sales ().Clone ();
            foreach (var (region, month) in new[] { ("East", 1), ("East", 2), ("West", 3), ("West", 4) })
                data.Rows.Add (region, 2026, new DateTime (2026, month, 1), "New", 10.0 * month, 0.0);
            const string months = "<fyi:Month xmlns:fyi=\"http://www.fyireporting.com/schemas\">true</fyi:Month><Style><FontSize>8pt</FontSize><Format>yyyy</Format></Style>";
            string levels = await Picture (Report ("Column",
                Category ("ByRegion", "Fields!Region.Value") + Category ("ByDay", "Fields!Day.Value"), axisStyle: months), data);
            string one = await Picture (Report ("Column",
                Category ("ByDay", "Fields!Day.Value", "Fields!Region.Value &amp; \" / \" &amp; Fields!Year.Value"), axisStyle: months), data);

            Assert.That (levels, Is.EqualTo (one));
        }

        [Test]
        public async Task ColoredByCategory_TheLegendListsThePaths ()
        {
            const string byCategory = "<ColorBy>Category</ColorBy>";
            string levels = await Picture (Report ("Column", RegionThenYear, parts: byCategory));
            string path = await Picture (Report ("Column", RegionYearPath, parts: byCategory));

            Assert.That (levels, Is.EqualTo (path));
        }

        [TestCase ("Column", "Plain")]
        [TestCase ("Column", "Stacked")]
        [TestCase ("Bar", "Plain")]
        [TestCase ("Line", "Plain")]
        [TestCase ("Pie", "Plain")]
        public async Task TwoSeriesLevels_DrawAsTheirPathInOne (string type, string subtype)
        {
            string byYear = Category ("ByYear", "Fields!Year.Value");
            string levels = await Picture (Report (type, byYear, Series ("ByRegion", "Fields!Region.Value") + ByTeam, subtype: subtype));
            string path = await Picture (Report (type, byYear, Series ("ByPath", "Fields!Region.Value &amp; \" / \" &amp; Fields!Team.Value"), subtype: subtype));

            Assert.That (levels, Is.EqualTo (path));
        }

        [TestCase ("Scatter")]
        [TestCase ("Bubble")]
        public async Task TwoSeriesLevels_OfXAndYValues_DrawAsTheirPathInOne (string type)
        {
            string point = Point ("Sum(Fields!Target.Value)|" + Amount + (type == "Bubble" ? "|" + Amount : ""));
            string levels = await Picture (Report (type, RegionThenYear, Series ("ByRegion2", "Fields!Region.Value") + ByTeam, point));
            string path = await Picture (Report (type, RegionYearPath, Series ("ByPath2", "Fields!Region.Value &amp; \" / \" &amp; Fields!Team.Value"), point));

            Assert.That (levels, Is.EqualTo (path));
        }

        /// <summary>The usual "actual against target, per region": a static series inside a dynamic one.</summary>
        [Test]
        public async Task StaticSeriesInsideADynamicOne_AreASeriesEach ()
        {
            const string measures = "<SeriesGrouping><StaticSeries><StaticMember><Label>Actual</Label></StaticMember><StaticMember><Label>Target</Label></StaticMember></StaticSeries></SeriesGrouping>";
            string byYear = Category ("ByYear", "Fields!Year.Value");
            string levels = await Picture (Report ("Column", byYear, Series ("ByRegion", "Fields!Region.Value") + measures,
                Point (Amount) + Point ("Sum(Fields!Target.Value)")));

            // The same numbers as a row per measure, in one series grouping
            var rows = Sales ().Clone ();
            foreach (DataRow r in Sales ().Rows) {
                rows.Rows.Add (r["Region"], r["Year"], r["Day"], r["Region"] + " / Actual", r["Amount"], 0.0);
                rows.Rows.Add (r["Region"], r["Year"], r["Day"], r["Region"] + " / Target", r["Target"], 0.0);
            }
            string path = await Picture (Report ("Column", byYear, ByTeam), rows);

            Assert.That (levels, Is.EqualTo (path));
        }

        [Test]
        public async Task TwoLevelsOfEach_DrawAsTheirPathInOne ()
        {
            string levels = await Picture (Report ("Column", RegionThenYear, Series ("ByTeam", "Fields!Team.Value") + Series ("ByRegion2", "Fields!Region.Value")));
            string path = await Picture (Report ("Column", RegionYearPath, Series ("ByPath2", "Fields!Team.Value &amp; \" / \" &amp; Fields!Region.Value")));

            Assert.That (levels, Is.EqualTo (path));
        }
    }
}
