// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.IO;
using System.Linq;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlViewer.Icons;
using NUnit.Framework;
using SkiaSharp;

namespace Majorsilence.Reporting.RdlViewer.Tests
{
    [TestFixture]
    public class ViewerToolstripTests
    {
        [OneTimeSetUp]
        public void Init()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            HeadlessRenderer.Use();
        }

        // The toolbar looked its images up under the old fyiReporting.RdlViewer resource names, found no
        // stream, and Majorsilence.Forms made a 1x1 placeholder of each: Open, Save As and Print had no icon.
        [Test]
        public void ToolbarImages_AreFound()
        {
            var toolbar = new ViewerToolstrip();

            foreach (ToolStripItem item in toolbar.Items.OfType<ToolStripItem>().Where(ShowsAPicture))
                AssertPicture(item);
            Assert.That(toolbar.Items.OfType<ToolStripItem>().Count(ShowsAPicture), Is.EqualTo(14));
            foreach (string name in new[] { "Viewer.Open", "Viewer.Export", "Viewer.Print" })
                Assert.That(Item(toolbar, name).Image, Is.Not.Null, name);
        }

        private static ToolStripItem Item(ViewerToolstrip toolbar, string name) => toolbar.Items.OfType<ToolStripItem>().Single(i => i.Name == name);

        private static bool ShowsAPicture(ToolStripItem item) =>
            item is ToolStripButton || item is ToolStripDropDownButton && item.Name != "Viewer.Zoom";

        private static void AssertPicture(ToolStripItem item)
        {
            Assert.That(item.Image, Is.Not.Null, item.Name);
            Assert.That(item.Image.Width, Is.EqualTo(16), item.Name);
            Assert.That(item.Image.Height, Is.EqualTo(16), item.Name);
            Assert.That(Ink((Majorsilence.Forms.Drawing.Bitmap)item.Image).A, Is.GreaterThan(128), item.Name + " is blank");
        }

        // The colour of the most opaque pixel: what the picture is drawn in.
        private static System.Drawing.Color Ink(Majorsilence.Forms.Drawing.Bitmap picture) =>
            Enumerable.Range(0, picture.Width).SelectMany(x => Enumerable.Range(0, picture.Height).Select(y => picture.GetPixel(x, y)))
                .OrderByDescending(p => p.A).First();

        [Test]
        public void TheExportMenu_HasEveryFormatTheSaveDialogHas_EachWithItsPicture()
        {
            var toolbar = new ViewerToolstrip();
            var menu = (ToolStripDropDownButton)Item(toolbar, "Viewer.Export");

            Assert.That(menu.DropDownItems.OfType<ToolStripMenuItem>().Select(i => i.Name.Replace(ViewerIcons.ExportPrefix, "")), Is.EqualTo(new[]
                { "pdf", "xml", "html", "csv", "rtf", "tif", "xlsx.Table", "xlsx", "mht", "docx", "svg", "pptx" }));
            foreach (ToolStripMenuItem item in menu.DropDownItems.OfType<ToolStripMenuItem>())
                AssertPicture(item);
        }

        [TestCase("xlsx.Table", OutputPresentationType.ExcelTableOnly)]
        [TestCase("xlsx", OutputPresentationType.Excel2007)]
        [TestCase("pdf", OutputPresentationType.PDF)]
        [TestCase("docx", OutputPresentationType.Word)]
        public void AFormat_IsSavedAsItsType(string id, OutputPresentationType type)
        {
            Assert.That(ViewerExport.Formats().Single(f => f.Id == id).Type, Is.EqualTo(type));
        }

        [Test]
        public void WithoutAViewer_NothingCanBeDone_AndSettingAnotherOneLetsTheFirstGo()
        {
            var toolbar = new ViewerToolstrip();
            Assert.That(toolbar.Items.OfType<ToolStripItem>().Where(ShowsAPicture).Where(i => i.Enabled).Select(i => i.Name), Is.Empty);

            using var first = new RdlViewer();
            using var second = new RdlViewer();
            toolbar.Viewer = first;
            Assert.That(first.WarningsShownElsewhere, Is.True);
            Assert.That(first.OpenReport != null, Is.True);
            toolbar.Viewer = second;
            Assert.That(first.WarningsShownElsewhere, Is.False);
            Assert.That(first.OpenReport == null, Is.True);
            toolbar.Viewer = null;
            Assert.That(Item(toolbar, "Viewer.Open").Enabled, Is.False);
        }

        [Test]
        public void WhatIsEnabled_FollowsTheReportAndThePage()
        {
            using var host = new ViewerHost();
            string[] Enabled() => host.Toolbar.Items.OfType<ToolStripItem>().Where(ShowsAPicture).Where(i => i.Enabled && i.Visible)
                .Select(i => i.Name.Substring("Viewer.".Length)).ToArray();

            Assert.That(Enabled(), Is.EqualTo(new[] { "Open" }), "no report");

            host.Open(TestReports.Pages(3));
            string[] always = { "Open", "Export", "Print", "ZoomOut", "ZoomIn", "Find", "SelectTool", "Thumbnails" };
            Assert.That(Enabled(), Is.EquivalentTo(always.Concat(new[] { "NextPage", "LastPage" })), "the first page of a report without a map");

            Click(host, "Viewer.LastPage");
            Assert.That(host.Viewer.PageCurrent, Is.EqualTo(3));
            Assert.That(Enabled(), Is.EquivalentTo(always.Concat(new[] { "FirstPage", "PreviousPage" })), "the last page");

            Click(host, "Viewer.PreviousPage");
            Assert.That(host.Viewer.PageCurrent, Is.EqualTo(2));

            host.Open(TestReports.Pages(1, labels: true));
            Assert.That(Enabled(), Is.EquivalentTo(always.Append("DocumentMap")), "one page, with a map");
        }

        private static void Click(ViewerHost host, string item) => host.Item(item).PerformClick();

        // ── The page box ─────────────────────────────────────────────────────────

        private static ToolStripTextBox PageBox(ViewerHost host) => (ToolStripTextBox)host.Item("Viewer.PageBox");

        [TestCase("4", 4)]
        [TestCase(" 2 ", 2)]
        [TestCase("99", 5)]
        [TestCase("0", 1)]
        [TestCase("-3", 1)]
        [TestCase("two", 3)]
        [TestCase("", 3)]
        [TestCase("99999999999999", 3)]
        public void ThePageBox_GoesToThePageTyped_OrTheNearestThereIs_AndPutsBackWhatIsNoNumber(string typed, int expected)
        {
            using var host = new ViewerHost();
            host.Open(TestReports.Pages(5));
            host.Viewer.PageCurrent = 3;
            Assert.That(PageBox(host).Text, Is.EqualTo("3"));
            Assert.That(host.Item("Viewer.PageCount").Text, Is.EqualTo("of 5"));

            PageBox(host).TextBox.Focus();
            PageBox(host).Text = typed;
            HeadlessRenderer.KeyDown(host.Form, Keys.Enter);

            Assert.That(host.Viewer.PageCurrent, Is.EqualTo(expected));
            Assert.That(PageBox(host).Text, Is.EqualTo(expected.ToString()));
        }

        [Test]
        public void ThePageBox_WorksWhenEveryPageIsInView()
        {
            using var host = new ViewerHost();
            host.Open(TestReports.Pages(3));
            host.Viewer.Zoom = 0.25f;
            host.Paint();

            PageBox(host).TextBox.Focus();
            PageBox(host).Text = "2";
            HeadlessRenderer.KeyDown(host.Form, Keys.Enter);

            Assert.That(host.Viewer.PageCurrent, Is.EqualTo(2));
            Assert.That(PageBox(host).Text, Is.EqualTo("2"));
        }

        // ── Zoom ─────────────────────────────────────────────────────────────────

        [Test]
        public void TheZoomMenu_FitsAndSetsLevels_AndItsNameSaysWhich()
        {
            using var host = new ViewerHost();
            host.Open(TestReports.Pages(3));
            var menu = (ToolStripDropDownButton)host.Item("Viewer.Zoom");
            void Choose(string name) => menu.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Name == name).PerformClick();

            Assert.That(menu.Text, Is.EqualTo("Fit width"), "how a viewer starts");

            Choose("Viewer.FitPage");
            Assert.That(host.Viewer.ZoomMode, Is.EqualTo(ZoomEnum.FitPage));
            Assert.That(menu.Text, Is.EqualTo("Fit page"));

            Choose("Viewer.Zoom.150");
            Assert.That(host.Viewer.Zoom, Is.EqualTo(1.5f));
            Assert.That(host.Viewer.ZoomMode, Is.EqualTo(ZoomEnum.UseZoom));
            Assert.That(menu.Text, Does.Contain("150"));

            Choose("Viewer.ActualSize");
            Assert.That(host.Viewer.Zoom, Is.EqualTo(1f));

            Choose("Viewer.FitWidth");
            Assert.That(host.Viewer.ZoomMode, Is.EqualTo(ZoomEnum.FitWidth));
        }

        [Test]
        public void ZoomInAndOut_StepThroughTheLevels_AndStopAtTheEnds()
        {
            using var host = new ViewerHost();
            host.Open(TestReports.Pages(1));
            host.Viewer.Zoom = 1.1f;

            Click(host, "Viewer.ZoomIn");
            Assert.That(host.Viewer.Zoom, Is.EqualTo(1.25f));
            Click(host, "Viewer.ZoomOut");
            Click(host, "Viewer.ZoomOut");
            Assert.That(host.Viewer.Zoom, Is.EqualTo(0.75f));

            for (int i = 0; i < 12; i++)
                Click(host, "Viewer.ZoomOut");
            Assert.That(host.Viewer.Zoom, Is.EqualTo(0.25f));
            for (int i = 0; i < 12; i++)
                Click(host, "Viewer.ZoomIn");
            Assert.That(host.Viewer.Zoom, Is.EqualTo(4f));
        }

        // ── The rest ─────────────────────────────────────────────────────────────

        [Test]
        public void Toggles_ShowWhatTheViewerShows_HoweverItWasChanged()
        {
            using var host = new ViewerHost();
            host.Open(TestReports.Pages(3, labels: true));
            bool On(string name) => ((ToolStripButton)host.Item(name)).Checked;

            Assert.That(On("Viewer.DocumentMap"), Is.True);
            Click(host, "Viewer.DocumentMap");
            Assert.That(host.Viewer.ShowDocumentMap, Is.False);
            Assert.That(On("Viewer.DocumentMap"), Is.False);

            host.Viewer.ShowThumbnails = true;
            host.Viewer.ShowFindPanel = true;
            host.Viewer.SelectTool = true;
            Assert.That(new[] { On("Viewer.Thumbnails"), On("Viewer.Find"), On("Viewer.SelectTool") }, Is.All.True);
            Click(host, "Viewer.Find");
            Assert.That(host.Viewer.ShowFindPanel, Is.False);
        }

        [Test]
        public void Export_AsksWhereAndSavesInThatFormat()
        {
            using var host = new ViewerHost();
            host.Open(TestReports.Pages(2));
            string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".csv");
            HeadlessRenderer.SaveFileResponse = _ => file;
            try
            {
                var menu = (ToolStripDropDownButton)host.Item("Viewer.Export");
                menu.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Name.EndsWith(".csv")).PerformClick();
                host.Until(() => File.Exists(file));
            }
            finally
            {
                HeadlessRenderer.SaveFileResponse = null;
                File.Delete(file);
            }
        }

        [Test]
        public void Warnings_AreCounted_OnTheToolbarInsteadOfTheViewersOwnBar()
        {
            using var host = new ViewerHost();
            host.Open(TestReports.Pages(1));
            Assert.That(host.Item("Viewer.Warnings").Visible, Is.False, "none");

            host.Open(TestReports.Pages(1).Replace("<Value>page 1</Value>", "<Value>page 1</Value><NotAnElement>x</NotAnElement>"));
            Assert.That(host.Viewer.State, Is.EqualTo(ViewerState.Report));
            Assert.That(host.Viewer.Messages, Is.Not.Empty);
            Assert.That(host.Item("Viewer.Warnings").Visible, Is.True);
            Assert.That(host.Item("Viewer.Warnings").Text, Is.EqualTo(host.Viewer.Messages.Count.ToString()));
            Assert.That(host.Control<Control>("_WarningButton").Visible, Is.False);
        }

        [Test]
        public void ChangingTheTheme_DrawsThePicturesAgainInItsColours()
        {
            using var host = new ViewerHost();
            System.Drawing.Color Drawn() => Ink((Majorsilence.Forms.Drawing.Bitmap)host.Item("Viewer.Print").Image);

            host.Viewer.UseTheme("Light");
            host.Toolbar.ThemeScope = host.Viewer.ThemeScope;
            Assert.That(Drawn().GetBrightness(), Is.LessThan(0.4f));

            host.Viewer.UseTheme("Dark");
            Assert.That(Drawn().GetBrightness(), Is.GreaterThan(0.6f));

            using SKBitmap shot = SKBitmap.Decode(host.Paint());
            Assert.That(shot.GetPixel(500, 400).Red, Is.LessThan(100), "the empty viewer is dark too");
        }
    }
}
