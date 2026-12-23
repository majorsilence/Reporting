using Majorsilence.Forms;
using Majorsilence.Reporting.Rdl;
using Viewer = Majorsilence.Reporting.RdlViewer.RdlViewer;
using Toolstrip = Majorsilence.Reporting.RdlViewer.ViewerToolstrip;

namespace HostingBrowser;

internal static class Program
{
    // The browser starts the app asynchronously and drives it from the page's own event loop, so there is
    // no Application.Run here. The form fills the page element with the id "out".
    private static async Task Main()
    {
        try
        {
            RdlEngineConfig.RdlEngineConfigInit();
            await Application.RunBrowserAsync(() => new ViewerForm());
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

    public ViewerForm()
    {
        Text = "Report viewer";
        Controls.Add(_viewer);                                          // Fill first so the toolstrip docks above it
        Controls.Add(new Toolstrip(_viewer) { Dock = DockStyle.Top });
        Shown += async (sender, e) => await ShowSampleAsync();
    }

    private async Task ShowSampleAsync()
    {
        try
        {
            Directory.CreateDirectory("/work");
            File.WriteAllText("/work/items.json", SampleReport.Json);
            await _viewer.SetSourceRdl(SampleReport.Rdl("/work/items.json"));
            await _viewer.EnsureRendered();
            Console.WriteLine($"VIEWER-SAMPLE-SHOWN: {_viewer.PageCount} page(s)");      // check.mjs waits for this
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("VIEWER-SAMPLE-FAILED: " + e);
        }
    }
}
