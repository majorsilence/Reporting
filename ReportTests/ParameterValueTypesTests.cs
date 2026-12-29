using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A report parameter takes a Guid, a TimeSpan or a DateTimeOffset, the values of SQL Server's
    /// uniqueidentifier, time and datetimeoffset columns: given by the caller, by a subreport's parent or by the
    /// query of its default values, alone or among several values. Only a single Guid was accepted; the others
    /// stopped the report with "Unable to convert".
    /// </summary>
    [TestFixture]
    public class ParameterValueTypesTests
    {
        private string _folder;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), $"rdl-parameter-types-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_folder);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_folder, recursive: true); }
            catch (IOException) { }
        }

        private static readonly Guid Id1 = Guid.Parse("0a00b0c0-0000-0000-0000-000000000001");
        private static readonly Guid Id2 = Guid.Parse("0a00b0c0-0000-0000-0000-000000000002");
        private const string Text1 = "{0a00b0c0-0000-0000-0000-000000000001}";
        private const string Text2 = "{0a00b0c0-0000-0000-0000-000000000002}";

        // Two values of each type and the texts a String parameter holds them as
        private static (object[] Values, string[] Texts) Pair(string kind) => kind switch
        {
            "Guid" => (new object[] { Id1, Id2 }, new[] { Text1, Text2 }),
            "TimeSpan" => (new object[] { new TimeSpan(8, 30, 0), new TimeSpan(0, 14, 5, 9, 250) }, new[] { "08:30:00", "14:05:09.2500000" }),
            "DateTimeOffset" => (new object[] { Moment("2026-01-15T09:00-08:00"), Moment("2026-07-15T21:30:15.5+05:30") },
                new[] { "2026-01-15T09:00:00.0000000-08:00", "2026-07-15T21:30:15.5000000+05:30" }),
            _ => throw new ArgumentException(kind),
        };

        private static DateTimeOffset Moment(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);

        #region RDL

        private static string Report(string parameters, string items, string fieldType = "Object") => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>600pt</Width><PageHeight>1000pt</PageHeight><PageWidth>800pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""A""><DataField>A</DataField><TypeName>{fieldType}</TypeName></Field></Fields>
  </DataSet></DataSets>
  {(parameters == "" ? "" : $"<ReportParameters>{parameters}</ReportParameters>")}
  <Body><Height>100pt</Height><ReportItems>{items}</ReportItems></Body>
</Report>";

        private static string Parameter(string type, bool several = false, string more = "") =>
            $@"<ReportParameter Name=""P""><DataType>{type}</DataType><Prompt>P</Prompt>{(several ? "<MultiValue>true</MultiValue>" : "")}{more}</ReportParameter>";

        private const string FromQuery = "<DataSetReference><DataSetName>Data</DataSetName><ValueField>A</ValueField></DataSetReference>";

        private static string Text(string value) => $@"<Textbox Name=""Text""><Height>10pt</Height><Width>600pt</Width><Value>{value}</Value></Textbox>";

        private static string Printed(bool several) => Text(several ? "=Join(Parameters!P.Value, \"|\")" : "=Parameters!P.Value");

        #endregion

        private static DataTable Rows(params object[] values)
        {
            var table = new DataTable();
            table.Columns.Add("A", typeof(object));
            foreach (object v in values)
                table.Rows.Add(v);
            return table;
        }

        private async Task<Report> Open(string rdl, params object[] rows)
        {
            Report report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, Folder = _folder }.Parse();
            report.Folder = _folder;
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(8), string.Join("\n", report.ErrorItems ?? Array.Empty<string>()));
            await report.DataSets["Data"].SetData(Rows(rows));
            return report;
        }

        private static UserReportParameter P(Report report) => report.UserReportParameters.Cast<UserReportParameter>().Single();

        private static async Task<string[]> Print(Report report) =>
            (await report.BuildPages()).Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>().OrderBy(t => t.Y).Select(t => t.Text.Trim()).ToArray();

        private static IEnumerable<TestCaseData> Texts()
        {
            TestCaseData Case(string name, object value, string text) => new TestCaseData(value, text).SetArgDisplayNames(name);

            yield return Case("Guid", Id1, Text1);
            yield return Case("time", new TimeSpan(8, 30, 0), "08:30:00");
            yield return Case("time with a fraction", new TimeSpan(0, 23, 59, 59, 999), "23:59:59.9990000");
            yield return Case("a day and more", new TimeSpan(1, 2, 0, 0), "1.02:00:00");
            yield return Case("negative time", new TimeSpan(-8, -30, 0), "-08:30:00");
            yield return Case("moment", Moment("2026-01-15T09:00-08:00"), "2026-01-15T09:00:00.0000000-08:00");
            yield return Case("moment to a tick", new DateTimeOffset(Moment("2026-07-15T21:30:15+05:30").Ticks + 1, new TimeSpan(5, 30, 0)), "2026-07-15T21:30:15.0000001+05:30");
            yield return Case("moment in UTC", Moment("2026-01-15T09:00Z"), "2026-01-15T09:00:00.0000000+00:00");
        }

        /// <summary>The same text in every culture: these differ in separators, in digits or in the calendar.</summary>
        [TestCaseSource(nameof(Texts))]
        public async Task AStringParameter_HoldsOneTextInEveryCulture(object value, string text)
        {
            CultureInfo saved = CultureInfo.CurrentCulture;
            try
            {
                foreach (string culture in new[] { "", "en-US", "fr-CA", "fi-FI", "ar-SA", "th-TH", "fa-IR" })
                {
                    CultureInfo.CurrentCulture = new CultureInfo(culture);
                    using Report report = await Open(Report(Parameter("String"), Printed(false)));

                    await report.RunGetData(new Hashtable { ["P"] = value });

                    Assert.That(await P(report).GetValueAsync(), Is.EqualTo(text), culture);
                    Assert.That(await Print(report), Is.EqualTo(new[] { text }), culture);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
            }
        }

        /// <summary>Nothing is lost: the text reads back as the value, the offset and the last tick included.</summary>
        [TestCaseSource(nameof(Texts))]
        public async Task TheText_ReadsBackAsTheValue(object value, string text)
        {
            using Report report = await Open(Report(Parameter("String"), Printed(false)));
            await P(report).SetValueAsync(value);
            string held = (string) await P(report).GetValueAsync();

            object read = value switch
            {
                Guid => Guid.Parse(held),
                TimeSpan => TimeSpan.Parse(held, CultureInfo.InvariantCulture),
                _ => DateTimeOffset.Parse(held, CultureInfo.InvariantCulture),
            };
            Assert.That(read, Is.EqualTo(value));
            if (value is DateTimeOffset moment)
                Assert.That(((DateTimeOffset) read).Offset, Is.EqualTo(moment.Offset));
        }

        [Test]
        public async Task SeveralValues_AreHeldAsTheirTexts([Values("Guid", "TimeSpan", "DateTimeOffset")] string kind, [Values("list", "array", "one value")] string given)
        {
            var (values, texts) = Pair(kind);
            object value = given switch { "list" => new ArrayList(values), "array" => values, _ => values[0] };
            string[] expected = given == "one value" ? texts.Take(1).ToArray() : texts;
            using Report report = await Open(Report(Parameter("String", true), Printed(true)));

            await report.RunGetData(new Hashtable { ["P"] = value });

            Assert.That(await P(report).GetValuesAsync(), Is.EqualTo(expected));
            Assert.That(await Print(report), Is.EqualTo(new[] { string.Join("|", expected) }));
        }

        /// <summary>A viewer shows the values with commas between them, and gives the text back.</summary>
        [Test]
        public async Task SeveralValues_AreReadBackFromOneText([Values("Guid", "TimeSpan", "DateTimeOffset")] string kind)
        {
            var (values, texts) = Pair(kind);
            using Report report = await Open(Report(Parameter("String", true), Printed(true)));
            await P(report).SetValuesAsync(new ArrayList(values));

            await P(report).SetValueAsync(string.Join(", ", (await P(report).GetValuesAsync()).Cast<string>()));

            Assert.That(await P(report).GetValuesAsync(), Is.EqualTo(texts));
        }

        /// <summary>
        /// A DateTime parameter holds the date and time the DateTimeOffset prints with, whatever the time zone of
        /// the machine, and no time zone.
        /// </summary>
        [Test]
        public async Task ADateTimeParameter_HoldsTheClockTimeOfADateTimeOffset([Values("-08:00", "+00:00", "+05:30", "+14:00")] string offset, [Values] bool several)
        {
            DateTimeOffset moment = Moment("2026-01-15T21:30:15.5" + offset);
            using Report report = await Open(Report(Parameter("DateTime", several), Text($"=Format(Parameters!P.Value{(several ? "(0)" : "")}, \"yyyy-MM-dd HH:mm:ss\")")));

            await report.RunGetData(new Hashtable { ["P"] = moment });

            var held = (DateTime) (several ? (await P(report).GetValuesAsync())[0] : await P(report).GetValueAsync());
            Assert.That(held, Is.EqualTo(new DateTime(2026, 1, 15, 21, 30, 15, 500)));
            Assert.That(held.Kind, Is.EqualTo(DateTimeKind.Unspecified));
            Assert.That(await Print(report), Is.EqualTo(new[] { "2026-01-15 21:30:15" }));
        }

        [Test]
        public async Task DefaultValuesOfAQuery_AreTaken([Values("Guid", "TimeSpan", "DateTimeOffset")] string kind, [Values] bool several)
        {
            var (values, texts) = Pair(kind);
            string parameter = Parameter("String", several, $"<DefaultValue>{FromQuery}</DefaultValue>");
            using Report report = await Open(Report(parameter, Printed(several), kind), values);

            await report.RunGetData(null);

            Assert.That(await Print(report), Is.EqualTo(new[] { several ? string.Join("|", texts) : texts[0] }));
        }

        [Test]
        public async Task ADefaultDateTimeOfAQuery_IsTheClockTimeOfADateTimeOffset([Values] bool several)
        {
            string parameter = Parameter("DateTime", several, $"<DefaultValue>{FromQuery}</DefaultValue>");
            using Report report = await Open(Report(parameter, Text("a"), "DateTimeOffset"), Moment("2026-01-15T09:00-08:00"));

            object held = several ? (await P(report).GetValuesAsync())[0] : await P(report).GetValueAsync();

            Assert.That(held, Is.EqualTo(new DateTime(2026, 1, 15, 9, 0, 0)));
        }

        /// <summary>A list filled by a query gives the value of the field, not the text the user picked.</summary>
        [Test]
        public async Task AValuePickedFromAQuerysList_IsTaken([Values("Guid", "TimeSpan", "DateTimeOffset")] string kind, [Values] bool several)
        {
            var (values, texts) = Pair(kind);
            string parameter = Parameter("String", several, $"<ValidValues>{FromQuery}</ValidValues>");
            using Report report = await Open(Report(parameter, Printed(several), kind), values);

            await P(report).SetValueAsync((await P(report).GetDisplayValuesAsync())[1]);
            await report.RunGetData(null);

            Assert.That(await Print(report), Is.EqualTo(new[] { texts[1] }));
        }

        private const string Calls = @"<Table Name=""T""><DataSetName>Data</DataSetName><TableColumns><TableColumn><Width>600pt</Width></TableColumn></TableColumns>
            <Details><TableRows><TableRow><Height>20pt</Height><TableCells><TableCell><ReportItems>
              <Subreport Name=""S""><ReportName>Sub</ReportName><Parameters><Parameter Name=""P""><Value>=Fields!A.Value</Value></Parameter></Parameters></Subreport>
            </ReportItems></TableCell></TableCells></TableRow></TableRows></Details></Table>";

        /// <summary>The parent passes a field, declared as its type, as Object or, without a TypeName, as String.</summary>
        [Test]
        public async Task ASubreport_TakesTheFieldOfEachRecord([Values("Guid", "TimeSpan", "DateTimeOffset")] string kind, [Values("the type", "Object", "String")] string declared, [Values] bool several)
        {
            var (values, texts) = Pair(kind);
            File.WriteAllText(Path.Combine(_folder, "Sub.rdl"), Report(Parameter("String", several), Printed(several)));
            using Report report = await Open(Report("", Calls, declared == "the type" ? kind : declared), values);

            await report.RunGetData(null);

            Assert.That(await Print(report), Is.EqualTo(texts));
        }

        [Test]
        public async Task ASubreportsDateTime_IsTheClockTimeOfADateTimeOffsetField([Values] bool several)
        {
            File.WriteAllText(Path.Combine(_folder, "Sub.rdl"), Report(Parameter("DateTime", several), Text($"=Format(Parameters!P.Value{(several ? "(0)" : "")}, \"yyyy-MM-dd HH:mm\")")));
            using Report report = await Open(Report("", Calls, "DateTimeOffset"), Pair("DateTimeOffset").Values);

            await report.RunGetData(null);

            Assert.That(await Print(report), Is.EqualTo(new[] { "2026-01-15 09:00", "2026-07-15 21:30" }));
        }

        /// <summary>What has no meaning as the parameter's type is still refused, and the message names both.</summary>
        [Test]
        public async Task AValueOfNoUseToTheType_IsRefused([Values] bool several)
        {
            foreach (var (type, value) in new (string, object)[] { ("DateTime", new TimeSpan(8, 30, 0)), ("DateTime", Id1), ("Integer", new TimeSpan(8, 30, 0)), ("Integer", Moment("2026-01-15T09:00Z")), ("Float", Id1), ("Boolean", Id1) })
            {
                using Report report = await Open(Report(Parameter(type, several), Text("a")));

                Assert.That(async () => await report.RunGetData(new Hashtable { ["P"] = value }),
                    Throws.ArgumentException.With.Message.StartsWith("Unable to convert '").And.Message.EndsWith(" for P"), $"{value.GetType().Name} as {type}");
            }
        }

        #region Filters

        private static string Filtered(string rdl, string op) => rdl.Replace("</Fields>", $@"</Fields>
    <Filters><Filter><FilterExpression>=Fields!A.Value</FilterExpression><Operator>{op}</Operator><FilterValues><FilterValue>=Parameters!P.Value</FilterValue></FilterValues></Filter></Filters>");

        // The first value of a type three times, the second once and one below them five times, so that the
        // number of records a filter keeps tells which they are.
        private static object[] Records(string kind)
        {
            object[] v = Pair(kind).Values;
            object low = kind switch { "Guid" => Guid.Empty, "TimeSpan" => TimeSpan.Zero, _ => Moment("2000-01-01T00:00Z") };
            return new[] { low, v[0], low, v[1], low, v[0], low, v[0], low };
        }

        private const string Kept = "=CountRows(\"Data\")";

        private static IEnumerable<TestCaseData> Filters()
        {
            foreach (var (kind, type) in new[] { ("Guid", "String"), ("TimeSpan", "String"), ("DateTimeOffset", "String"), ("DateTimeOffset", "DateTime") })
                foreach (var (op, kept) in new[] { ("Equal", "3"), ("NotEqual", "6"), ("GreaterThan", "1"), ("GreaterThanOrEqual", "4"), ("LessThan", "5"), ("LessThanOrEqual", "8"), ("In", "4") })
                    yield return new TestCaseData(kind, type, op, kept).SetArgDisplayNames(kind, type, op);
        }

        /// <summary>A field is compared with a parameter given a value of the field's type.</summary>
        [TestCaseSource(nameof(Filters))]
        public async Task AFilter_ComparesTheFieldWithTheParameter(string kind, string type, string op, string kept)
        {
            object[] v = Pair(kind).Values;
            using Report report = await Open(Filtered(Report(Parameter(type, op == "In"), Text(Kept), kind), op), Records(kind));

            await report.RunGetData(new Hashtable { ["P"] = op == "In" ? new ArrayList(v) : v[0] });

            Assert.That(await Print(report), Is.EqualTo(new[] { kept }));
        }

        /// <summary>The usual link of a subreport: its records are those with the value of the parent's record.</summary>
        [Test]
        public async Task ASubreportsFilter_KeepsTheRecordsOfItsParent([Values("Guid", "TimeSpan", "DateTimeOffset")] string kind, [Values] bool several)
        {
            File.WriteAllText(Path.Combine(_folder, "Sub.rdl"), Filtered(Report(Parameter("String", several), Text(Kept), kind), several ? "In" : "Equal"));
            using Report report = await Open(Report("", Calls, kind), Pair(kind).Values);
            report.SubreportDataRetrieval += (_, e) => e.Report.DataSets["Data"].SetData(Rows(Records(kind))).GetAwaiter().GetResult();

            await report.RunGetData(null);

            Assert.That(await Print(report), Is.EqualTo(new[] { "3", "1" }));
        }

        #endregion
    }
}
