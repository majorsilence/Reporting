using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Majorsilence.Forms;
using Majorsilence.Reporting.Data;
using Majorsilence.Reporting.Rdl;
using Viewer = Majorsilence.Reporting.RdlViewer.RdlViewer;
using Toolstrip = Majorsilence.Reporting.RdlViewer.ViewerToolstrip;

namespace HostingBrowser;

internal static class Program
{
    // The browser starts the app asynchronously and drives it from the page's own event loop, so there is
    // no Application.Run here. The form fills the page element with the id "out".
    // main.js passes the page's address: "?sample=parameters" shows a report that asks for a parameter,
    // "?rows=5000" one with that many rows of data. "--embedded" says that another page shows its own reports.
    private static async Task Main(string[] args)
    {
        try
        {
            RdlEngineConfig.RdlEngineConfigInit();
            CustomReportItems.Register();
            bool embedded = args.Contains("--embedded");
            if (embedded)
                RdlEngineConfig.RegisterDataProvider("Remote", connectionString => new RemoteConnection(connectionString, QueryAsync), RemoteConnection.ListTables);
            await Application.RunBrowserAsync(() => embedded ? new EmbeddedViewerForm() : new ViewerForm(args.FirstOrDefault() ?? ""));
        }
        catch (Exception e)
        {
            if (args.Contains("--embedded"))
                Page.Failed(e.Message);
            Console.Error.WriteLine("HOSTING-STARTUP-FAILED: " + e);
        }
    }

    // Has the page ask its server for the data. The answer starts with "+" when it worked, or with "-" and the reason.
    private static async Task<string> QueryAsync(string request, CancellationToken cancellation)
    {
        string answer = await Page.Query(request);
        return answer.StartsWith('+') ? answer[1..] : throw new InvalidOperationException(answer[1..]);
    }
}

/// <summary>What report-viewer.js calls, and what is called there, when another page embeds the app.</summary>
internal static partial class Page
{
    private const string ReportsFolder = "/reports", DataFolder = "/data";

    internal static Viewer Viewer { get; set; }

    /// <summary>Shows a report the server has (the answer of MapReportViewer), or RDL of the page's own.</summary>
    /// <param name="answer">JSON: name, rdl, subreports (RDL by name), user.</param>
    /// <param name="parameters">JSON: the values of report parameters, as text.</param>
    [JSExport]
    internal static async Task ShowReport(string answer, string parameters)
    {
        if (Viewer == null)
            throw new InvalidOperationException("The viewer has not started.");
        using JsonDocument report = JsonDocument.Parse(answer);
        string rdl = report.RootElement.GetProperty("rdl").GetString() ?? "";
        if (XDocument.Parse(rdl).Root?.Name.LocalName != "Report")
            throw new ArgumentException("This is not a report: its root element is not <Report>.");

        Directory.CreateDirectory(ReportsFolder);
        if (report.RootElement.TryGetProperty("subreports", out JsonElement subreports))
        {
            foreach (JsonProperty subreport in subreports.EnumerateObject())
            {
                // Where the report engine looks for them.
                string file = Path.Combine(ReportsFolder, subreport.Name);
                if (!Path.HasExtension(file))
                    file += ".rdl";
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, subreport.Value.GetString());
            }
        }
        Viewer.Folder = ReportsFolder;
        Viewer.ReportName = report.RootElement.TryGetProperty("name", out JsonElement name) ? name.GetString() : null;
        Viewer.UserID = report.RootElement.TryGetProperty("user", out JsonElement user) ? user.GetString() : "";

        // Both before anything loads: the report asks for its data once, with these parameters.
        Viewer.SourceRdlNoLoad = rdl;
        using (JsonDocument values = JsonDocument.Parse(parameters))
            Viewer.SetReportParameters(values.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()));
        await Viewer.EnsureRendered();
    }

    /// <summary>Gives reports a data file, which their connection string names: "file=/data/items.json".</summary>
    [JSExport]
    internal static void AddDataFile(string name, string content)
    {
        Directory.CreateDirectory(DataFolder);
        File.WriteAllText(Path.Combine(DataFolder, Path.GetFileName(name)), content);
    }

    /// <summary>Runs the report again, with new data.</summary>
    [JSExport]
    internal static Task Refresh() => Viewer?.Rebuild() ?? Task.CompletedTask;

    [JSExport]
    internal static int PageCount() => Viewer?.PageCount ?? 0;

    /// <summary>Has the page show another report: the one a drill-through leads to.</summary>
    /// <param name="parameters">JSON: the values of its parameters, as text.</param>
    [JSImport("open", "embedder")]
    internal static partial void Open(string name, string parameters);

    /// <summary>A picture of the report, as a data URL ("data:image/png;base64,...") after a "+", or "-" and why there is none.</summary>
    [JSImport("picture", "embedder")]
    [return: JSMarshalAs<JSType.Promise<JSType.String>>]
    internal static partial Task<string> Picture(string report, string name);

    [JSImport("started", "embedder")]
    internal static partial void Started();

    [JSImport("failed", "embedder")]
    internal static partial void Failed(string message);

    [JSImport("query", "embedder")]
    [return: JSMarshalAs<JSType.Promise<JSType.String>>]
    internal static partial Task<string> Query(string request);
}

// The viewer in a page that says which report it shows: see wwwroot/report-viewer.js.
internal sealed class EmbeddedViewerForm : Form
{
    public EmbeddedViewerForm()
    {
        Text = "Report viewer";
        var viewer = new Viewer { Dock = DockStyle.Fill };
        viewer.ExternalImageResolver = new Pictures(viewer);
        viewer.ShowDrillthrough = (name, parameters) =>
        {
            Page.Open(name, JsonSerializer.Serialize(parameters.ToDictionary(p => p.Key, p => p.Value), TextValues.Default.DictionaryStringString));
            return Task.CompletedTask;
        };
        Controls.Add(viewer);
        Controls.Add(new Toolstrip(viewer) { Dock = DockStyle.Top });
        Page.Viewer = viewer;
        Shown += (sender, e) => Page.Started();
    }
}

// The generated way to write JSON, which publishing does not trim.
[System.Text.Json.Serialization.JsonSerializable(typeof(Dictionary<string, string>))]
internal sealed partial class TextValues : System.Text.Json.Serialization.JsonSerializerContext;

// The pictures a report names: those with a web address from there, others from the server the report is from.
internal sealed class Pictures(Viewer viewer) : IExternalImageResolver
{
    private static readonly HttpClient Web = new();

    public async Task<ExternalImageResult> Resolve(string value, int? widthPx, int? heightPx, CancellationToken cancellationToken)
    {
        if (value.StartsWith("http:", StringComparison.OrdinalIgnoreCase) || value.StartsWith("https:", StringComparison.OrdinalIgnoreCase))
        {
            using HttpResponseMessage response = await Web.GetAsync(value, cancellationToken);
            response.EnsureSuccessStatusCode();
            return new ExternalImageResult { Content = await response.Content.ReadAsByteArrayAsync(cancellationToken), MimeType = response.Content.Headers.ContentType?.MediaType };
        }
        if (viewer.ReportName == null)
            throw new InvalidOperationException($"'{value}' is not a web address, and this report is not from the server.");
        string answer = await Page.Picture(viewer.ReportName, value);
        if (!answer.StartsWith('+'))
            throw new InvalidOperationException(answer[1..]);
        int type = answer.IndexOf(':') + 1, content = answer.IndexOf(',') + 1;
        return new ExternalImageResult { MimeType = answer[type..answer.IndexOf(';')], Content = Convert.FromBase64String(answer[content..]) };
    }
}

// The same content the desktop hosting examples embed: the viewer and its toolstrip.
internal sealed class ViewerForm : Form
{
    private readonly Viewer _viewer = new() { Dock = DockStyle.Fill };

    public ViewerForm(string address)
    {
        Text = "Report viewer";
        Controls.Add(_viewer);                                          // Fill first so the toolstrip docks above it
        Controls.Add(new Toolstrip(_viewer) { Dock = DockStyle.Top });
        Shown += async (sender, e) => await ShowSampleAsync(address);
    }

    private async Task ShowSampleAsync(string address)
    {
        try
        {
            Directory.CreateDirectory("/work");
            bool parameters = address.Contains("sample=parameters");
            Match rows = Regex.Match(address, @"[?&]rows=(\d{1,6})");
            File.WriteAllText("/work/items.json", rows.Success ? SampleReport.LongJson(int.Parse(rows.Groups[1].Value)) : SampleReport.Json);
            await _viewer.SetSourceRdl(SampleReport.Rdl("/work/items.json", parameters));
            await _viewer.EnsureRendered();
            Console.WriteLine($"VIEWER-SAMPLE-SHOWN: {_viewer.PageCount} page(s)");      // check.mjs waits for this
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("VIEWER-SAMPLE-FAILED: " + e);
        }
    }
}
