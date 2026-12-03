using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Browser;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.UI.Browser;

[assembly: SupportedOSPlatform("browser")]

internal static class Program
{
    private static async Task Main()
    {
        try
        {
            RdlEngineConfig.RdlEngineConfigInit();
            await BuildAvaloniaApp().WithInterFont().StartBrowserAppAsync("out");
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("VIEWER-STARTUP-FAILED: " + e);
        }
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>();
}
