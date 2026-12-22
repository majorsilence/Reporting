// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System.Linq;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlViewer.Shell;
using NUnit.Framework;
using SkiaSharp;

namespace Majorsilence.Reporting.RdlViewer.Tests
{
    // The find bar, the page thumbnails and the viewer's theme.
    [TestFixture]
    public class ViewerPanelTests
    {
        private ViewerHost _host;
        private RdlViewer Viewer => _host.Viewer;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        [SetUp]
        public void Open() => _host = new ViewerHost();

        [TearDown]
        public void Close() => _host.Dispose();

        // ── Find ─────────────────────────────────────────────────────────────────

        private string FindStatus => _host.Control<Label>("lStatus").Text;

        private void Search(string text)
        {
            Viewer.ShowFindPanel = true;
            _host.Control<TextBox>("tbFind").Text = text;
            _host.Until(() => FindStatus.Length > 0);
        }

        private void Key(Keys keys)
        {
            _host.Control<TextBox>("tbFind").Focus();
            HeadlessRenderer.KeyDown(_host.Form, keys);
        }

        [Test]
        public void TheFindBar_CountsTheMatches_AndGoesFromOneToTheNext()
        {
            _host.Open(TestReports.Pages(3));
            Search("page");
            Assert.That(FindStatus, Is.EqualTo("1 of 3"));

            Key(Keys.Enter);
            _host.Until(() => FindStatus == "2 of 3");
            Assert.That(Viewer.PageCurrent, Is.EqualTo(2), "the match is brought into view");

            _host.Click(_host.Control<ChromeButton>("bFindNext"));
            _host.Until(() => FindStatus == "3 of 3");
            Key(Keys.Shift | Keys.Enter);
            _host.Until(() => FindStatus == "2 of 3");
            _host.Click(_host.Control<ChromeButton>("bFindPrevious"));
            _host.Until(() => FindStatus == "1 of 3");
        }

        [Test]
        public void TheFindBar_SaysWhenNothingMatches_AndMatchCaseCounts()
        {
            _host.Open(TestReports.Pages(2));
            Search("nowhere");
            Assert.That(FindStatus, Does.Contain("not found").IgnoreCase);

            Search("PAGE");
            Assert.That(FindStatus, Is.EqualTo("1 of 2"));
            _host.Click(_host.Control<ChromeButton>("ckMatchCase"));
            _host.Until(() => FindStatus.Contains("not found", System.StringComparison.OrdinalIgnoreCase));
        }

        [Test]
        public void Escape_ClosesTheFindBar_AndTakesTheHighlightingAway()
        {
            _host.Open(TestReports.Pages(2));
            Search("page");
            Assert.That(Viewer.HighlightPageItem, Is.Not.Null);

            Key(Keys.Escape);
            Assert.That(Viewer.ShowFindPanel, Is.False);
            Assert.That(Viewer.HighlightPageItem, Is.Null);
            Assert.That(((ToolStripButton)_host.Item("Viewer.Find")).Checked, Is.False);
        }

        [Test]
        public void SearchingAfterAnotherReportWasOpened_SearchesThatOne()
        {
            _host.Open(TestReports.Pages(2));
            Search("page");
            _host.Open(TestReports.Pages(4));
            Key(Keys.Enter);
            _host.Until(() => FindStatus == "1 of 4");
        }

        // ── Thumbnails ───────────────────────────────────────────────────────────

        private ThumbnailPanel Thumbnails => Viewer.Thumbnails;

        private void ShowThumbnails(int pages)
        {
            _host.Open(TestReports.Pages(pages));
            Viewer.ShowThumbnails = true;
            _host.Until(() => Thumbnails.InView().All(Thumbnails.Drawn.Contains));
        }

        [Test]
        public void Thumbnails_AreOffUntilAskedFor_AndThenOneForEveryPage()
        {
            _host.Open(TestReports.Pages(12));
            Assert.That(Viewer.ShowThumbnails, Is.False);
            Assert.That(Thumbnails.Visible, Is.False);
            Assert.That(Thumbnails.Drawn, Is.Empty);

            Viewer.ShowThumbnails = true;
            Assert.That(Thumbnails.Visible, Is.True);
            Assert.That(Thumbnails.Count, Is.EqualTo(12));

            _host.Open(TestReports.Pages(4));
            Assert.That(Thumbnails.Count, Is.EqualTo(4), "of the report shown now");
        }

        [Test]
        public void OnlyTheThumbnailsInView_AreDrawn()
        {
            ShowThumbnails(200);

            Assert.That(Thumbnails.InView().Count(), Is.InRange(3, 12));
            Assert.That(Thumbnails.Drawn, Is.EquivalentTo(Thumbnails.InView()));

            Viewer.PageCurrent = 150;
            _host.Until(() => Thumbnails.Drawn.Contains(149));
            Assert.That(Thumbnails.InView(), Does.Contain(149), "the current page is brought into view");
            Assert.That(Thumbnails.Drawn, Does.Not.Contain(100), "nor are the pages passed on the way");
        }

        [Test]
        public void AThumbnail_IsAPictureOfItsPage()
        {
            ShowThumbnails(3);
            using SKBitmap shot = SKBitmap.Decode(_host.Paint());
            System.Drawing.Point corner = _host.Form.PointToClient(Thumbnails.PointToScreen(Thumbnails.PictureBounds(1).Location));
            System.Drawing.Rectangle page = Thumbnails.PictureBounds(1);

            int dark = 0;
            for (int x = 0; x < page.Width / 2; x++)
                for (int y = 0; y < page.Height / 3; y++)
                    if (shot.GetPixel(corner.X + x, corner.Y + y).Red < 200)
                        dark++;
            Assert.That(dark, Is.GreaterThan(0), "\"page 2\" is written at its top left");
            Assert.That(shot.GetPixel(corner.X + page.Width / 2, corner.Y + page.Height / 2), Is.EqualTo(SKColors.White));
        }

        [Test]
        public void AThumbnailThatCannotBeDrawn_LeavesOnlyItsOwnPageBlank()
        {
            _host.Open(TestReports.Pages(5));
            Viewer.ShowThumbnails = true;
            Thumbnails.Pages[1].AddObject(new PageRectangle { W = 100, H = 100 });     // without a style: drawing it throws
            int[] others = Thumbnails.InView().Where(p => p != 1).ToArray();
            Assert.That(others.Max(), Is.GreaterThan(1), "a page after it is in view");

            _host.Until(() => others.All(Thumbnails.Drawn.Contains));

            Assert.That(Thumbnails.Drawn, Does.Not.Contain(1));
        }

        [Test]
        public void ClickingAThumbnail_GoesToItsPage_AndTheCurrentOneIsMarked()
        {
            ShowThumbnails(5);
            Assert.That(Thumbnails.Current, Is.EqualTo(1));

            System.Drawing.Rectangle third = Thumbnails.PictureBounds(2);
            _host.Click(Thumbnails, new System.Drawing.Point(third.X + 20, third.Y + 20));

            Assert.That(Viewer.PageCurrent, Is.EqualTo(3));
            Assert.That(Thumbnails.Current, Is.EqualTo(3));

            HeadlessRenderer.KeyDown(_host.Form, Keys.Down);
            Assert.That(Viewer.PageCurrent, Is.EqualTo(4));

            Viewer.PageCurrent = 2;
            Assert.That(Thumbnails.Current, Is.EqualTo(2), "however the page was changed");
            Viewer.ShowThumbnails = false;
            Viewer.ShowThumbnails = true;
            Assert.That(Thumbnails.Current, Is.EqualTo(2), "from when they are shown again");

            using SKBitmap shot = SKBitmap.Decode(_host.Paint());
            SKColor Frame(int page)
            {
                System.Drawing.Rectangle picture = Thumbnails.PictureBounds(page);
                System.Drawing.Point side = _host.Form.PointToClient(Thumbnails.PointToScreen(new System.Drawing.Point(picture.X - 2, picture.Y + picture.Height / 2)));
                return shot.GetPixel(side.X, side.Y);
            }
            Assert.That(Frame(1), Is.Not.EqualTo(Frame(0)), "the current page's frame");
            Assert.That(Frame(2), Is.EqualTo(Frame(0)));
        }

        // ── Theme ────────────────────────────────────────────────────────────────

        [TestCase("Modern Light", false)]
        [TestCase("modern dark", true)]
        public void UseTheme_TakesTheThemesInsideTheAssembly_ForThisViewerOnly(string name, bool dark)
        {
            System.Drawing.Color application = Theme.BackgroundColor;

            ViewerThemeResult result = Viewer.UseTheme(name);

            Assert.That(result.Messages, Is.Empty);
            Assert.That(result.FellBack, Is.False);
            Assert.That(Theme.BackgroundColor, Is.EqualTo(application));
            using (Viewer.ThemeScope.Enter())
            {
                Assert.That(Theme.BackgroundColor, Is.Not.EqualTo(application));
                Assert.That(Theme.BackgroundColor.GetBrightness() < 0.5f, Is.EqualTo(dark));
            }
        }

        [Test]
        public void UseTheme_ThemesThisViewerOnly_AndThePageStaysWhite()
        {
            _host.Open(TestReports.Pages(1));
            Viewer.ZoomMode = ZoomEnum.FitPage;

            ViewerThemeResult result = Viewer.UseTheme("Dark");
            Assert.That(result.Messages, Is.Empty);
            Assert.That(result.FellBack, Is.False);
            for (int i = 0; i < 4; i++)
                _host.Until(() => true);
            _host.Paint();

            using SKBitmap shot = SKBitmap.Decode(_host.Paint());
            Assert.That(shot.GetPixel(600, 400), Is.EqualTo(SKColors.White), "the page");
            Assert.That(shot.GetPixel(300, 692).Red, Is.LessThan(120), "the ground round it");
        }

        [Test]
        public void TheDocumentMap_IsReadable_InADarkTheme()
        {
            Viewer.UseTheme("Dark");
            TreeView map = Viewer.Controls.OfType<TreeView>().Single();
            Assert.That(map.BackColor.GetBrightness(), Is.LessThan(0.4f));
            Assert.That(map.ForeColor.GetBrightness(), Is.GreaterThan(0.6f));
        }

        [Test]
        public void ABadTheme_FallsBack_AndSaysWhy()
        {
            ViewerThemeResult result = Viewer.UseTheme("NoSuchTheme");
            Assert.That(result.FellBack, Is.True);
            Assert.That(result.Messages, Is.Not.Empty);

            Assert.That(Viewer.UseTheme("Custom", "/no/such/file.css").FellBack, Is.True);
            Assert.That(Viewer.UseThemeCss(":root { --not-a-variable-of-ours: 1px; }"), Is.Not.Null);
        }
    }
}
