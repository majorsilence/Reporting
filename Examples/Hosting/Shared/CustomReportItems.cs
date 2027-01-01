using Majorsilence.Reporting.Cri;
using Majorsilence.Reporting.Rdl;

namespace HostingBrowser;

/// <summary>
/// The barcodes and gauges a report can have. On the desktop the engine finds them by the name of their assembly, which
/// publishing for the browser leaves out as unused; naming the classes here keeps them.
/// </summary>
internal static class CustomReportItems
{
    /// <summary>To be called after <see cref="RdlEngineConfig.RdlEngineConfigInit()"/>. The names are those of its configuration.</summary>
    public static void Register()
    {
        RdlEngineConfig.RegisterCustomReportItem<GaugeRadial>("Gauge Radial");
        RdlEngineConfig.RegisterCustomReportItem<GaugeLinear>("Gauge Linear");
        RdlEngineConfig.RegisterCustomReportItem<BarCodeEAN13>("BarCode EAN-13");
        RdlEngineConfig.RegisterCustomReportItem<BarCodeBookland>("BarCode Bookland");
        RdlEngineConfig.RegisterCustomReportItem<QrCode>("QR Code");
        RdlEngineConfig.RegisterCustomReportItem<QrCode>("QRCode");
        RdlEngineConfig.RegisterCustomReportItem<BarCodeITF14>("ITF-14");
        RdlEngineConfig.RegisterCustomReportItem<AztecCode>("AztecCode");
        RdlEngineConfig.RegisterCustomReportItem<BarCode39>("BarCode39");
        RdlEngineConfig.RegisterCustomReportItem<BarCode128>("BarCode128");
        RdlEngineConfig.RegisterCustomReportItem<BarCodeEAN8>("BarCodeEAN8");
        RdlEngineConfig.RegisterCustomReportItem<Pdf417Barcode>("Pdf417");
    }
}
