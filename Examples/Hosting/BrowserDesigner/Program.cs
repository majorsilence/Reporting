using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using HostingBrowser;
using Majorsilence.Forms;
using Majorsilence.Reporting.Data;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlDesign;

namespace HostingBrowserDesigner;

internal static class Program
{
    // The browser starts the app asynchronously and drives it from the page's own event loop, so there is
    // no Application.Run here. The form fills the page element with the id "out".
    // main.js passes what it kept from the last visit (see Page.GetState), or that another page embeds the app.
    private static async Task Main(string[] args)
    {
        try
        {
            RdlEngineConfig.RdlEngineConfigInit();
            CustomReportItems.Register();
            if (args.Contains("--embedded") && Page.CanQuery())
                RdlEngineConfig.RegisterDataProvider("Remote", connectionString => new RemoteConnection(connectionString, QueryAsync), RemoteConnection.ListTables);
            await Application.RunBrowserAsync(() => args.Contains("--embedded") ? new EmbeddedDesignerForm() : new DesignerForm(args.FirstOrDefault()));
        }
        catch (Exception e)
        {
            if (args.Contains("--embedded"))
                Page.Failed(e.Message);
            Console.Error.WriteLine("HOSTING-STARTUP-FAILED: " + e);
        }
    }

    // Has the page send a query to its server. The answer starts with "+" when it worked, or with "-" and the reason.
    private static async Task<string> QueryAsync(string request, CancellationToken cancellation)
    {
        string answer = await Page.Query(request);
        return answer.StartsWith('+') ? answer[1..] : throw new InvalidOperationException(answer[1..]);
    }
}

/// <summary>What main.js calls, and what it is called with when another page embeds the app (report-designer.js).</summary>
internal static partial class Page
{
    internal const string DataFolder = "/data";

    internal static DesignerForm? Designer { get; set; }

    internal static RdlUserControl? Control { get; set; }

    /// <summary>Gives reports a data file, which their connection string names: "file=/data/items.json".</summary>
    [JSExport]
    internal static void AddDataFile(string name, string content)
    {
        Directory.CreateDirectory(DataFolder);
        File.WriteAllText(Path.Combine(DataFolder, Path.GetFileName(name)), content);
    }

    [JSExport]
    internal static bool HasUnsavedChanges() => Control?.Modified ?? false;

    [JSExport]
    internal static string GetRdl() => Control?.GetRdlText() ?? "";

    /// <summary>Shows a report in place of the one that is open, whose unsaved changes are lost.</summary>
    [JSExport]
    internal static void LoadRdl(string rdl)
    {
        if (Control == null)
            throw new InvalidOperationException("The designer has not started.");
        if (XDocument.Parse(rdl).Root?.Name.LocalName != "Report")
            throw new ArgumentException("This is not a report: its root element is not <Report>.");
        Control.SourceFile = null;
        Control.SourceRdl = rdl;
        Control.Modified = false;
    }

    [JSImport("started", "embedder")]
    internal static partial void Started();

    [JSImport("failed", "embedder")]
    internal static partial void Failed(string message);

    [JSImport("changed", "embedder")]
    internal static partial void Changed();

    [JSImport("canSave", "embedder")]
    internal static partial bool CanSave();

    /// <summary>Has the embedding page save the report. Returns why it could not, or an empty text.</summary>
    [JSImport("save", "embedder")]
    [return: JSMarshalAs<JSType.Promise<JSType.String>>]
    internal static partial Task<string> Save(string rdl);

    /// <summary>Whether the page has a server for the queries of reports.</summary>
    [JSImport("canQuery", "embedder")]
    internal static partial bool CanQuery();

    [JSImport("query", "embedder")]
    [return: JSMarshalAs<JSType.Promise<JSType.String>>]
    internal static partial Task<string> Query(string request);

    /// <summary>What to give the app at the next visit, as JSON.</summary>
    [JSExport]
    internal static string GetState() => Designer?.GetState() ?? "";
}

// The designer alone, in a page that loads and saves its reports: see wwwroot/report-designer.js.
internal sealed class EmbeddedDesignerForm : Form
{
    public EmbeddedDesignerForm()
    {
        Text = "Report designer";
        var designer = new RdlUserControl { Dock = DockStyle.Fill };
        designer.RdlChanged += (sender, e) => Page.Changed();
        designer.SaveReportHandler = async rdl =>
        {
            if (!Page.CanSave())
                return await SaveToFileAsync(designer);
            string problem = await Page.Save(rdl);
            return problem.Length == 0 ? true : throw new InvalidOperationException(problem);     // the control shows it
        };
        Controls.Add(designer);
        Page.Control = designer;
        Shown += (sender, e) => Page.Started();
    }

    // The page has no way to save: the user gets a file, as without a page around the designer.
    private static Task<bool> SaveToFileAsync(RdlUserControl designer) => designer.FileSaveAsAsync();
}

// The designer as a page of its own, with a list of recent reports above it.
internal sealed class DesignerForm : Form
{
    private const int RecentReports = 5;

    private readonly RdlUserControl _designer;
    private readonly ComboBox _recent = new() { Name = "recentReports", DropDownStyle = ComboBoxStyle.DropDownList, Left = 110, Top = 4, Width = 260 };
    private readonly List<(string Name, string Rdl)> _reports = new();
    private readonly string? _unsaved;
    private Uri? _file;                 // the one last remembered

    public DesignerForm(string? state)
    {
        Text = "Report designer";
        _unsaved = Restore(state);
        _designer = new RdlUserControl { Dock = DockStyle.Fill };       // after Restore: it shows the units

        var bar = new Panel { Dock = DockStyle.Top, Height = 32 };
        bar.Controls.Add(new Label { Text = "Recent reports", Left = 8, Top = 8, Width = 100 });
        bar.Controls.Add(_recent);
        Controls.Add(_designer);                                        // Fill first so the bar docks above it
        Controls.Add(bar);

        ListRecent();
        _recent.SelectionChangeCommitted += async (sender, e) => await OpenRecentAsync(_recent.SelectedIndex);
        _designer.TextChanged += (sender, e) =>                         // its title: it may have opened a file
        {
            if (_designer.SourceFile != _file)
                Remember();
        };
        _designer.SavedFileEvent += (sender, e) => Remember();
        Page.Designer = this;
        Page.Control = _designer;
        Shown += (sender, e) => ShowFirstReport();
    }

    private void ShowFirstReport()
    {
        try
        {
            _designer.SourceRdl = _unsaved ?? SampleReport.Rdl(Page.DataFolder + "/items.json");
            _designer.Modified = _unsaved != null;
            Console.WriteLine(_unsaved != null ? "DESIGNER-SHOWN: unsaved work" : "DESIGNER-SHOWN: sample");     // check.mjs waits for this
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("DESIGNER-SAMPLE-FAILED: " + e);
        }
    }

    // ── Recent reports ──
    // The browser gives a file's content but not its place, so the content is what is kept.
    private void Remember()
    {
        _file = _designer.SourceFile;
        if (_designer.SourceFile == null)
            return;
        string name = Path.GetFileName(_designer.SourceFile.LocalPath);
        _reports.RemoveAll(r => r.Name == name);
        _reports.Insert(0, (name, _designer.GetRdlText()));
        if (_reports.Count > RecentReports)
            _reports.RemoveRange(RecentReports, _reports.Count - RecentReports);
        ListRecent();
    }

    private void ListRecent()
    {
        _recent.Items.Clear();
        foreach (var report in _reports)
            _recent.Items.Add(report.Name);
        _recent.Enabled = _reports.Count > 0;
    }

    private async Task OpenRecentAsync(int index)
    {
        if (index < 0)
            return;
        string rdl = _reports[index].Rdl;
        _recent.SelectedIndex = -1;
        if (_designer.Modified && await MessageBox.ShowAsync(this, "The report has changes that are not saved. Open another one anyway?",
                Text, MessageBoxButtons.YesNo) != DialogResult.Yes)
            return;
        _designer.SourceFile = null;    // it is not the file that was open
        _designer.SourceRdl = rdl;
    }

    // ── From one visit to the next ──
    internal string GetState() => new JsonObject
    {
        ["units"] = RdlDesigner.MeasureUnits,
        ["unsaved"] = _designer.Modified ? _designer.GetRdlText() : null,
        ["recent"] = new JsonArray(_reports.Select(r => (JsonNode)new JsonObject { ["name"] = r.Name, ["rdl"] = r.Rdl }).ToArray()),
    }.ToJsonString();

    // Returns the report that was not saved, or null.
    private string? Restore(string? state)
    {
        try
        {
            if (string.IsNullOrEmpty(state) || JsonNode.Parse(state) is not JsonObject kept)
                return null;
            if ((string?)kept["units"] is { Length: > 0 } units)
                RdlDesigner.MeasureUnits = units;
            foreach (JsonNode? report in kept["recent"] as JsonArray ?? new JsonArray())
                _reports.Add(((string)report!["name"]!, (string)report["rdl"]!));
            return (string?)kept["unsaved"];
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or NullReferenceException)
        {
            return null;        // not what this version keeps
        }
    }
}
