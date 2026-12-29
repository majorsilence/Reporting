using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Reporting.Data;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlDesign;
using NUnit.Framework;

namespace RdlDesign.Tests
{
    // The designer's questions to a provider that cannot answer without waiting, as in a browser.
    [TestFixture]
    public class RemoteDataProviderTests
    {
        private const string Provider = "RemoteTest";
        private readonly List<string> _sent = new();

        [SetUp]
        public void Register()
        {
            _sent.Clear();
            RdlEngineConfig.RegisterDataProvider(Provider, cs => new RemoteConnection(cs, async (request, cancellation) =>
            {
                await Task.Yield();
                _sent.Add(request);
                return request.Contains("\"tables\":true")
                    ? """{"columns":[{"name":"name","type":"String"}],"rows":[["Sales"],["Regions"]]}"""
                    : """{"columns":[{"name":"Region","type":"String"},{"name":"Amount","type":"Decimal"}],"rows":[["East","1.50"]]}""";
            }), RemoteConnection.ListTables);
        }

        [Test]
        public async Task Tables_are_listed()
        {
            var tables = await DesignerUtility.GetSchemaInfoAsync(Provider, "connection=Sales");
            Assert.That(tables.Select(t => t.Name), Is.EqualTo(new[] { "Sales", "Regions" }));
        }

        [Test]
        public async Task Columns_are_asked_for_without_the_rows()
        {
            var columns = await DesignerUtility.GetSqlColumnsAsync(Provider, "connection=Sales", "SELECT * FROM Sales", null);
            Assert.That(columns.Select(c => (c.Name, c.DataType)), Is.EqualTo(new[] { ("Region", typeof(string)), ("Amount", typeof(decimal)) }));
            Assert.That(_sent.Single(), Does.Contain("\"schemaOnly\":true"));
        }

        [Test]
        public async Task Rows_are_read()
        {
            var table = new DataTable();
            table.Columns.Add("Amount", typeof(string));
            await DesignerUtility.GetSqlDataAsync(Provider, "connection=Sales", "SELECT * FROM Sales", null, table);
            Assert.That(table.Rows.Cast<DataRow>().Select(r => r[0]), Has.Exactly(1).Items);
        }

        [Test]
        public async Task Testing_a_connection_asks_the_server()
        {
            Assert.That(await DesignerUtility.TestConnectionAsync(Provider, "connection=Sales", null), Is.True);
            Assert.That(_sent, Has.Count.EqualTo(1));
        }
    }
}
