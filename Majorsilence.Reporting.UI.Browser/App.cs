using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Majorsilence.Forms;
using Majorsilence.Reporting.Rdl;
using Viewer = Majorsilence.Reporting.RdlViewer.RdlViewer;
using Toolstrip = Majorsilence.Reporting.RdlViewer.ViewerToolstrip;

namespace Majorsilence.Reporting.UI.Browser;

public class App : Avalonia.Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is ISingleViewApplicationLifetime single)
        {
            // The viewer and its toolstrip, as a desktop app would dock them. In the browser every dialog the
            // toolstrip opens is awaited (a blocking ShowDialog cannot run there), Save As downloads the file,
            // and Print offers a PDF to print from the browser.
            var viewer = new Viewer { Dock = DockStyle.Fill };
            // A page cannot start a process: open report hyperlinks in a new browser tab instead.
            viewer.Hyperlink += (_, e) =>
            {
                e.Cancel = true;
                if (Uri.TryCreate(e.Hyperlink, UriKind.Absolute, out Uri? uri)
                    && Avalonia.Controls.TopLevel.GetTopLevel(single.MainView) is { } top)
                    _ = top.Launcher.LaunchUriAsync(uri);
            };
            var root = new Panel { Dock = DockStyle.Fill };
            root.Controls.Add(viewer);                                      // Fill first so the toolstrip docks above it
            root.Controls.Add(new Toolstrip(viewer) { Dock = DockStyle.Top });
            single.MainView = root.ToAvaloniaControl();

            Avalonia.Threading.Dispatcher.UIThread.Post(async () => await ShowSampleAsync(viewer));
        }
        base.OnFrameworkInitializationCompleted();
    }

    // Renders SampleReport.Rdl with rows pushed in from code. Nothing here opens a database or a file.
    private static async Task ShowSampleAsync(Viewer viewer)
    {
        try
        {
            var parser = new RDLParser(SampleReport.Rdl) { SkipDatabaseSchemaValidation = true };
            var report = await parser.Parse();
            report.DataSets["Data"].SetData(SampleReport.Rows);
            await viewer.SetReport(report);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("VIEWER-SAMPLE-FAILED: " + e);
        }
    }
}
