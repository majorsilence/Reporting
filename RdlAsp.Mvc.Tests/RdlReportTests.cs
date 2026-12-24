using System.Net;
using System.Text;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlAsp;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using NUnit.Framework;

namespace RdlAsp.Mvc.Tests;

/// <summary>
/// The report links, /msr/RdlReport/ShowFile/{report}/{type}, asked of a real server. A link with
/// report parameters in its query string was answered with an error (500).
/// </summary>
[TestFixture]
public class RdlReportTests
{
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public async Task StartServer()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(RdlReport).Assembly.GetName().Name,
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(new Settings());
        builder.Services.AddControllersWithViews();

        _app = builder.Build();
        RdlEngineConfig.RdlEngineConfigInit();
        _app.MapControllers();
        await _app.StartAsync();

        string address = _app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.First();
        _client = new HttpClient { BaseAddress = new Uri(address) };
    }

    [OneTimeTearDown]
    public async Task StopServer()
    {
        _client.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private async Task<byte[]> Get(string typeAndQuery, string contentType)
    {
        var response = await _client.GetAsync("/msr/RdlReport/ShowFile/Parameters/" + typeAndQuery);
        byte[] body = await response.Content.ReadAsByteArrayAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), Encoding.UTF8.GetString(body));
        Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo(contentType));
        return body;
    }

    [TestCase("html", "text/html", "MIN=1 WHO=nobody")]
    [TestCase("html?Who=somebody", "text/html", "MIN=1 WHO=somebody")]
    [TestCase("html?Min=5&Who=Jane%20Smith", "text/html", "MIN=5 WHO=Jane Smith")]
    [TestCase("html?Who=somebody&rs:Command=Render", "text/html", "WHO=somebody")]
    [TestCase("csv?Who=somebody", "text/csv", "somebody")]
    [TestCase("xml?Who=somebody", "text/xml", "somebody")]
    [TestCase("rtf?Who=somebody", "application/rtf", "somebody")]
    public async Task Text_ShowsTheParametersInTheLink(string typeAndQuery, string contentType, string expected)
    {
        Assert.That(Encoding.UTF8.GetString(await Get(typeAndQuery, contentType)), Does.Contain(expected));
    }

    [TestCase("pdf?Who=somebody", "application/pdf", "%PDF")]
    [TestCase("xlsx?Who=somebody", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "PK")]
    public async Task Files_AreSent(string typeAndQuery, string contentType, string start)
    {
        byte[] body = await Get(typeAndQuery, contentType);
        Assert.That(Encoding.ASCII.GetString(body, 0, Math.Min(body.Length, start.Length)), Is.EqualTo(start));
    }
}
