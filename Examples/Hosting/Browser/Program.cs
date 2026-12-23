using System.Text.RegularExpressions;
using Majorsilence.Forms;
using Majorsilence.Reporting.Rdl;
using Viewer = Majorsilence.Reporting.RdlViewer.RdlViewer;
using Toolstrip = Majorsilence.Reporting.RdlViewer.ViewerToolstrip;

namespace HostingBrowser;

internal static class Program
{
    // The browser starts the app asynchronously and drives it from the page's own event loop, so there is
    // no Application.Run here. The form fills the page element with the id "out".
    // main.js passes the page's address: "?sample=parameters" shows a report that asks for a parameter,
    // "?rows=5000" one with that many rows of data.
    private static async Task Main(string[] args)
    {
        try
        {
            RdlEngineConfig.RdlEngineConfigInit();
            await Application.RunBrowserAsync(() => new ViewerForm(args.FirstOrDefault() ?? ""));
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("HOSTING-STARTUP-FAILED: " + e);
        }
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
