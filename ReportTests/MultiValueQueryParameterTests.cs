using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using Microsoft.Data.Sqlite;
using NUnit.Framework;

namespace ReportTests
{
    // Multi-value parameters in a query: bound like any other, or written into the SQL for a provider that has no '@' parameters.
    [TestFixture]
    public class MultiValueQueryParameterTests
    {
        private const string ConnectionString = "Data Source=multi-value;Mode=Memory;Cache=Shared";
        private SqliteConnection _database;

        [OneTimeSetUp]
        public void CreateDatabase()
        {
            _database = new SqliteConnection(ConnectionString);
            _database.Open();
            using var command = _database.CreateCommand();
            command.CommandText = "CREATE TABLE Items (Id INTEGER, Name TEXT); INSERT INTO Items VALUES (1, 'one'), (2, 'two'), (3, 'it''s'), (4, '@Other'), (5, 'back\\\\slash'), (6, '\\\\'' OR 1=1 --');";
            command.ExecuteNonQuery();
            Register("MultiBound", false);
            Register("MultiText", true);
            Register("MySqlText", true);
        }

        private static void Register(string provider, bool replaceParameters)
        {
            if (RdlEngineConfig.SqlEntries == null)
                RdlEngineConfig.RdlEngineConfigInit();
            RdlEngineConfig.SqlEntries[provider] = new SqlConfigEntry(provider, null, typeof(SqliteConnection).FullName, typeof(SqliteConnection).Assembly, "", null) { ReplaceParameters = replaceParameters };
        }

        [OneTimeTearDown]
        public void Close() => _database.Dispose();

        private static async Task<string> RunAsync(string provider, string where, ArrayList names, string other = "zzz")
        {
            var parser = new RDLParser($"""
                <Report xmlns="http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition">
                  <DataSources><DataSource Name="DS"><ConnectionProperties><DataProvider>{provider}</DataProvider><ConnectString>{ConnectionString}</ConnectString></ConnectionProperties></DataSource></DataSources>
                  <DataSets><DataSet Name="Data"><Query><DataSourceName>DS</DataSourceName><CommandText>SELECT Id, Name FROM Items WHERE {where} ORDER BY Id</CommandText>
                    <QueryParameters><QueryParameter Name="@ItemName"><Value>=Parameters!ItemName.Value</Value></QueryParameter><QueryParameter Name="@Other"><Value>=Parameters!Other.Value</Value></QueryParameter></QueryParameters></Query>
                    <Fields><Field Name="Id"><DataField>Id</DataField></Field></Fields></DataSet></DataSets>
                  <ReportParameters><ReportParameter Name="ItemName"><DataType>String</DataType><MultiValue>true</MultiValue></ReportParameter><ReportParameter Name="Other"><DataType>String</DataType></ReportParameter></ReportParameters>
                  <Width>5in</Width><Body><Height>1in</Height><ReportItems><Table Name="T"><DataSetName>Data</DataSetName><TableColumns><TableColumn><Width>2in</Width></TableColumn></TableColumns>
                    <Details><TableRows><TableRow><Height>.2in</Height><TableCells><TableCell><ReportItems><Textbox Name="B"><Value>=Fields!Id.Value</Value></Textbox></ReportItems></TableCell></TableCells></TableRow></TableRows></Details></Table></ReportItems></Body>
                </Report>
                """);
            Report report = await parser.Parse();
            await report.RunGetData(new Dictionary<string, object> { ["ItemName"] = names, ["Other"] = other });
            using var output = new MemoryStreamGen();
            await report.RunRender(output, OutputPresentationType.CSV);
            return output.GetText().Replace("\"", "").Replace("\r", "").Trim().Replace("\n", ",");
        }

        [TestCase("MultiBound")]
        [TestCase("MultiText")]
        public async Task Rows_of_every_value(string provider)
        {
            Assert.That(await RunAsync(provider, "Name IN (@ItemName)", new ArrayList { "one", "it's" }), Is.EqualTo("1,3"));
            Assert.That(await RunAsync(provider, "Name IN (@ItemName) OR Name = @Other", new ArrayList { "one" }, "two"), Is.EqualTo("1,2"));
            Assert.That(await RunAsync(provider, "Name IN (@ItemName)", new ArrayList()), Is.Empty);
        }

        // Filled in one after the other, longest name first, the text put in for @ItemName was searched for @Other.
        [TestCase("MultiBound")]
        [TestCase("MultiText")]
        public async Task A_value_with_the_name_of_another_parameter_stays_a_value(string provider)
        {
            Assert.That(await RunAsync(provider, "Name IN (@ItemName) AND Id > 0", new ArrayList { "@Other" }, ") OR 1=1 --"), Is.EqualTo("4"));
        }

        [Test]
        public async Task More_values_than_a_database_binds()
        {
            var names = new ArrayList { "two" };
            for (int i = 0; i < 40_000; i++)
                names.Add("n" + i);
            Assert.That(await RunAsync("MultiBound", "Name IN (@ItemName)", names), Is.EqualTo("2"));
        }

        // SQLite has no escapes in a string, so it finds the row with two backslashes: what MySQL reads as one.
        [Test]
        public async Task A_backslash_stays_part_of_the_value_for_MySql()
        {
            const string breaksOut = @"\' OR 1=1 --";
            Assert.That(await RunAsync("MySqlText", "Name IN (@ItemName)", new ArrayList { @"back\slash", breaksOut }), Is.EqualTo("5,6"));
            Assert.That(await RunAsync("MySqlText", "Name = @Other", new ArrayList { "one" }, breaksOut), Is.EqualTo("6"));
            Assert.That(await RunAsync("MultiText", "Name = @Other", new ArrayList { "one" }, @"back\\slash"), Is.EqualTo("5"));
        }

        [TestCase("MySQL.NET", true)]
        [TestCase("MySqlConnector.MySqlConnection", true)]
        [TestCase("myodbc9w.dll", true)]
        [TestCase("libmaodbc.so", true)]
        [TestCase("msodbcsql18.dll", false)]
        [TestCase("psqlodbcw.so", false)]
        [TestCase(null, false)]
        public void Names_of_MySql_drivers(string name, bool expected) => Assert.That(Query.IsMySql(name), Is.EqualTo(expected));
    }
}
