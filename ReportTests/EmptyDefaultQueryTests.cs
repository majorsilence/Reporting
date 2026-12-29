using Majorsilence.Reporting.Rdl;
using Microsoft.Data.Sqlite;
using NUnit.Framework;
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A parameter whose default value is read by a query has no value when the query returns no row, or a null
    /// in its first row: it does what a parameter without a default does. Reading it threw an exception.
    /// </summary>
    [TestFixture]
    public class EmptyDefaultQueryTests
    {
        private string _folder;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), $"rdl-empty-default-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_folder);
        }

        [TearDown]
        public void TearDown()
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(_folder, recursive: true); }
            catch (IOException) { }
        }

        private const string NoRow = "SELECT 'x' AS V WHERE 1 = 0";
        private const string NullRow = "SELECT NULL AS V UNION ALL SELECT NULL";

        private static string DataSet(string name, string field, string sql, string more = "", string filters = "") => $@"<DataSet Name=""{name}"">
    <Query><DataSourceName>D</DataSourceName><CommandText>{sql}</CommandText>{more}</Query>
    <Fields><Field Name=""{field}""><DataField>{field}</DataField><TypeName>String</TypeName></Field></Fields>{filters}</DataSet>";

        private static string Text(string name, int top, string value) =>
            $@"<Textbox Name=""{name}""><Top>{top}pt</Top><Height>10pt</Height><Width>400pt</Width><Value>{value}</Value></Textbox>";

        // The parameter in a text, in IsNothing, bound to a query and in a filter. defaultSql is null for a parameter
        // without a default.
        private async Task<Report> Open(string type, string defaultSql, string otherDefault = "")
        {
            string fallback = defaultSql == null ? otherDefault : "<DefaultValue><DataSetReference><DataSetName>Defaults</DataSetName><ValueField>V</ValueField></DataSetReference></DefaultValue>";
            string bound = "<QueryParameters><QueryParameter Name=\"P\"><Value>=Parameters!P.Value</Value></QueryParameter></QueryParameters>";
            string filter = "<Filters><Filter><FilterExpression>=Fields!F.Value</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>=Parameters!P.Value</FilterValue></FilterValues></Filter></Filters>";
            string rdl = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>600pt</Width><PageHeight>1000pt</PageHeight><PageWidth>800pt</PageWidth>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>Microsoft.Data.Sqlite</DataProvider><ConnectString>Data Source={Path.Combine(_folder, "d.db")}</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets>
    {DataSet("Bound", "B", "SELECT CASE WHEN @P IS NULL THEN 'null' ELSE typeof(@P) || ' ' || @P END AS B", bound)}
    {DataSet("Filtered", "F", "SELECT 'a' AS F UNION ALL SELECT 'b' UNION ALL SELECT NULL", "", filter)}
    {DataSet("Defaults", "V", defaultSql ?? NoRow)}
  </DataSets>
  <ReportParameters><ReportParameter Name=""P""><DataType>{type}</DataType><Prompt>P</Prompt>{fallback}</ReportParameter></ReportParameters>
  <Body><Height>100pt</Height><ReportItems>
    {Text("T1", 0, "=Parameters!P.Value")}
    {Text("T2", 20, "=\"nothing \" &amp; IsNothing(Parameters!P.Value)")}
    {Text("T3", 40, "=\"query \" &amp; First(Fields!B.Value, \"Bound\")")}
    {Text("T4", 60, "=\"kept \" &amp; CountRows(\"Filtered\")")}
  </ReportItems></Body>
</Report>";
            Report report = await new RDLParser(rdl) { Folder = _folder }.Parse();
            report.Folder = _folder;
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4), Errors(report));
            return report;
        }

        private static string Errors(Report report) => string.Join("\n", report.ErrorItems?.Cast<object>() ?? Array.Empty<object>());

        private static UserReportParameter P(Report report) => report.UserReportParameters.Cast<UserReportParameter>().Single();

        private static async Task<string> Print(Report report, IDictionary given = null)
        {
            await report.RunGetData(given);
            var texts = (await report.BuildPages()).Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>().OrderBy(t => t.Y).Select(t => t.Text).ToArray();
            return string.Join(", ", texts) + (report.ErrorMaxSeverity > 0 ? "\n" + Errors(report) : "");
        }

        [Test]
        public async Task TheParameter_HasNoValue([Values("String", "DateTime", "Integer", "Float", "Decimal", "Boolean")] string type, [Values(NoRow, NullRow)] string sql)
        {
            using Report report = await Open(type, sql);

            Assert.That(await P(report).GetValueAsync(), Is.Null);
        }

        [Test]
        public async Task TheReport_PrintsAsWithoutADefault([Values("String", "DateTime", "Integer", "Float", "Decimal", "Boolean")] string type, [Values(NoRow, NullRow)] string sql)
        {
            using Report without = await Open(type, null);
            using Report report = await Open(type, sql);

            string printed = await Print(report);

            Assert.That(printed, Is.EqualTo(", nothing True, query null, kept 1"));
            Assert.That(printed, Is.EqualTo(await Print(without)));
        }

        /// <summary>A default that is an expression, not a query, and gives nothing.</summary>
        [Test]
        public async Task ADefaultOfNothing_IsNoValue([Values("String", "DateTime", "Integer")] string type)
        {
            using Report report = await Open(type, null, "<DefaultValue><Values><Value>=Nothing</Value></Values></DefaultValue>");

            Assert.That(await Print(report), Is.EqualTo(", nothing True, query null, kept 1"));
        }

        [Test]
        public async Task AValueOfTheCaller_IsUsed([Values(NoRow, NullRow)] string sql)
        {
            using Report report = await Open("String", sql);

            Assert.That(await Print(report, new Hashtable { ["P"] = "a" }), Is.EqualTo("a, nothing False, query text a, kept 1"));
        }

        [TestCase("SELECT 'b' AS V UNION ALL SELECT 'a'", "b", TestName = "TheFirstRow_IsTheDefault")]
        [TestCase("SELECT 'b' AS V UNION ALL SELECT NULL", "b", TestName = "TheFirstRow_IsTheDefault_ANullAfterIt")]
        public async Task TheFirstRow_IsTheDefault(string sql, string value)
        {
            using Report report = await Open("String", sql);

            Assert.That(await Print(report), Is.EqualTo($"{value}, nothing False, query text {value}, kept 1"));
        }
    }
}
