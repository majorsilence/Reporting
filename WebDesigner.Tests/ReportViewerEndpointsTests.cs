using System.Collections;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Majorsilence.Reporting.Data;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.WebDesigner;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace WebDesigner.Tests;

// The server side of the report viewer in a browser, with the report engine doing the viewer's part.
[TestFixture]
public class ReportViewerEndpointsTests
{
    private const string ConnectionString = "Data Source=report-viewer;Mode=Memory;Cache=Shared";
    private SqliteConnection _database = null!;     // the database exists while this is open
    private WebApplication _app = null!;
    private string _url = null!;
    private HttpClient _anyone = null!, _ann = null!, _bob = null!;
    private readonly Dictionary<string, string> _reports = new();
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
    private string _folder = null!;       // has the folder of the reports, and a picture beside it

    [OneTimeSetUp]
    public async Task StartServer()
    {
        _database = new SqliteConnection(ConnectionString);
        _database.Open();
        using (var command = _database.CreateCommand())
        {
            command.CommandText = """
                CREATE TABLE Sales (Id INTEGER, Region TEXT, Amount REAL, Seller TEXT);
                INSERT INTO Sales VALUES (1, 'East', 120.5, 'ann'), (2, 'West', 80, 'bob'), (3, 'North', 9.25, 'ann'), (4, 'Ea''st', 1, 'bob');
                """;
            command.ExecuteNonQuery();
        }
        RdlEngineConfig.RegisterDataProvider("ViewerSqlite", cs => new SqliteConnection(cs));

        _reports["Sales"] = Report("""SELECT Region, Amount, Seller FROM Sales WHERE Region IN (@Region) AND Amount >= @Least /* secret-sql */""",
            Parameter("@Region", "=Parameters!Region.Value") + Parameter("@Least", "=Parameters(\"Least\").Value"),
            body: """<Subreport Name="S"><Top>1in</Top><ReportName>Mine</ReportName></Subreport>""");
        _reports["Mine"] = Report("SELECT Region, Amount, Seller FROM Sales WHERE Seller = @User", Parameter("@User", "=User!UserID"));
        _reports["All"] = Report("SELECT Region, Amount, Seller FROM Sales, (WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 50) SELECT i FROM n)");
        _reports["Slow"] = Report("WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 60000000) SELECT 'x' AS Region, COUNT(*) AS Amount, '' AS Seller FROM n");
        _reports["Broken"] = Report("SELECT Region, Amount, Seller FROM Nothing_secret_table");
        _reports["Away"] = Report("SELECT Region, Amount, Seller FROM Sales").Replace(ConnectionString, "Data Source=/nowhere/secret-place.db;Mode=ReadOnly");
        foreach (string connection in new[] { "Shop", "Payroll", "Open" })
            _reports["Named " + connection] = Report("SELECT Region, Amount, Seller FROM Sales").Replace("ViewerSqlite", "Remote").Replace(ConnectionString, "connection=" + connection);
        _reports["Not a report"] = "<html/>";

        _folder = Directory.CreateTempSubdirectory("report-viewer-").FullName;
        Directory.CreateDirectory(Path.Combine(_folder, "Reports", "sub"));
        foreach (string file in new[] { "outside.png", "Reports/logo.png", "Reports/logo.txt", "Reports/sub/logo.png" })
            File.WriteAllBytes(Path.Combine(_folder, file), Png);
        File.WriteAllText(Path.Combine(_folder, "Reports", "text.png"), "secret text");

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, HeaderSignIn>("Test", null);
        builder.Services.AddAuthorization(o => o.AddPolicy("Bobs", p => p.RequireUserName("bob")));
        builder.Services.AddReportQueries(o =>
        {
            ReportQueryConnection Connection(string? policy, bool open = false) => new() { DataProvider = "ViewerSqlite", ConnectionString = ConnectionString, Policy = policy, OpenToReports = open };
            o.Connections["Shop"] = Connection(null);
            o.Connections["Payroll"] = Connection("Bobs");
            o.Connections["Open"] = Connection("Bobs", true);
        });
        builder.Services.AddReportViewer(o =>
        {
            o.ReportsFolder = Path.Combine(_folder, "Reports");
            o.MaxRows = 100;
            o.Timeout = TimeSpan.FromSeconds(2);
            o.FindReport = (name, context) => Task.FromResult(
                name == "Mine" && context.User.Identity!.Name == "eve" ? null : _reports.GetValueOrDefault(name));
        });
        _app = builder.Build();
        _app.MapReportViewer();
        await _app.StartAsync();
        _url = _app.Urls.First() + "/report-viewer";
        _anyone = new HttpClient();
        _ann = SignedIn("ann");
        _bob = SignedIn("bob");
    }

    [OneTimeTearDown]
    public async Task StopServer()
    {
        _anyone.Dispose();
        _ann.Dispose();
        _bob.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
        _database.Dispose();
        Directory.Delete(_folder, true);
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

    private static string Parameter(string name, string value) =>
        $"""<QueryParameter Name="{name}"><Value>{value}</Value></QueryParameter>""";

    private static string Report(string sql, string queryParameters = "", string body = "") => $"""
        <Report xmlns="http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition">
          <!-- was: SELECT secret-comment -->
          <DataSources><DataSource Name="DS"><ConnectionProperties><DataProvider>ViewerSqlite</DataProvider><ConnectString>{ConnectionString}</ConnectString></ConnectionProperties></DataSource></DataSources>
          <DataSets><DataSet Name="Data">
            <Query><DataSourceName>DS</DataSourceName><CommandText>{WebUtility.HtmlEncode(sql)}</CommandText>{(queryParameters == "" ? "" : $"<QueryParameters>{queryParameters}</QueryParameters>")}</Query>
            <Fields><Field Name="Region"><DataField>Region</DataField></Field><Field Name="Amount"><DataField>Amount</DataField></Field><Field Name="Seller"><DataField>Seller</DataField></Field></Fields>
          </DataSet></DataSets>
          <ReportParameters>
            <ReportParameter Name="Region"><DataType>String</DataType><MultiValue>true</MultiValue><AllowBlank>true</AllowBlank><DefaultValue><Values><Value>East</Value><Value>West</Value></Values></DefaultValue></ReportParameter>
            <ReportParameter Name="Least"><DataType>Float</DataType><DefaultValue><Values><Value>0</Value></Values></DefaultValue></ReportParameter>
          </ReportParameters>
          <Width>5in</Width>
          <Body><Height>1in</Height><ReportItems><Table Name="T"><DataSetName>Data</DataSetName>
            <TableColumns><TableColumn><Width>4in</Width></TableColumn></TableColumns>
            <Details><TableRows><TableRow><Height>.2in</Height><TableCells><TableCell><ReportItems>
              <Textbox Name="B"><Value>=Fields!Seller.Value + ":" + Fields!Region.Value + ":" + Format(Fields!Amount.Value, "0.00")</Value></Textbox>
            </ReportItems></TableCell></TableCells></TableRow></TableRows></Details></Table>{body}</ReportItems></Body>
        </Report>
        """;

    // As the viewer does it: fetches the report, then runs it with the rows the server sends.
    private async Task<string> ShowAsync(HttpClient client, string name, Dictionary<string, object>? parameters = null)
    {
        RdlEngineConfig.RegisterDataProvider("Remote", cs => new RemoteConnection(cs, client, new Uri(_url + "/data")), RemoteConnection.ListTables);
        using JsonDocument json = JsonDocument.Parse(await client.GetStringAsync($"{_url}/reports?name={name}"));
        var parser = new RDLParser(json.RootElement.GetProperty("rdl").GetString());
        parser.OnSubReportGetContent.SubReportGetContent = path => json.RootElement.GetProperty("subreports").GetProperty(Path.GetFileNameWithoutExtension(path)).GetString();
        parser.Folder = "/";
        Report report = await parser.Parse();
        Assert.That(report.ErrorItems, Is.Null.Or.Empty);
        var values = new Dictionary<string, object?>();
        foreach (UserReportParameter p in report.UserReportParameters)
            values[p.Name] = p.MultiValue ? await p.GetValuesAsync() : await p.GetValueAsync();
        foreach (var (key, value) in parameters ?? new())
            values[key] = value;
        await report.RunGetData(values);
        using var output = new MemoryStreamGen();
        await report.RunRender(output, OutputPresentationType.HTML);
        return output.GetText();
    }

    private async Task<(HttpStatusCode Status, string Answer)> DataAsync(HttpClient client, object request, string type = "application/json")
    {
        using var response = await client.PostAsync(_url + "/data", new StringContent(JsonSerializer.Serialize(request), Encoding.UTF8, type));
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task The_browser_gets_no_query_or_connection_string()
    {
        string answer = await _ann.GetStringAsync(_url + "/reports?name=Sales");
        Assert.That(answer, Does.Contain("report=Sales").And.Contain("report=Mine").And.Contain("Subreport"));
        foreach (string secret in new[] { "SELECT", "secret", "Data Source=", "ViewerSqlite", "User!UserID" })
            Assert.That(answer, Does.Not.Contain(secret));
    }

    [Test]
    public async Task A_report_runs_with_its_defaults_and_subreport()
    {
        string html = await ShowAsync(_ann, "Sales");
        Assert.That(html, Does.Contain("ann:East:120.50").And.Contain("bob:West:80.00"));
        Assert.That(html, Does.Contain("ann:North:9.25"), "the subreport has ann's own");
    }

    [Test]
    public async Task Parameters_with_one_and_several_values_reach_the_query()
    {
        string html = await ShowAsync(_bob, "Sales", new() { ["Region"] = new ArrayList { "West", "Ea'st", "North" }, ["Least"] = 50.0 });
        Assert.That(html, Does.Contain("bob:West:80.00").And.Not.Contain("ann:"));
        Assert.That(await ShowAsync(_ann, "Sales", new() { ["Region"] = new ArrayList { "Ea'st" } }), Does.Contain("bob:Ea'st:1.00").Or.Contain("bob:Ea&#39;st:1.00"));
    }

    [Test]
    public async Task A_value_is_never_part_of_the_query()
    {
        foreach (string[] region in new[] { new[] { "x') OR 1=1 --" }, new[] { "@Least", " OR 1=1 --" }, new[] { "\\", ") OR 1=1 --" } })
        {
            var (status, answer) = await DataAsync(_ann, Request("Sales", new { name = "@Region", type = "String", values = region }, new { name = "@Least", type = "Double", value = "0" }));
            Assert.That(status, Is.EqualTo(HttpStatusCode.OK), answer);
            Assert.That(answer, Does.EndWith("\"rows\":[]}"));
        }
    }

    private static object Request(string report, params object[] parameters) => new { report, commandText = "Data", parameters };

    [Test]
    public async Task User_ID_is_who_is_signed_in_whatever_the_browser_says()
    {
        Assert.That((await DataAsync(_bob, Request("Mine"))).Answer, Does.Contain("\"bob\"").And.Not.Contain("\"ann\""));
        var (status, answer) = await DataAsync(_bob, Request("Mine", new { name = "@User", type = "String", value = "ann" }));
        Assert.That(status, Is.Not.EqualTo(HttpStatusCode.OK));
        Assert.That(answer, Does.Not.Contain("North"));
    }

    [Test]
    public async Task SQL_and_connections_from_the_browser_are_refused()
    {
        var (status, answer) = await DataAsync(_ann, new { report = "Sales", commandText = "SELECT * FROM Sales" });
        Assert.That(status, Is.EqualTo(HttpStatusCode.BadGateway), answer);
        Assert.That((await DataAsync(_ann, new { connection = "Sales", commandText = "SELECT 1" })).Status, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That((await DataAsync(_ann, Request("Sales"), "text/plain")).Status, Is.EqualTo(HttpStatusCode.UnsupportedMediaType));
    }

    [Test]
    public async Task Who_may_not_see_a_report_gets_neither_it_nor_its_data()
    {
        using HttpClient eve = SignedIn("eve");
        foreach (var (client, expected) in new[] { (_anyone, HttpStatusCode.Unauthorized), (eve, HttpStatusCode.NotFound) })
        {
            using var response = await client.GetAsync(_url + "/reports?name=Mine");
            Assert.That(response.StatusCode, Is.EqualTo(expected));
            Assert.That((await DataAsync(client, Request("Mine"))).Status, Is.EqualTo(expected));
        }
        using JsonDocument sales = JsonDocument.Parse(await eve.GetStringAsync(_url + "/reports?name=Sales"));
        Assert.That(sales.RootElement.GetProperty("subreports").EnumerateObject(), Is.Empty);
    }

    [TestCase("logo.png", HttpStatusCode.OK)]
    [TestCase("sub\\logo.png", HttpStatusCode.OK)]
    [TestCase("nothing.png", HttpStatusCode.NotFound)]
    [TestCase("../outside.png", HttpStatusCode.NotFound)]
    [TestCase("sub/../../outside.png", HttpStatusCode.NotFound)]
    [TestCase("OUTSIDE", HttpStatusCode.NotFound)]
    [TestCase("text.png", HttpStatusCode.NotFound)]
    [TestCase("logo.txt", HttpStatusCode.NotFound)]
    [TestCase("a\0b.png", HttpStatusCode.NotFound)]
    [TestCase("", HttpStatusCode.NotFound)]
    public async Task Only_pictures_in_the_folder_of_the_reports(string name, HttpStatusCode expected)
    {
        if (name == "OUTSIDE")
            name = Path.Combine(_folder, "outside.png");
        using var response = await _ann.GetAsync(Picture("Sales", name));
        Assert.That(response.StatusCode, Is.EqualTo(expected));
        if (expected == HttpStatusCode.OK)
        {
            Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("image/png"));
            Assert.That(await response.Content.ReadAsByteArrayAsync(), Is.EqualTo(Png));
        }
    }

    [Test]
    public async Task A_picture_is_for_who_may_see_the_report()
    {
        using HttpClient eve = SignedIn("eve");
        Assert.That((await _anyone.GetAsync(Picture("Mine", "logo.png"))).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await eve.GetAsync(Picture("Mine", "logo.png"))).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await _ann.GetAsync(Picture("Mine", "logo.png"))).StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    private string Picture(string report, string name) => $"{_url}/pictures?report={Uri.EscapeDataString(report)}&name={Uri.EscapeDataString(name)}";

    // What the designer in the browser makes.
    [TestCase("Shop", HttpStatusCode.OK, HttpStatusCode.OK)]
    [TestCase("Payroll", HttpStatusCode.Forbidden, HttpStatusCode.OK)]
    [TestCase("Open", HttpStatusCode.OK, HttpStatusCode.OK)]
    public async Task A_report_with_a_named_connection_keeps_to_its_policy(string connection, HttpStatusCode ann, HttpStatusCode bob)
    {
        foreach (var (client, expected) in new[] { (_ann, ann), (_bob, bob) })
        {
            var (status, answer) = await DataAsync(client, Request("Named " + connection));
            Assert.That(status, Is.EqualTo(expected), answer);
            Assert.That(answer.Contains("120.5"), Is.EqualTo(expected == HttpStatusCode.OK));
            Assert.That((await DataAsync(client, new { report = "Named " + connection, commandText = "Data", schemaOnly = true })).Status, Is.EqualTo(expected));
        }
    }

    [Test]
    public async Task The_limits_hold()
    {
        var (tooMany, reason) = await DataAsync(_ann, Request("All"));
        Assert.That(tooMany, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
        Assert.That(reason, Does.Contain("100 rows"));
        Assert.That((await DataAsync(_ann, Request("Slow"))).Status, Is.EqualTo(HttpStatusCode.GatewayTimeout));
        var many = Enumerable.Range(0, 1001).Select(i => i.ToString()).ToArray();
        Assert.That((await DataAsync(_ann, Request("Sales", new { name = "@Region", type = "String", values = many }))).Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
    }

    [Test]
    public async Task A_failure_does_not_say_what_the_server_has()
    {
        foreach (string name in new[] { "Broken", "Away" })
        {
            var (status, answer) = await DataAsync(_ann, Request(name));
            Assert.That(status, Is.EqualTo(HttpStatusCode.BadGateway), name);
            Assert.That(answer, Does.Contain("log").And.Not.Contain("secret"), name);
        }
        using var response = await _ann.GetAsync(_url + "/reports?name=Not a report");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
    }

    [Test]
    public async Task A_changed_report_is_run_as_it_is_now()
    {
        _reports["Changing"] = Report("SELECT Region, Amount, Seller FROM Sales WHERE Id = 1");
        Assert.That((await DataAsync(_ann, Request("Changing"))).Answer, Does.Contain("120.5"));
        _reports["Changing"] = Report("SELECT Region, Amount, Seller FROM Sales WHERE Id = 2");
        Assert.That((await DataAsync(_ann, Request("Changing"))).Answer, Does.Contain("West").And.Not.Contain("120.5"));
    }
}
