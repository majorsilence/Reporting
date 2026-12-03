// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Forms.Automation;
using Majorsilence.Pdf.Security;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlViewer.Tests
{
    // Save As from the Forms viewer: the format from the extension, PDF password protection through
    // PdfSecurityDialog (ported from the Avalonia viewer), and saving to a stream for pickers with no path.
    [TestFixture]
    public class ViewerExportTests
    {
        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        [TearDown]
        public void ClearAnswers() => FileDialogAnswers.Clear();

        private const string Rdl = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>4in</Width><PageWidth>8.5in</PageWidth><PageHeight>11in</PageHeight>
  <Body><Height>1in</Height><ReportItems>
    <Textbox Name=""Greeting""><Top>0in</Top><Left>0in</Left><Width>3in</Width><Height>0.25in</Height><Value>Exported</Value></Textbox>
  </ReportItems></Body>
</Report>";

        private static async Task<RdlViewer> LoadViewer()
        {
            var viewer = new RdlViewer { ShowWaitDialog = false };
            await viewer.SetSourceRdl(Rdl);
            await viewer.EnsureRendered();
            return viewer;
        }

        private static string TempFile(string ext) => Path.Combine(Path.GetTempPath(), "export-" + Guid.NewGuid().ToString("N") + ext);

        private static bool IsEncrypted(byte[] pdf) => Encoding.Latin1.GetString(pdf).Contains("/Encrypt");

        private static async Task<T> OpenForm<T>(Func<T, bool> match = null) where T : Form
        {
            for (int i = 0; i < 200; i++)
            {
                T form = Application.OpenForms.OfType<T>().FirstOrDefault(f => f.Visible && (match == null || match(f)));
                if (form != null)
                    return form;
                await Task.Delay(10);
            }
            throw new AssertionException(typeof(T).Name + " was not shown");
        }

        // The generated Strings class named the resource fyiReporting.RdlViewer.Resources.Strings, which is not
        // what is embedded, so every localized viewer string (the Save As filter among them) threw.
        [Test]
        public void SaveAsFilter_LoadsFromTheViewersResources() =>
            Assert.That(RdlViewer.SaveAsFilter, Does.StartWith("PDF files (*.pdf)|*.pdf"));

        [TestCase("report.pdf", 1, OutputPresentationType.PDF)]
        [TestCase("report.HTM", 1, OutputPresentationType.HTML)]
        [TestCase("report.mht", 1, OutputPresentationType.MHTML)]
        [TestCase("report.xlsx", 7, OutputPresentationType.ExcelTableOnly)]
        [TestCase("report.xlsx", 8, OutputPresentationType.Excel2007)]
        [TestCase("report.tiff", 1, OutputPresentationType.TIF)]
        [TestCase("report.pptx", 1, OutputPresentationType.PPTX)]
        [TestCase("report.txt", 1, OutputPresentationType.Internal)]
        [TestCase("report", 1, OutputPresentationType.Internal)]
        public void OutputTypeForFileName_MapsTheExtension(string fileName, int filterIndex, OutputPresentationType expected) =>
            Assert.That(RdlViewer.OutputTypeForFileName(fileName, filterIndex), Is.EqualTo(expected));

        [Test]
        public void SecurityDialog_ProtectionOff_GivesNoSecurity()
        {
            using var dlg = new PdfSecurityDialog();
            dlg.SaveButton.PerformClick();

            Assert.That(dlg.DialogResult, Is.EqualTo(DialogResult.OK));
            Assert.That(dlg.Security, Is.Null);
        }

        [Test]
        public void SecurityDialog_ProtectionOnWithoutUserPassword_StaysOpen()
        {
            using var dlg = new PdfSecurityDialog();
            dlg.ProtectCheck.Checked = true;
            dlg.SaveButton.PerformClick();

            Assert.That(dlg.DialogResult, Is.Not.EqualTo(DialogResult.OK));
            Assert.That(dlg.ValidationLabel.Visible, Is.True);
        }

        [Test]
        public void SecurityDialog_TakesPasswordsPermissionsAndEncryption()
        {
            using var dlg = new PdfSecurityDialog();
            dlg.ProtectCheck.Checked = true;
            dlg.UserPasswordBox.Text = "open";
            dlg.OwnerPasswordBox.Text = "owner";
            dlg.AllowPrintCheck.Checked = false;
            dlg.AllowModifyCheck.Checked = true;
            dlg.EncryptionCombo.SelectedIndex = 1;
            dlg.SaveButton.PerformClick();

            PdfSecurity s = dlg.Security;
            Assert.That(s, Is.Not.Null);
            Assert.That(s.UserPassword, Is.EqualTo("open"));
            Assert.That(s.OwnerPassword, Is.EqualTo("owner"));
            Assert.That(s.Permissions.HasFlag(PdfPermissions.Print), Is.False);
            Assert.That(s.Permissions.HasFlag(PdfPermissions.ModifyContent), Is.True);
            Assert.That(s.Permissions.HasFlag(PdfPermissions.CopyText), Is.True);
            Assert.That(s.EncryptionVersion, Is.EqualTo(PdfEncryptionVersion.AES128));
        }

        [Test]
        public void SecurityDialog_PrefillsFromTheViewersSettings()
        {
            PdfSecurity initial = PdfSecurity.Protect("open").WithPermissions(PdfPermissions.Print);
            using var dlg = new PdfSecurityDialog(initial);

            Assert.That(dlg.ProtectCheck.Checked, Is.True);
            Assert.That(dlg.UserPasswordBox.Text, Is.EqualTo("open"));
            Assert.That(dlg.AllowPrintCheck.Checked, Is.True);
            Assert.That(dlg.AllowCopyCheck.Checked, Is.False);
        }

        [Test]
        public async Task SaveAs_UsesTheViewersPdfSecurity_WhenNoneIsGiven()
        {
            using RdlViewer viewer = await LoadViewer();
            viewer.PdfSecurity = PdfSecurity.Protect("open");

            string file = TempFile(".pdf");
            try
            {
                await viewer.SaveAs(file, OutputPresentationType.PDF);
                Assert.That(IsEncrypted(await File.ReadAllBytesAsync(file)), Is.True);
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Test]
        public async Task SaveAs_ToAStream_WritesTheReport()
        {
            using RdlViewer viewer = await LoadViewer();
            using var stream = new MemoryStream();

            await viewer.SaveAs(stream, OutputPresentationType.PDF);

            byte[] pdf = stream.ToArray();
            Assert.That(Encoding.Latin1.GetString(pdf, 0, 5), Is.EqualTo("%PDF-"));
            Assert.That(IsEncrypted(pdf), Is.False);
        }

        [Test]
        public async Task SaveAs_ToAStream_RefusesSvg()
        {
            using RdlViewer viewer = await LoadViewer();
            Assert.ThrowsAsync<NotSupportedException>(() => viewer.SaveAs(new MemoryStream(), OutputPresentationType.SVG));
        }

        [Test]
        public async Task SaveAsWithDialog_Pdf_AsksForProtection_AndAppliesIt()
        {
            using RdlViewer viewer = await LoadViewer();
            using var host = new Form();
            host.Controls.Add(viewer);
            host.Show();

            string file = TempFile(".pdf");
            try
            {
                FileDialogAnswers.EnqueueSave(file);
                Task<bool> saving = viewer.SaveAsWithDialog(viewer);

                PdfSecurityDialog dlg = await OpenForm<PdfSecurityDialog>();
                dlg.ProtectCheck.Checked = true;
                dlg.UserPasswordBox.Text = "open";
                dlg.SaveButton.PerformClick();

                Assert.That(await saving, Is.True);
                Assert.That(IsEncrypted(await File.ReadAllBytesAsync(file)), Is.True);
            }
            finally
            {
                if (File.Exists(file))
                    File.Delete(file);
                host.Close();
            }
        }

        [Test]
        public async Task SaveAsWithDialog_ProtectionTurnedOff_OverridesTheViewersDefault()
        {
            using RdlViewer viewer = await LoadViewer();
            viewer.PdfSecurity = PdfSecurity.Protect("open");
            using var host = new Form();
            host.Controls.Add(viewer);
            host.Show();

            string file = TempFile(".pdf");
            try
            {
                FileDialogAnswers.EnqueueSave(file);
                Task<bool> saving = viewer.SaveAsWithDialog(viewer);

                PdfSecurityDialog dlg = await OpenForm<PdfSecurityDialog>();
                dlg.ProtectCheck.Checked = false;
                dlg.SaveButton.PerformClick();

                Assert.That(await saving, Is.True);
                Assert.That(IsEncrypted(await File.ReadAllBytesAsync(file)), Is.False);
            }
            finally
            {
                if (File.Exists(file))
                    File.Delete(file);
                host.Close();
            }
        }

        [Test]
        public async Task SaveAsWithDialog_UnknownExtension_SavesNothing()
        {
            using RdlViewer viewer = await LoadViewer();
            using var host = new Form();
            host.Controls.Add(viewer);
            host.Show();

            string file = TempFile(".txt");
            try
            {
                FileDialogAnswers.EnqueueSave(file);
                Task<bool> saving = viewer.SaveAsWithDialog(viewer);

                Form box = await OpenForm<Form>(f => f != host);      // the "not a valid file type" message
                box.Close();

                Assert.That(await saving, Is.False);
                Assert.That(File.Exists(file), Is.False);
            }
            finally
            {
                if (File.Exists(file))
                    File.Delete(file);
                host.Close();
            }
        }
    }
}
