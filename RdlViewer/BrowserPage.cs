// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.IO;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.RdlViewer
{
    /// <summary>
    /// What the viewer asks of the web page it runs in (WebAssembly), where there are no processes to start
    /// and no printers to reach. The script is loaded from a <c>data:</c> address, so a host has no file to
    /// deploy; a page with a Content-Security-Policy has to allow <c>data:</c> in <c>script-src</c>.
    /// </summary>
    [SupportedOSPlatform("browser")]
    internal static partial class BrowserPage
    {
        private const string Module = "majorsilence-report-viewer";
        private static Task<JSObject> s_module;

        /// <summary>
        /// Opens a report's link in a new tab. Only web and mail addresses: the link comes from the report, and
        /// a <c>javascript:</c> one would run in the page.
        /// </summary>
        internal static async Task OpenLinkAsync(string link)
        {
            if (!ViewerLinks.IsWebLink(link))
                throw new NotSupportedException(link);
            await Load();
            OpenLink(link);
        }

        /// <summary>Opens the browser's print dialog for a PDF.</summary>
        internal static async Task PrintPdfAsync(byte[] pdf)
        {
            await Load();
            await PrintPdf(pdf);
        }

        private static Task Load()
        {
            if (s_module == null || s_module.IsFaulted)
            {
                using var script = new StreamReader(typeof(BrowserPage).Assembly.GetManifestResourceStream("Majorsilence.Reporting.RdlViewer.BrowserPage.js"));
                s_module = JSHost.ImportAsync(Module, "data:text/javascript;charset=utf-8," + Uri.EscapeDataString(script.ReadToEnd()));
            }
            return s_module;
        }

        [JSImport("openLink", Module)]
        private static partial void OpenLink(string url);

        [JSImport("printPdf", Module)]
        private static partial Task PrintPdf([JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> pdf);
    }

    /// <summary>Which of a report's links a web page may open.</summary>
    internal static class ViewerLinks
    {
        internal static bool IsWebLink(string link) =>
            Uri.TryCreate(link, UriKind.Absolute, out Uri uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeMailto);
    }
}
