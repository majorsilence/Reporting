using System.Data;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using Majorsilence.Reporting.Data;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.WebDesigner;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace WebDesigner.Tests;

// The server side of the data provider Remote, with the provider itself calling it.
[TestFixture]
public class ReportQueryEndpointsTests
{
    private const string ConnectionString = "Data Source=report-queries;Mode=Memory;Cache=Shared";
    private SqliteConnection _database = null!;     // the database exists while this is open
    private WebApplication _app = null!;
    private Uri _endpoint = null!;
    private HttpClient _anyone = null!, _clerk = null!, _manager = null!;

    [OneTimeSetUp]
    public async Task StartServer()
    {
        _database = new SqliteConnection(ConnectionString);
        _database.Open();
        Run("""
            CREATE TABLE Sales (Id INTEGER, Region TEXT, Amount REAL, Note TEXT);
            INSERT INTO Sales VALUES (1, 'East', 120.5, NULL), (2, 'West', 80, 'a "quoted" note'), (3, 'East', 9.25, 'é');
            """);
        RdlEngineConfig.RegisterDataProvider("TestSqlite", cs => new SqliteConnection(cs), "SELECT name FROM sqlite_master WHERE type = 'table'");

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, HeaderSignIn>("Test", null);
        builder.Services.AddAuthorization(o => o.AddPolicy("Managers", p => p.RequireUserName("manager")));
        builder.Services.AddReportQueries(o =>
        {
            o.MaxRows = 100;
            o.Timeout = TimeSpan.FromSeconds(2);
            o.Connections["Sales"] = new ReportQueryConnection { DataProvider = "TestSqlite", ConnectionString = ConnectionString };
            o.Connections["Payroll"] = new ReportQueryConnection { DataProvider = "TestSqlite", ConnectionString = ConnectionString, Policy = "Managers" };
            o.Connections["Broken"] = new ReportQueryConnection { DataProvider = "TestSqlite", ConnectionString = "Data Source=/nowhere/secret-place.db;Mode=ReadOnly" };
        });
        _app = builder.Build();
        _app.MapReportQueries();
        await _app.StartAsync();
        _endpoint = new Uri(_app.Urls.First() + "/report-queries");
        _anyone = new HttpClient();
        _clerk = SignedIn("clerk");
        _manager = SignedIn("manager");
    }

    [OneTimeTearDown]
    public async Task StopServer()
    {
        _anyone.Dispose();
        _clerk.Dispose();
        _manager.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
        _database.Dispose();
    }

    private static HttpClient SignedIn(string user) => new() { DefaultRequestHeaders = { Authorization = new AuthenticationHeaderValue("Test", user) } };

    private sealed class HeaderSignIn(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(
            AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var header) && header.Parameter is { } user
                ? AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, user)], "Test")), "Test"))
                : AuthenticateResult.NoResult());
    }

    private void Run(string sql)
    {
        using var command = _database.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private async Task<IDataReader> QueryAsync(HttpClient client, string sql, string connection = "connection=Sales",
        CommandBehavior behavior = CommandBehavior.SingleResult, params (string Name, object? Value)[] parameters)
    {
        using var remote = new RemoteConnection(connection, client, _endpoint);
        IDbCommand command = remote.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            IDbDataParameter parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }
        return await ((IAsyncDataCommand)command).ExecuteReaderAsync(behavior);
    }

    private string Refusal(HttpClient client, string sql, string connection = "connection=Sales") =>
        Assert.ThrowsAsync<DataException>(() => QueryAsync(client, sql, connection))!.Message;

    [Test]
    public async Task Rows_arrive_with_their_types_and_nulls()
    {
        using IDataReader rows = await QueryAsync(_clerk, "SELECT Id, Region, Amount, Note FROM Sales ORDER BY Id");
        Assert.That(Enumerable.Range(0, 4).Select(rows.GetFieldType), Is.EqualTo(new[] { typeof(long), typeof(string), typeof(double), typeof(string) }));
        rows.Read();
        Assert.That(rows["Amount"], Is.EqualTo(120.5));
        Assert.That(rows["Note"], Is.EqualTo(DBNull.Value));
        rows.Read();
        Assert.That(rows["Note"], Is.EqualTo("a \"quoted\" note"));
        rows.Read();
        Assert.That(rows["Note"], Is.EqualTo("é"));
        Assert.That(rows.Read(), Is.False);
    }

    [Test]
    public async Task A_column_whose_type_changes_between_rows_keeps_its_values()
    {
        using IDataReader rows = await QueryAsync(_clerk, "SELECT 1 AS N, 1 AS T UNION ALL SELECT 2.5, 'two'");
        rows.Read();
        Assert.That((rows["N"], rows["T"]), Is.EqualTo((1.0, "1")));
        rows.Read();
        Assert.That((rows["N"], rows["T"]), Is.EqualTo((2.5, "two")));
    }

    [Test]
    public async Task Parameters_are_bound_and_never_part_of_the_query()
    {
        const string sql = "SELECT COUNT(*) AS N FROM Sales WHERE Region = @Region";
        async Task<object> Count(object? region)
        {
            using IDataReader rows = await QueryAsync(_clerk, sql, parameters: ("@Region", region));
            rows.Read();
            return rows["N"];
        }
        Assert.That(await Count("East"), Is.EqualTo(2));
        Assert.That(await Count("x' OR '1'='1"), Is.EqualTo(0));
        Assert.That(await Count(DBNull.Value), Is.EqualTo(0));
    }

    [Test]
    public void Every_type_survives_the_trip()
    {
        object[] values =
        {
            "text", true, (byte)7, (short)-7, 7, 7L, 1.1f, 0.1 + 0.2, 1234567890.123456789m, new DateTime(2026, 12, 24, 1, 2, 3, DateTimeKind.Unspecified).AddTicks(1),
            new DateTimeOffset(2026, 12, 24, 1, 2, 3, TimeSpan.FromHours(-3.5)), TimeSpan.FromSeconds(1.5), Guid.NewGuid(), new byte[] { 0, 255 },
        };
        foreach (object value in values)
            Assert.That(RemoteValue.Parse(RemoteValue.NameOf(value.GetType()), RemoteValue.Format(value)), Is.EqualTo(value).And.TypeOf(value.GetType()));
    }

    [Test]
    public async Task Only_the_columns_when_asked_for_the_schema()
    {
        using IDataReader rows = await QueryAsync(_clerk, "SELECT Id, Region FROM Sales", behavior: CommandBehavior.SchemaOnly);
        Assert.That((rows.FieldCount, rows.GetName(1), rows.Read()), Is.EqualTo((2, "Region", false)));
    }

    [Test]
    public async Task Tables_and_a_connection_test()
    {
        using (IDataReader tables = await QueryAsync(_clerk, RemoteConnection.ListTables))
        {
            Assert.That(tables.Read(), Is.True);
            Assert.That(tables[0], Is.EqualTo("Sales"));
        }
        await new RemoteConnection("connection=sales", _clerk, _endpoint).OpenAsync();
        Assert.ThrowsAsync<DataException>(() => new RemoteConnection("connection=Broken", _clerk, _endpoint).OpenAsync());
    }

    [Test]
    public void Who_is_not_signed_in_is_refused() => Assert.That(Refusal(_anyone, "SELECT 1"), Does.Contain("401"));

    [Test]
    public async Task A_connections_policy_decides_who_may_use_it()
    {
        Assert.That(Refusal(_clerk, "SELECT 1", "connection=Payroll"), Does.Contain("may not use"));
        using IDataReader rows = await QueryAsync(_manager, "SELECT 1", "connection=Payroll");
        Assert.That(rows.Read(), Is.True);
    }

    [Test]
    public void An_unknown_connection_is_refused_and_a_connection_string_is_not_taken()
    {
        Assert.That(Refusal(_clerk, "SELECT 1", "connection=Other"), Does.Contain("no connection 'Other'"));
        Assert.ThrowsAsync<ArgumentException>(() => QueryAsync(_clerk, "SELECT 1", ConnectionString));
    }

    [Test]
    public void What_is_over_the_limits_is_refused()
    {
        const string endless = "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n{0}) SELECT {1} FROM n";
        Assert.That(Refusal(_clerk, string.Format(endless, "", "i")), Does.Contain("more than 100 rows"));
        // About 10 s of work in one step, which SQLite does not break off.
        Assert.That(Refusal(_clerk, string.Format(endless, " WHERE i < 60000000", "COUNT(*)")), Does.Contain("longer than 2 seconds"));
    }

    [Test]
    public void A_connection_that_does_not_open_does_not_say_why()
    {
        string refusal = Refusal(_clerk, "SELECT 1", "connection=Broken");
        Assert.That(refusal, Does.Contain("cannot open").And.Not.Contain("secret-place"));
        Assert.That(Refusal(_clerk, "SELECT nothing FROM Sales"), Does.Contain("nothing"), "a mistake in the query is told");
    }

    [Test]
    public async Task Only_JSON_is_taken()
    {
        const string query = """{"connection":"Sales","commandText":"SELECT 1"}""";
        using var text = await _clerk.PostAsync(_endpoint, new StringContent(query, Encoding.UTF8, "text/plain"));
        Assert.That(text.StatusCode, Is.EqualTo(HttpStatusCode.UnsupportedMediaType));
        foreach (string wrong in new[] { "{", "[]", "{}", """{"connection":"Sales","parameters":[{"name":"a","type":"Object","value":"1"}]}""" })
        {
            using var response = await _clerk.PostAsync(_endpoint, new StringContent(wrong, Encoding.UTF8, "application/json"));
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), wrong);
        }
    }

    [Test]
    public async Task A_report_runs_with_its_data_and_parameter()
    {
        RdlEngineConfig.RegisterDataProvider("Remote", cs => new RemoteConnection(cs, _clerk, _endpoint), RemoteConnection.ListTables);
        var parser = new RDLParser("""
            <Report xmlns="http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition">
              <DataSources><DataSource Name="DS"><ConnectionProperties><DataProvider>Remote</DataProvider><ConnectString>connection=Sales</ConnectString></ConnectionProperties></DataSource></DataSources>
              <DataSets><DataSet Name="Data">
                <Query><DataSourceName>DS</DataSourceName><CommandText>SELECT Region, Amount FROM Sales WHERE Region = @Region</CommandText>
                  <QueryParameters><QueryParameter Name="@Region"><Value>=Parameters!Region.Value</Value></QueryParameter></QueryParameters></Query>
                <Fields><Field Name="Region"><DataField>Region</DataField></Field><Field Name="Amount"><DataField>Amount</DataField></Field></Fields>
              </DataSet></DataSets>
              <ReportParameters><ReportParameter Name="Region"><DataType>String</DataType><DefaultValue><Values><Value>West</Value></Values></DefaultValue></ReportParameter></ReportParameters>
              <Width>5in</Width>
              <Body><Height>1in</Height><ReportItems><Table Name="T"><DataSetName>Data</DataSetName>
                <TableColumns><TableColumn><Width>2in</Width></TableColumn></TableColumns>
                <Details><TableRows><TableRow><Height>.2in</Height><TableCells><TableCell><ReportItems>
                  <Textbox Name="B"><Value>=Fields!Region.Value + ":" + Format(Fields!Amount.Value, "0.00")</Value></Textbox>
                </ReportItems></TableCell></TableCells></TableRow></TableRows></Details></Table></ReportItems></Body>
            </Report>
            """);
        Report report = await parser.Parse();
        Assert.That(report.ErrorItems, Is.Null.Or.Empty);
        await report.RunGetData(new Dictionary<string, object> { ["Region"] = "East" });
        using var output = new MemoryStreamGen();
        await report.RunRender(output, OutputPresentationType.CSV);
        Assert.That(output.GetText(), Does.Contain("East:120.50").And.Contain("East:9.25").And.Not.Contain("West"));
    }
}
