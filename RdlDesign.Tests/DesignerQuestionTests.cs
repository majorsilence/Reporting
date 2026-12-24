// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Xml;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.Rdl.Utility;
using Majorsilence.Reporting.RdlDesign.Resources;
using Majorsilence.Reporting.RdlViewer;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlDesign.Tests
{
    // What the design surface and its dialogs ask or say. None of it may block (a browser has one thread), so each test
    // sees the call return while the question is still up.
    [TestFixture]
    [NonParallelizable]
    public class DesignerQuestionTests
    {
        private IDisposable _uiThread;
        private Form _host;
        private DesignCtl _surface;
        private DesignXmlDraw _draw;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        [SetUp]
        public void SetUp()
        {
            HeadlessRenderer.Use();
            _uiThread = HeadlessRenderer.UseSynchronizationContext();
            _host = new Form { ClientSize = new System.Drawing.Size(1000, 700) };
            var designer = new RdlUserControl { Dock = DockStyle.Fill, SourceRdl = DialogOutputTests.Report };
            _host.Controls.Add(designer);
            _host.Show();
            _surface = Get<RdlEditPreview>(designer, "rdlEditPreview1").DesignCtl;
            _draw = Get<DesignXmlDraw>(_surface, "_DrawPanel");
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Form left in Application.OpenForms.Cast<Form>().Reverse().ToArray())
                left.Close();
            _host.Dispose();
            Clipboard.Clear();
            _uiThread.Dispose();
        }

        private static T Get<T>(object owner, string name) => DialogOutputTests.Get<T>(owner, name);
        private static T[] Up<T>() where T : Form => Application.OpenForms.OfType<T>().Where(f => f.Visible).ToArray();
        private XmlNode Named(string name) => DialogOutputTests.Named(_draw, name);

        private static T Shown<T>() where T : Form
        {
            HeadlessRenderer.PumpUntil(() => Up<T>().Length > 0);
            return Up<T>().Single();
        }

        private static void Answer(string button)
        {
            var asked = Shown<MessageBoxForm>();
            DialogStyleTests.Under(asked).OfType<Button>().First(b => b.Text.Replace("&", "") == button).PerformClick();
            HeadlessRenderer.PumpUntil(() => !asked.Visible);
            Application.DoEvents();
        }

        private void Call(string method, params object[] arguments) =>
            typeof(DesignCtl).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance, null, arguments.Select(a => a.GetType()).ToArray(), null)!
                .Invoke(_surface, arguments);

        // Presses the mouse in the middle of an item.
        private void Press(string item)
        {
            System.Drawing.RectangleF r = _draw.GetRectangle(Named(item));
            int x = Pixels("PixelsX", r.X + r.Width / 2), y = Pixels("PixelsY", r.Y + r.Height / 2);
            Call("DrawPanelMouseDown", _draw, new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
        }

        private int Pixels(string method, float points) =>
            Convert.ToInt32(typeof(DesignCtl).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(_surface, new object[] { points }));

        [Test]
        public void InsertingInACell_ReplacesWhatIsThere_OnlyWhenTheUserSaysSo([Values] bool yes)
        {
            _surface.CurrentInsert = "Rectangle";
            XmlNode cell = Named("txtRegion").ParentNode.ParentNode;

            Press("txtRegion");
            Assert.That(Named("txtRegion"), Is.Not.Null, "it asks first");
            Answer(yes ? "Yes" : "No");

            Assert.That(Named("txtRegion") == null, Is.EqualTo(yes));
            Assert.That(cell.SelectSingleNode("*[local-name()='ReportItems']/*[local-name()='Rectangle']") != null, Is.EqualTo(yes));
            if (!yes)
                Assert.That(_draw.SelectedList.Single(), Is.SameAs(Named("txtRegion")), "the click selects the item");
        }

        [Test]
        public void CopyingCellsOfATable_OffersTheWholeTable([Values] bool yes)
        {
            _draw.SetSelection(Named("hRegion"), false);
            _draw.AddSelection(Named("txtRegion"));

            Assert.That(_surface.SelectedText, Does.StartWith("<ReportItems><Textbox"), "reading the selection asks nothing");
            Assert.That(Up<MessageBoxForm>(), Is.Empty);

            _surface.Copy();
            Answer(yes ? "Yes" : "No");
            Assert.That(Clipboard.GetText(), Does.StartWith(yes ? "<ReportItems><Table" : "<ReportItems><Textbox"));
        }

        [Test]
        public void CuttingCellsOfATable_WaitsForTheAnswer()
        {
            _draw.SetSelection(Named("hRegion"), false);
            _draw.AddSelection(Named("txtRegion"));

            _surface.Cut();
            Assert.That(Named("txtRegion").ParentNode, Is.Not.Null);
            Answer("No");

            Assert.That(Clipboard.GetText(), Does.Contain("txtRegion"));
            Assert.That(Named("txtRegion"), Is.Null);
        }

        [TestCase("Chart", typeof(DialogNewChart))]
        [TestCase("Matrix", typeof(DialogNewMatrix))]
        [TestCase("Table", typeof(DialogNewTable))]
        public void ANewDataRegion_ThatIsCancelled_LeavesTheReportAlone(string type, Type dialog)
        {
            Assert.That(_draw.ReportNames, Is.Not.Null);     // names what has none, which is not the insert's doing
            string before = _draw.ReportDocument.OuterXml;
            bool cancelled = false;
            _surface.InsertCancelled += (_, _) => cancelled = true;
            _surface.CurrentInsert = type;
            Press("Box");
            HeadlessRenderer.PumpUntil(() => Up<Form>().Any(dialog.IsInstanceOfType));
            Assert.That(cancelled, Is.False, "it waits for an answer");

            Get<Button>(Up<Form>().Single(dialog.IsInstanceOfType), "bCancel").PerformClick();
            HeadlessRenderer.PumpUntil(() => cancelled);

            Assert.That(_draw.ReportDocument.OuterXml, Is.EqualTo(before));
            Assert.That(_surface.CurrentInsert, Is.Null);
        }

        [Test]
        public void ANewTable_IsInsertedOnceItsDialogIsAnswered()
        {
            bool inserted = false;
            _surface.ReportItemInserted += (_, _) => inserted = true;
            _surface.CurrentInsert = "Table";
            Press("Box");
            var dialog = Shown<DialogNewTable>();
            Get<ListBox>(dialog, "lbFields").SelectedIndex = 0;
            Get<Button>(dialog, "bRight").PerformClick();
            Get<Button>(dialog, "bOK").PerformClick();
            HeadlessRenderer.PumpUntil(() => inserted);

            Assert.That(Named("Box").SelectNodes(".//*[local-name()='Table']")!.Count, Is.EqualTo(1));
        }

        // The dialog of one property page checks what was entered, as the property dialog does.
        [Test]
        public async Task ASinglePagesDialog_DoesNotApplyWhatIsNotValid()
        {
            using var dialog = new SingleCtlDialog(_surface, _draw, new List<XmlNode> { Named("Title") }, SingleCtlTypeEnum.VisibilityCtl, null);
            string before = _draw.ReportDocument.OuterXml;
            var page = new Refusing();
            typeof(SingleCtlDialog).GetField("_Ctl", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(dialog, page);
            Task<DialogResult> answer = dialog.ShowDialogAsync(_host);

            Get<Button>(dialog, "bOK").PerformClick();
            Application.DoEvents();      // whatever the click left to do
            Assert.That(dialog.Visible, Is.True, "it stays open to be put right");
            Assert.That(page.Applied, Is.False);
            Assert.That(_draw.ReportDocument.OuterXml, Is.EqualTo(before));

            page.Valid = true;
            Get<Button>(dialog, "bOK").PerformClick();
            HeadlessRenderer.PumpUntil(() => answer.IsCompleted);
            Assert.That(await answer, Is.EqualTo(DialogResult.OK));
            Assert.That(page.Applied, Is.True);
        }

        private sealed class Refusing : IProperty
        {
            internal bool Valid, Applied;
            public void Apply() => Applied = true;
            public Task<bool> IsValidAsync() => Task.FromResult(Valid);
        }

        [Test]
        public void EmbeddedImages_NeedDifferentNames()
        {
            using var dialog = new DialogEmbeddedImages(_draw);
            Task<DialogResult> answer = dialog.ShowDialogAsync(_host);
            ListBox images = Get<ListBox>(dialog, "lbImages");
            images.Items.Add(new EmbeddedImageValues("logo") { MIMEType = "image/png", ImageData = "" });
            images.Items.Add(new EmbeddedImageValues("logo") { MIMEType = "image/png", ImageData = "" });

            Get<Button>(dialog, "bOK").PerformClick();
            Answer("OK");
            Assert.That(answer.IsCompleted, Is.False, "it stays open to be put right");
            Assert.That(_draw.ReportDocument.SelectSingleNode("//*[local-name()='EmbeddedImages']"), Is.Null);
        }

        [Test]
        public void SettingsThatCannotBeRead_AreExplainedOnceTheOptionsAreUp()
        {
            string folder = "DesignerQuestionTests" + Guid.NewGuid().ToString("N");
            ReportingBranding.Current.SettingsFolderName = folder;
            string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), folder, "config.xml");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, "<config><port>");
                using var designer = new RdlDesigner("DesignerQuestionTests", false);
                using var options = new DialogToolOptions(designer);
                Assert.That(Up<MessageBoxForm>(), Is.Empty, "not before the dialog is up");
                _ = options.ShowDialogAsync();
                Answer("OK");
                Assert.That(Get<TextBox>(options, "tbPort").Text, Is.EqualTo("8080"), "the defaults are used");

                Get<TextBox>(options, "tbRecentFilesMax").Text = "many";
                Get<Button>(options, "bOK").PerformClick();
                Answer("OK");
                Assert.That(options.Visible, Is.True, "it stays open to be put right");
            }
            finally
            {
                ReportingBranding.Current = new ReportingBranding();
                Paths.ApplicationFolderName = "MajorsilenceReporting";
                foreach (var f in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData })
                {
                    string dir = Path.Combine(Environment.GetFolderPath(f), folder);
                    if (Directory.Exists(dir))
                        Directory.Delete(dir, true);
                }
            }
        }

        [Test]
        public void AReportThatIsNotXml_IsExplained_AndOpensAsText()
        {
            string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".rdl");
            File.WriteAllText(file, "<Report><Body>");
            try
            {
                var designer = _host.Controls.OfType<RdlUserControl>().Single();
                designer.OpenFile(new Uri(file));
                Answer("OK");
                Assert.That(Get<RdlEditPreview>(designer, "rdlEditPreview1").DesignTab, Is.EqualTo(DesignTabs.Edit));
                Assert.That(Get<RdlEditPreview>(designer, "rdlEditPreview1").Text, Is.EqualTo("<Report><Body>"));
            }
            finally
            {
                File.Delete(file);
            }
        }
    }
}
