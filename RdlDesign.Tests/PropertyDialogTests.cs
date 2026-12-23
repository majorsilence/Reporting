// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlViewer.Shell;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlDesign.Tests
{
    // The property dialogs without a call that blocks (a browser has one thread): each test sees the call return while
    // the dialog, and what the dialog asks, is still up.
    [TestFixture]
    [NonParallelizable]
    public class PropertyDialogTests
    {
        private IDisposable _uiThread;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        [SetUp]
        public void SetUp()
        {
            HeadlessRenderer.Use();
            _uiThread = HeadlessRenderer.UseSynchronizationContext();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Form left in Application.OpenForms.Cast<Form>().Reverse().ToArray())
                left.Close();
            _uiThread.Dispose();
        }

        private static T Get<T>(object owner, string name) => DialogOutputTests.Get<T>(owner, name);
        private static T Tab<T>(Form dialog) => Get<List<UserControl>>(dialog, "_TabPanels").OfType<T>().Single();
        private static T[] Up<T>() where T : Form => Application.OpenForms.OfType<T>().Where(f => f.Visible).ToArray();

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
        }

        private static async Task<T> Finish<T>(Task<T> call)
        {
            HeadlessRenderer.PumpUntil(() => call.IsCompleted);
            return await call;
        }

        private static (PropertyDialog, XmlNode, Task<DialogResult>) TitleProperties()
        {
            DesignXmlDraw draw = DialogOutputTests.Draw();
            XmlNode title = DialogOutputTests.Named(draw, "Title");
            var dialog = new PropertyDialog(draw, new List<XmlNode> { title }, PropertyTypeEnum.ReportItems);
            return (dialog, title, dialog.ShowDialogAsync());
        }

        [Test]
        public async Task AValueThatIsNotValid_IsExplained_AndNothingIsApplied([Values("bOK", "bApply")] string button)
        {
            var (dialog, title, answer) = TitleProperties();
            using var _ = dialog;
            string left = title.SelectSingleNode("*[local-name()='Left']").InnerText;
            Tab<PositionCtl>(dialog).Controls.Find("tbTop", true).Single().Text = "tall";
            Get<TextBox>(Tab<PositionCtl>(dialog), "tbLeft").Text = "2in";

            Get<Button>(dialog, button).PerformClick();
            Answer("OK");

            Assert.That(dialog.Visible, Is.True, "it stays open to be put right");
            Assert.That(dialog.Changed, Is.False);
            Assert.That(title.SelectSingleNode("*[local-name()='Left']").InnerText, Is.EqualTo(left));

            Get<TextBox>(Tab<PositionCtl>(dialog), "tbTop").Text = "1in";
            Get<Button>(dialog, "bOK").PerformClick();
            Assert.That(await Finish(answer), Is.EqualTo(DialogResult.OK));
            Assert.That(title.SelectSingleNode("*[local-name()='Left']").InnerText, Is.EqualTo("2in"));
        }

        private static RdlUserControl Designer(string report)
        {
            var host = new Form { ClientSize = new System.Drawing.Size(1000, 700) };
            var designer = new RdlUserControl { Dock = DockStyle.Fill, SourceRdl = report };
            host.Controls.Add(designer);
            host.Show();
            return designer;
        }

        [Test]
        public async Task ADataSet_IsOnlyDeletedWhenTheUserSaysSo([Values] bool yes)
        {
            using RdlUserControl designer = Designer(DialogOutputTests.Report);
            Task call = designer.ShowDataSetDialogAsync("Sales");
            Assert.That(call.IsCompleted, Is.False, "it waits for an answer");
            var dialog = Shown<PropertyDialog>();

            Get<Button>(dialog, "bDelete").PerformClick();
            Answer(yes ? "Yes" : "No");
            if (!yes)
            {
                Assert.That(dialog.Visible, Is.True);
                Get<Button>(dialog, "bCancel").PerformClick();
            }

            HeadlessRenderer.PumpUntil(() => call.IsCompleted);
            await call;
            Assert.That(designer.GetDataSetNames(), Is.EqualTo(yes ? Array.Empty<string>() : new[] { "Sales" }));
        }

        [Test]
        public async Task TheDataSources_AreShownWithoutBlocking()
        {
            using RdlUserControl designer = Designer(DialogOutputTests.Report);
            Task call = designer.ShowDataSourcesDialogAsync();
            Assert.That(call.IsCompleted, Is.False, "it waits for an answer");

            Shown<DialogDataSources>().Close();

            HeadlessRenderer.PumpUntil(() => call.IsCompleted);
            await call;
        }

        // Found while the dialog is made, when nothing can be asked yet.
        [Test]
        public async Task RowsThatCannotBeRead_AreExplainedOnceTheDialogIsUp([Values("Yes", "No")] string seeMore)
        {
            string report = DialogOutputTests.Report.Replace("</Fields>",
                "</Fields><Rows><Row><Region>East</Region><Total>many</Total></Row><Row><Region>West</Region><Total>few</Total></Row></Rows>");
            using RdlUserControl designer = Designer(report);
            Task call = designer.ShowDataSetDialogAsync("Sales");
            Assert.That(call.IsCompleted, Is.False, call.Exception?.ToString());
            var dialog = Shown<PropertyDialog>();
            Get<SidePages>(dialog, "tcProps").SelectedIndex = Get<List<UserControl>>(dialog, "_TabPanels").FindIndex(t => t is DataSetRowsCtl);

            Answer(seeMore);
            if (seeMore == "Yes")
                Answer("No");
            Application.DoEvents();
            Assert.That(Up<MessageBoxForm>(), Is.Empty);
            Assert.That(dialog.Visible, Is.True);

            var rows = Get<System.Data.DataTable>(Tab<DataSetRowsCtl>(dialog), "_DataTable").Rows;
            Assert.That(rows.Cast<System.Data.DataRow>().Select(r => (r["Region"], r["Total"])),
                Is.EqualTo(new object[] { ((object)"East", (object)DBNull.Value), ((object)"West", (object)DBNull.Value) }));

            Get<Button>(dialog, "bCancel").PerformClick();
            HeadlessRenderer.PumpUntil(() => call.IsCompleted);
            await call;
        }

        [Test]
        public void TheSelectedItem_ShowsItsPropertiesWithoutBlocking()
        {
            using RdlUserControl designer = Designer(DialogOutputTests.Report);
            DesignCtl surface = Get<RdlEditPreview>(designer, "rdlEditPreview1").DesignCtl;
            var draw = Get<DesignXmlDraw>(surface, "_DrawPanel");
            draw.SetSelection(DialogOutputTests.Named(draw, "Title"), false);

            Task call = surface.ShowPropertiesAsync();
            Assert.That(call.IsCompleted, Is.False, "it waits for an answer");
            Get<Button>(Shown<PropertyDialog>(), "bCancel").PerformClick();
            HeadlessRenderer.PumpUntil(() => call.IsCompleted);
        }
    }
}
