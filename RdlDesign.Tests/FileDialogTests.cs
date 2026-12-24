// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Xml.Linq;
using Majorsilence.Forms;
using Majorsilence.Forms.Automation;
using Majorsilence.Forms.Backends;
using Majorsilence.Forms.Headless;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlDesign.Resources;
using Majorsilence.Reporting.RdlViewer;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlDesign.Tests
{
    // The dialogs around the report's file: open, save, passkey and pass phrase. None may block (a browser
    // has one thread), so each test sees the call return before the dialog is answered.
    [TestFixture]
    [NonParallelizable]
    public class FileDialogTests
    {
        private const string Rdl = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>8in</Width>
  <Body><Height>4in</Height></Body>
</Report>";
        private const string Passkey = "0123456789abcdefghijkg==";

        private RdlDesigner _designer;
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            _designer = new RdlDesigner("FileDialogTests", false);
            _folder = Path.Combine(Path.GetTempPath(), "designer-files-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
        }

        [TearDown]
        public void TearDown()
        {
            FileDialogAnswers.Clear();
            _designer.Dispose();
            Directory.Delete(_folder, true);
        }

        private string FileNamed(string name) => Path.Combine(_folder, name);

        private async Task<DesignerDocument> OpenAsync(string name)
        {
            File.WriteAllText(FileNamed(name), Rdl);
            return await _designer.OpenDocumentAsync(new Uri(FileNamed(name)), null, false);
        }

        // The dialog on top. The call has to have returned for this to see it.
        private static T Waiting<T>(Task call) where T : Form
        {
            Assert.That(call.IsCompleted, Is.False, "it waits for an answer");
            T dialog = Application.OpenForms.OfType<T>().LastOrDefault(f => f.Visible);
            Assert.That(dialog, Is.Not.Null, "no " + typeof(T).Name + " is up");
            return dialog;
        }

        private static async Task Finish(Task call)
        {
            HeadlessRenderer.PumpUntil(() => call.IsCompleted);
            await call;
        }

        // Types in the prompt that is up, and closes it.
        private static void Type(Task call, string text)
        {
            Form prompt = Waiting<Form>(call);
            prompt.Controls.OfType<TextBox>().Single().Text = text;
            prompt.Controls.OfType<Button>().Single().PerformClick();
        }

        private static void CloseMessage(Task call) =>
            Shown<MessageBoxForm>(call).Close();

        private static T Shown<T>(Task call) where T : Form
        {
            HeadlessRenderer.PumpUntil(() => call.IsCompleted || Application.OpenForms.OfType<T>().Any(f => f.Visible));
            return Waiting<T>(call);
        }

        [Test]
        public async Task AnEncryptedReport_IsSavedAndOpenedWithItsPasskey()
        {
            DesignerDocument report = await OpenAsync("plain.rdl");
            XDocument saved = XDocument.Parse(report.GetRdlText());
            FileDialogAnswers.EnqueueSave(FileNamed("secret.encrypted"));

            Task<bool> save = report.FileSaveAs();
            Shown<Form>(save);
            Type(save, Passkey);
            await Finish(save);

            Assert.That(save.Result, Is.True);
            Assert.That(File.ReadAllText(FileNamed("secret.encrypted")), Does.Not.Contain("<Report"));

            await report.CloseAsync();
            Task<DesignerDocument> open = _designer.OpenDocumentAsync(new Uri(FileNamed("secret.encrypted")), null, false);
            Shown<Form>(open);
            Type(open, Passkey);
            await Finish(open);
            Assert.That(XNode.DeepEquals(XDocument.Parse(open.Result.GetRdlText()), saved), Is.True, open.Result.GetRdlText());
        }

        [Test]
        public async Task AnEncryptedReport_WhoseKeyIsNoKey_IsNotSavedAsPlainText()
        {
            DesignerDocument report = await OpenAsync("plain.rdl");
            report.Modified = true;
            string file = FileNamed("secret.encrypted");
            File.WriteAllText(file, "what was there");
            FileDialogAnswers.EnqueueSave(file);

            Task<bool> save = report.FileSaveAs();
            Shown<Form>(save);
            Type(save, "abcd");         // three bytes: no AES key
            CloseMessage(save);
            await Finish(save);

            Assert.That(save.Result, Is.False);
            Assert.That(File.ReadAllText(file), Is.EqualTo("what was there"));
            Assert.That(report.Modified, Is.True);
            Assert.That(report.SourceFile.LocalPath, Is.EqualTo(FileNamed("plain.rdl")), "still the report it was");
        }

        [Test]
        public async Task ThePassPhrase_IsAskedForOnce_AndAgainAfterAWrongOne()
        {
            string dsr = FileNamed("shared.dsr");
            DataSourceReference.Create(dsr,
                "<ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=x.db</ConnectString></ConnectionProperties>", "right");
            IDesignerHost host = _designer;

            var wrong = DesignerUtility.GetSharedConnectionInfoAsync(host, dsr);
            Answer(wrong, "wrong");
            CloseMessage(wrong);
            await Finish(wrong);
            Assert.That(wrong.Result, Is.Null);

            var right = DesignerUtility.GetSharedConnectionInfoAsync(host, dsr);
            Answer(right, "right");
            await Finish(right);
            Assert.That(right.Result, Is.EqualTo(("SQLite", "Data Source=x.db")));

            Assert.That((await DesignerUtility.GetSharedConnectionInfoAsync(host, dsr)), Is.EqualTo(("SQLite", "Data Source=x.db")), "not asked again");
        }

        private static void Answer(Task call, string passPhrase)
        {
            var dialog = Shown<DataSourcePassword>(call);
            foreach (TextBox box in All(dialog).OfType<TextBox>())
                box.Text = passPhrase;
            All(dialog).OfType<Button>().Single(b => b.Name == "bOK").PerformClick();
        }

        private static IEnumerable<Control> All(Form form) =>
            form.Controls.Cast<Control>().SelectMany(Self);

        private static IEnumerable<Control> Self(Control c) =>
            new[] { c }.Concat(c.Controls.Cast<Control>().SelectMany(Self));

        [Test]
        public async Task TheEmbeddedDesigner_SavesUnderTheNameChosen_AndThenThere()
        {
            using var designer = new RdlUserControl { SourceRdl = Rdl };
            FileDialogAnswers.EnqueueSave(FileNamed("chosen.rdl"));

            Assert.That(await designer.FileSaveAsync(), Is.True);
            Assert.That(designer.SourceFile.LocalPath, Is.EqualTo(FileNamed("chosen.rdl")));

            File.Delete(FileNamed("chosen.rdl"));
            Assert.That(await designer.FileSaveAsync(), Is.True, "without asking again");
            Assert.That(File.ReadAllText(FileNamed("chosen.rdl")), Does.Contain("<Report"));

            FileDialogAnswers.EnqueueSave(null);
            Assert.That(await designer.FileSaveAsAsync(), Is.False, "cancelled");
        }

        // Save wrote the new report over the one that was open before it, without asking.
        [Test]
        public async Task TheEmbeddedDesigner_DoesNotSaveANewReport_OverTheOneThatWasOpen()
        {
            string open = FileNamed("open.rdl");
            File.WriteAllText(open, Rdl);
            using var designer = new RdlUserControl();
            await designer.OpenFileAsync(new Uri(open));
            Assert.That(designer.SourceFile, Is.Not.Null);

            // what File, New does with the report its wizard made
            var load = typeof(RdlUserControl).GetMethod("LoadReport", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(load.Invoke(designer, new object[] { null, Rdl.Replace("</Report>", "<Author>New</Author></Report>") }), Is.Null);
            FileDialogAnswers.EnqueueSave(FileNamed("new.rdl"));

            Assert.That(await designer.FileSaveAsync(), Is.True);
            Assert.That(File.ReadAllText(open), Is.EqualTo(Rdl));
            Assert.That(File.ReadAllText(FileNamed("new.rdl")), Does.Contain("<Author>New</Author>"));
        }

        [Test]
        public async Task ASaveHandler_SavesInPlaceOfAFile()
        {
            using var designer = new RdlUserControl { SourceRdl = Rdl };
            string saved = null;
            designer.SaveReportHandler = rdl => { saved = rdl; return Task.FromResult(true); };
            designer.Modified = true;

            Assert.That(await designer.FileSaveAsync(), Is.True);
            Assert.That(saved, Is.EqualTo(designer.GetRdlText()));
            Assert.That(designer.Modified, Is.False);
        }

        [Test]
        public async Task ASaveHandler_ThatDoesNotSave_LeavesTheReportModified()
        {
            using var designer = new RdlUserControl { SourceRdl = Rdl };
            designer.Modified = true;

            designer.SaveReportHandler = rdl => Task.FromResult(false);
            Assert.That(await designer.FileSaveAsync(), Is.False);
            Assert.That(designer.Modified, Is.True, "the user gave up");

            designer.SaveReportHandler = rdl => throw new InvalidOperationException("no room");
            Task<bool> save = designer.FileSaveAsync();
            CloseMessage(save);
            await Finish(save);
            Assert.That(save.Result, Is.False);
            Assert.That(designer.Modified, Is.True, "it failed");
        }

        [Test]
        public async Task WhatIsEditedWhileAHandlerSaves_IsStillUnsaved()
        {
            using var designer = new RdlUserControl { SourceRdl = Rdl };
            var server = new TaskCompletionSource<bool>();
            designer.SaveReportHandler = rdl => server.Task;
            designer.Modified = true;

            Task<bool> save = designer.FileSaveAsync();
            designer.SourceRdl = Rdl.Replace("</Report>", "<Author>Later</Author></Report>");
            designer.Modified = true;
            server.SetResult(true);
            await Finish(save);

            Assert.That(save.Result, Is.True);
            Assert.That(designer.Modified, Is.True);
        }

        [Test]
        public async Task TheEmbeddedDesigner_SaysWhenItCannotSave()
        {
            using var designer = new RdlUserControl { SourceRdl = Rdl };
            FileDialogAnswers.EnqueueSave(Path.Combine(_folder, "no such folder", "report.rdl"));

            Task<bool> save = designer.FileSaveAsAsync();
            CloseMessage(save);
            await Finish(save);

            Assert.That(save.Result, Is.False);
            Assert.That(designer.SourceFile, Is.Null);
        }

        [Test]
        public async Task ACopyOfAFileWithoutAPath_IsNotSavedTo_ButAskedAbout()
        {
            // what opening a file in a browser leaves the designer with
            string copy = PickedFiles.NewCopyPath("picked.rdl");
            File.WriteAllText(copy, Rdl);
            Assert.That(PickedFiles.IsCopy(new Uri(copy)), Is.True);
            Assert.That(PickedFiles.IsCopy(new Uri(FileNamed("picked.rdl"))), Is.False);

            DesignerDocument report = await _designer.OpenDocumentAsync(new Uri(copy), null, false);
            FileDialogAnswers.EnqueueSave(FileNamed("mine.rdl"));
            Assert.That(await report.FileSaveAsync(), Is.True);

            Assert.That(FileDialogAnswers.PendingSave, Is.Zero, "it asked where to");
            Assert.That(File.Exists(FileNamed("mine.rdl")), Is.True);
            Assert.That(report.SourceFile.LocalPath, Is.EqualTo(FileNamed("mine.rdl")));
            Assert.That(File.Exists(copy), Is.False, "nothing needs it any more");
        }

        [Test]
        public void OnlyCopiesAreReleased_AndOnlyTheUserCanReadThem()
        {
            string copy = PickedFiles.NewCopyPath("picked.rdl");
            File.WriteAllText(copy, Rdl);
            File.WriteAllText(FileNamed("own.rdl"), Rdl);
            if (!OperatingSystem.IsWindows())
                Assert.That(File.GetUnixFileMode(Path.GetDirectoryName(copy)),
                    Is.EqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute));

            PickedFiles.Release(null);
            PickedFiles.Release(new Uri(FileNamed("own.rdl")));
            PickedFiles.Release(new Uri(copy));

            Assert.That(File.Exists(FileNamed("own.rdl")), Is.True);
            Assert.That(File.Exists(copy), Is.False);
        }

        [Test]
        public async Task AReportOpenedWhileAnotherWaitsForItsPasskey_IsTheOneThatStays()
        {
            DesignerDocument report = await OpenAsync("plain.rdl");
            File.WriteAllText(FileNamed("secret.encrypted"), new EncryptionProvider.String.StringEncryption(Passkey).Encrypt(Rdl));
            File.WriteAllText(FileNamed("later.rdl"), Rdl.Replace("8in", "5in"));

            Task first = report.SetSourceFileAsync(new Uri(FileNamed("secret.encrypted")));
            Shown<Form>(first);
            Assert.That(report.SourceFile.LocalPath, Is.EqualTo(FileNamed("plain.rdl")), "still the report it shows");
            await report.SetSourceFileAsync(new Uri(FileNamed("later.rdl")));
            Type(first, Passkey);
            await Finish(first);

            Assert.That(report.SourceFile.LocalPath, Is.EqualTo(FileNamed("later.rdl")));
            Assert.That(report.GetRdlText(), Does.Contain("5in"));
        }

        [Test]
        public async Task TheEmbeddedDesigner_SaysWhenAFileIsNoReport_WithoutBlocking()
        {
            using var host = new Form { ClientSize = new System.Drawing.Size(1000, 700) };
            var designer = new RdlUserControl { Dock = DockStyle.Fill, SourceRdl = Rdl };
            host.Controls.Add(designer);
            host.Show();
            File.WriteAllText(FileNamed("broken.rdl"), "<Report>");

            Task open = designer.OpenFileAsync(new Uri(FileNamed("broken.rdl")));
            CloseMessage(open);
            await Finish(open);

            Assert.That(designer.GetRdlText(), Is.EqualTo("<Report>"), "shown as text, to be put right");
        }
    }
}
