#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using static ReportTests.PivotGroupOrderTests;
using Axis = ReportTests.PivotGroupOrderTests.Axis;

namespace ReportTests
{
    /// <summary>
    /// The records of one group of a pivot are those whose group expressions have the same values, not the same
    /// text, as in a table: times half a second apart are two groups, and 1.0 and 1.00 are one. For the row
    /// groups and the column groups of a 2005 Matrix and of a 2008 Tablix, both where the engine runs the Tablix
    /// itself and where it is rewritten into a Matrix.
    /// </summary>
    [TestFixture(Pivot.Matrix)]
    [TestFixture(Pivot.NativeTablix)]
    [TestFixture(Pivot.RewrittenTablix)]
    public class PivotGroupValuesTests
    {
        private const string A = "=Fields!A.Value";
        private const string B = "=Fields!B.Value";

        private readonly Pivot _pivot;

        public PivotGroupValuesTests(Pivot pivot) => _pivot = pivot;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        /// <summary>A group is labelled with its level, its first record's Id and how many records it holds: "0a x2".</summary>
        private static string Counted(string rdl) =>
            rdl.Replace("Fields!Id.Value<", "Fields!Id.Value &amp; &quot; x&quot; &amp; CountRows()<");

        private Task<string[]> PivotGroups(Axis axis, string typeA, string typeB, string sort, IEnumerable<Record> records, params string[][] groups)
        {
            string rdl = _pivot == Pivot.Matrix ? Report("2005", typeA, typeB, Matrix(axis, sort, groups)) : Report("2008", typeA, typeB, Tablix(axis, sort, groups));
            return Labels(Counted(rdl), _pivot != Pivot.RewrittenTablix, _pivot == Pivot.NativeTablix ? typeof(TablixPivot) : typeof(Matrix), axis, records);
        }

        private static Task<string[]> TableGroups(string type, IEnumerable<Record> records) =>
            Labels(Counted(Report("2005", type, "String", Table(new[] { A }))), false, typeof(Table), Axis.Rows, records);

        // The records are a, b, c and so on.
        private static Record[] Letters(params object[] values) => values.Select((v, i) => new Record(v, null, ((char)('a' + i)).ToString())).ToArray();

        private static DateTime Time(double seconds) => new DateTime(2026, 3, 1, 10, 0, 0).AddSeconds(seconds);

        private static IEnumerable<TestCaseData> Values()
        {
            var cases = new List<TestCaseData>();
            void Case(string name, string type, object[] values, params string[] expected)
            {
                foreach (Axis axis in Enum.GetValues<Axis>())
                    cases.Add(new TestCaseData(axis, type, Letters(values), expected).SetArgDisplayNames(axis.ToString(), name));
            }

            Case("times within a second", "DateTime", new object[] { Time(0), Time(0.5), Time(0), Time(1) }, "0a x2", "0b x1", "0d x1");
            Case("times a tick apart", "DateTime", new object[] { Time(0).AddTicks(1), Time(0) }, "0b x1", "0a x1");
            Case("times and a null", "DateTime", new object[] { Time(0.5), null, Time(0), null }, "0b x2", "0c x1", "0a x1");
            Case("decimals of another scale", "Decimal", new object[] { 1.0m, 2m, 1.00m, 1m, 2.000m }, "0a x3", "0b x2");
            Case("decimals of another value", "Decimal", new object[] { 1.01m, 1.0m, 1.010m }, "0b x1", "0a x2");
            Case("zero and negative zero", "Double", new object[] { 0.0, -0.0, 1.5 }, "0a x2", "0c x1");
            // As they always were
            Case("null numbers", "Int32", new object[] { null, 5, null }, "0a x2", "0b x1");
            Case("doubles that differ in the last digit", "Double", new object[] { 0.3, 0.1 + 0.2, 0.3 }, "0a x2", "0b x1");
            Case("long numbers", "Int64", new object[] { 9007199254740993, 9007199254740992, 9007199254740993 }, "0b x1", "0a x2");
            Case("text", "String", new object[] { "1.0", "1.00", "1.0" }, "0a x2", "0b x1");
            return cases;
        }

        [TestCaseSource(nameof(Values))]
        public async Task RecordsOfOneValue_AreOneGroup_AsInATable(Axis axis, string type, object records, string[] expected)
        {
            var data = (Record[])records;
            Assert.That(await TableGroups(type, data), Is.EqualTo(expected), "the table");
            Assert.That(await PivotGroups(axis, type, "String", null, data, new[] { A }), Is.EqualTo(expected), "the pivot");
        }

        [Test]
        public async Task DatesACenturyApart_AreTwoGroups_WhereTheYearIsWrittenInTwoDigits([Values] Axis axis)
        {
            CultureInfo saved = CultureInfo.CurrentCulture;
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.DateTimeFormat.ShortDatePattern = "dd/MM/yy";
            CultureInfo.CurrentCulture = culture;
            try
            {
                Assert.That(await PivotGroups(axis, "DateTime", "String", null, Letters(new DateTime(2026, 3, 1), new DateTime(1926, 3, 1)), new[] { A }),
                    Is.EqualTo(new[] { "0b x1", "0a x1" }));
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
            }
        }

        [Test]
        public async Task TheCellsTotalTheRecordsOfTheirGroupAlone([Values] Axis axis)
        {
            string cells(string rdl) => rdl.Replace(Text("Cell", "-"), Text("Cell", "=Sum(Fields!B.Value)"));
            var data = new[] { new Record(Time(0), 1, "a"), new Record(Time(0.5), 20, "b"), new Record(Time(0), 300, "c") };
            string rdl = _pivot == Pivot.Matrix
                ? Report("2005", "DateTime", "Int32", cells(Matrix(axis, null, new[] { A })))
                : Report("2008", "DateTime", "Int32", cells(Tablix(axis, null, new[] { A })));

            Assert.That(await Labels(rdl, _pivot != Pivot.RewrittenTablix, _pivot == Pivot.NativeTablix ? typeof(TablixPivot) : typeof(Matrix), axis, data),
                Is.EqualTo(new[] { "0a", "301", "0b", "20" }));
        }

        [Test]
        public async Task AGroupOnSeveralExpressions_HoldsTheRecordsThatHaveAllItsValues([Values] Axis axis)
        {
            var data = new[] { new Record(1.0m, Time(0), "a"), new Record(1.00m, Time(0.5), "b"), new Record(1m, Time(0), "c"), new Record(2m, Time(0), "d") };

            Assert.That(await PivotGroups(axis, "Decimal", "DateTime", null, data, new[] { A, B }), Is.EqualTo(new[] { "0a x2", "0b x1", "0d x1" }));
            Assert.That(await PivotGroups(axis, "Decimal", "DateTime", null, data, new[] { B, A }), Is.EqualTo(new[] { "0a x2", "0d x1", "0b x1" }));
        }

        [Test]
        public async Task AGroupInsideAGroup_IsFormedInEach([Values] Axis axis)
        {
            var data = new[] { new Record(1.0m, Time(0), "a"), new Record(2m, Time(0), "b"), new Record(1.00m, Time(0.5), "c"), new Record(1m, Time(0), "d") };

            string[] labels = await PivotGroups(axis, "Decimal", "DateTime", null, data, new[] { A }, new[] { B });

            Assert.That(labels.Where(l => l[0] == '0').ToArray(), Is.EqualTo(new[] { "0a x3", "0b x1" }));
            Assert.That(labels.Where(l => l[0] == '1').ToArray(), Is.EqualTo(new[] { "1a x2", "1c x1", "1b x1" }));
        }

        [Test]
        public async Task SortedGroups_AreFormedAlike([Values] Axis axis)
        {
            var data = new[] { new Record(Time(0), 2, "a"), new Record(Time(0.5), 1, "b"), new Record(Time(0), 2, "c") };

            Assert.That(await PivotGroups(axis, "DateTime", "Int32", B, data, new[] { A }), Is.EqualTo(new[] { "0b x1", "0a x2" }));
        }

        [Test]
        public async Task ACalculatedValue_IsComparedAsItIs([Values] Axis axis)
        {
            var data = Letters(1.0m, 1.00m, 3m);

            Assert.That(await PivotGroups(axis, "Decimal", "String", null, data, new[] { "=Fields!A.Value * 1.0" }), Is.EqualTo(new[] { "0a x2", "0c x1" }));
            // A report that wants the times of a second in one group says so.
            Assert.That(await PivotGroups(axis, "DateTime", "String", null, Letters(Time(0), Time(0.5), Time(1)), new[] { "=Format(Fields!A.Value, &quot;HH:mm:ss&quot;)" }),
                Is.EqualTo(new[] { "0a x2", "0c x1" }));
        }

        /// <summary>A table has two groups here. In a pivot both print as a blank heading, and have always been one.</summary>
        [Test]
        public async Task ANullAndAnEmptyText_AreOneGroup_AsTheyAlwaysWere([Values] Axis axis)
        {
            Assert.That(await PivotGroups(axis, "String", "String", null, Letters("x", null, "", null), new[] { A }), Is.EqualTo(new[] { "0b x3", "0a x1" }));
            Assert.That(await PivotGroups(axis, "String", "String", null, Letters("", "x", null), new[] { A }), Is.EqualTo(new[] { "0a x2", "0b x1" }));

            var several = new[] { new Record(null, "x", "a"), new Record("", "x", "b"), new Record("x", null, "c"), new Record("x", "", "d") };
            Assert.That(await PivotGroups(axis, "String", "String", null, several, new[] { A, B }), Is.EqualTo(new[] { "0a x2", "0c x2" }));

            // A report that wants them apart says so.
            Assert.That(await PivotGroups(axis, "String", "String", null, Letters("x", null, "", null), new[] { A, "=IsNothing(Fields!A.Value)" }), Is.EqualTo(new[] { "0b x2", "0c x1", "0a x1" }));
        }

        [Test]
        public async Task ValuesOfSeveralTypes_AreComparedAsText_AsTheyAlwaysWere([Values] Axis axis)
        {
            // A JSON column holds longs where the number is whole and doubles where it is not.
            Assert.That(await PivotGroups(axis, "Double", "String", null, Letters(10L, 10.0, 9.5, 9L), new[] { A }), Is.EqualTo(new[] { "0d x1", "0c x1", "0a x2" }));
            Assert.That(await PivotGroups(axis, "Object", "String", null, Letters("10", 10, "x"), new[] { A }), Is.EqualTo(new[] { "0a x2", "0c x1" }));
        }
    }
}
#endif
