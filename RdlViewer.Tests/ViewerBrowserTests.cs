// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using EncryptionProvider.String;
using Majorsilence.Forms;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlViewer.Tests
{
    /// <summary>What the viewer does differently so that it also works in the browser (WebAssembly).</summary>
    [TestFixture]
    public class ViewerBrowserTests
    {
        private const string PassKey = "0123456789abcdefghijkg==";      // base 64 for the 16 bytes AES takes
        private string _folder;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        [SetUp]
        public void CreateFolder() => _folder = Directory.CreateTempSubdirectory("viewer-browser-").FullName;

        [TearDown]
        public void DeleteFolder() => Directory.Delete(_folder, true);

        [TestCase("https://example.com/a?b=c", true)]
        [TestCase("http://example.com", true)]
        [TestCase("mailto:someone@example.com", true)]
        [TestCase("javascript:alert(1)", false)]
        [TestCase("JaVaScRiPt:alert(1)", false)]
        [TestCase("data:text/html,<script>alert(1)</script>", false)]
        [TestCase("file:///etc/passwd", false)]
        [TestCase("page.html", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void APageOpensOnlyWebAndMailLinks(string link, bool allowed) =>
            Assert.That(ViewerLinks.IsWebLink(link), Is.EqualTo(allowed));

        [Test]
        public void AReport_IsSavedToAStream_WhichStaysOpen()
        {
            using var host = new ViewerHost();
            host.Open(TestReports.Pages(2));
            using var stream = new MemoryStream();

            host.Run(host.Viewer.SaveAs(stream, OutputPresentationType.PDF));

            Assert.That(stream.CanWrite, Is.True);
            Assert.That(Encoding.ASCII.GetString(stream.ToArray(), 0, 5), Is.EqualTo("%PDF-"));
        }

        [Test]
        public void AFormatThatTakesSeveralFiles_IsRefusedForAStream_AndWritesNothing()
        {
            using var host = new ViewerHost();
            host.Open(TestReports.Pages(2));
            using var stream = new MemoryStream();

            Task saving = host.Viewer.SaveAs(stream, OutputPresentationType.SVG);
            host.Until(() => saving.IsCompleted);

            Assert.That(saving.Exception?.InnerException, Is.InstanceOf<NotSupportedException>());
            Assert.That(stream.Length, Is.Zero);
        }

        [TestCase(PassKey, true)]
        [TestCase("wrong", false)]
        public void AnEncryptedReport_AsksForItsPassKey(string typed, bool opens)
        {
            string file = Path.Combine(_folder, "report.encrypted");
            File.WriteAllText(file, new StringEncryption(PassKey).Encrypt(TestReports.Pages(3)));
            using var host = new ViewerHost();

            Task opening = host.Viewer.SetSourceFile(new Uri(file));
            Form prompt = null;
            host.Until(() => (prompt = Dialog(host)) != null);
            prompt.Controls.OfType<TextBox>().Single().Text = typed;
            prompt.Close();
            if (!opens)
            {   // it says that the key is wrong before it gives up
                Form message = null;
                host.Until(() => (message = Dialog(host)) != null && message != prompt);
                message.Close();
            }
            host.Until(() => opening.IsCompleted);

            Assert.That(host.Viewer.State, Is.EqualTo(opens ? ViewerState.Report : ViewerState.Error));
            if (opens)
                Assert.That(host.Viewer.PageCount, Is.EqualTo(3));
        }

        private static Form Dialog(ViewerHost host) => Application.OpenForms.Cast<Form>().LastOrDefault(f => f != host.Form);
    }
}
