// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Xml.Linq;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.RdlViewer.Icons;
using Majorsilence.Reporting.RdlViewer.Shell;
using Majorsilence.Reporting.RdlDesign.Tests;
using NUnit.Framework;
using Ids = Majorsilence.Reporting.RdlReader.ReaderCommandIds;

namespace Majorsilence.Reporting.RdlReader.Tests
{
    // The reader's window: reports on tabs, a ribbon in place of the menus, and what it keeps from one
    // run to the next. Its settings are in a folder of the test's own, never the user's.
    [TestFixture]
    public class ReaderShellTests
    {
        private string _folder;
        private string _settingsFolder;
        private string _usualSettingsFolder;
        private CultureInfo _culture;
        private IDisposable _context;
        private RdlReader _reader;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        [SetUp]
        public void SetUp()
        {
            HeadlessRenderer.Use();
            _context = HeadlessRenderer.UseSynchronizationContext();
            _culture = CultureInfo.CurrentUICulture;
            _usualSettingsFolder = ReportingBranding.Current.SettingsFolderName;
            _settingsFolder = "ReaderShellTests" + Guid.NewGuid().ToString("N");
            ReportingBranding.Current.SettingsFolderName = _settingsFolder;
            _folder = Path.Combine(Path.GetTempPath(), _settingsFolder);
            Directory.CreateDirectory(_folder);
        }

        [TearDown]
        public void TearDown()
        {
            _reader?.Close();
            _reader?.Dispose();
            _reader = null;
            string settings = Path.GetDirectoryName(ReaderState.FileName);
            Assert.That(settings, Does.EndWith(_settingsFolder));       // before anything is deleted
            if (Directory.Exists(settings))
                Directory.Delete(settings, true);
            Directory.Delete(_folder, true);
            ReportingBranding.Current.SettingsFolderName = _usualSettingsFolder;
            CultureInfo.CurrentUICulture = _culture;
            ThemeApplier.Apply(null, "Default", null);
            _context.Dispose();
        }

        // ── Helpers ──────────────────────────────────────────────────────────────

        private string Report(string name, int pages = 2, string parameters = "", bool labels = false)
        {
            string items = string.Concat(Enumerable.Range(1, pages).Select(n => $@"
    <Rectangle Name=""R{n}""><Top>{(n - 1) * 60}pt</Top><Left>0pt</Left><Width>380pt</Width><Height>50pt</Height>
      {(n > 1 ? "<PageBreakAtStart>true</PageBreakAtStart>" : "")}
      <ReportItems><Textbox Name=""T{n}""><Top>4pt</Top><Left>4pt</Left><Width>300pt</Width><Height>16pt</Height>
        <Value>{name} page {n}</Value>{(labels ? $"<Label>Section {n}</Label>" : "")}</Textbox></ReportItems>
    </Rectangle>"));
            string file = Path.Combine(_folder, name + ".rdl");
            File.WriteAllText(file, $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>400pt</Width>{parameters}
  <Body><Height>{pages * 60}pt</Height><ReportItems>{items}
  </ReportItems></Body>
  <PageHeight>300pt</PageHeight><PageWidth>500pt</PageWidth>
</Report>");
            return file;
        }

        private void Start()
        {
            _reader = new RdlReader { WindowState = FormWindowState.Normal };
            _reader.Show();
            Paint();
        }

        private byte[] Paint() => HeadlessRenderer.CapturePng(_reader, 1200, 760);

        private void Until(Func<bool> condition) => HeadlessRenderer.PumpUntil(() =>
        {
            if (condition())
                return true;
            Paint();
            return condition();
        }, TimeSpan.FromSeconds(20));

        private void Open(string file)
        {
            Task open = _reader.OpenDocumentAsync(new Uri(file));
            Until(() => open.IsCompleted);
            open.GetAwaiter().GetResult();
        }

        private RdlViewer.RdlViewer Viewer => _reader.ActiveDocument.Viewer;

        private TabControl Tabs => _reader.Chrome.DocumentRow.Controls.OfType<TabControl>().Single();

        private string[] TabNames => Tabs.TabPages.Cast<TabPage>().Select(t => t.Text).ToArray();

        private void Run(string command)
        {
            Assert.That(_reader.Chrome.Commands[command].CanExecute, Is.True, command);
            _reader.Chrome.Commands[command].Execute();
        }

        private static void WriteState(string xml)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ReaderState.FileName));
            File.WriteAllText(ReaderState.FileName, xml);
        }

        // ── Tabs ─────────────────────────────────────────────────────────────────

        [Test]
        public void WithNothingOpen_TheWindowSaysSo_AndItsButtonOpensReports()
        {
            Start();
            var empty = _reader.Controls.OfType<Panel>().Single(p => p.Name == "documentPanel").Controls.OfType<ViewerStatePanel>().Single();
            Assert.That(empty.Visible, Is.True);
            Assert.That(empty.State, Is.EqualTo(ViewerState.Empty));

            string a = Report("a"), b = Report("b");
            HeadlessRenderer.OpenFileResponse = _ => new[] { a, b };
            try
            {
                System.Drawing.Point button = _reader.PointToClient(empty.Buttons.Single().PointToScreen(new System.Drawing.Point(10, 10)));
                HeadlessRenderer.Click(_reader, button.X, button.Y);
                Until(() => _reader.Documents.Count == 2 && Viewer.PageCount == 2);
            }
            finally
            {
                HeadlessRenderer.OpenFileResponse = null;
            }
            Assert.That(TabNames, Is.EqualTo(new[] { "a.rdl", "b.rdl" }));
            Assert.That(empty.Visible, Is.False);
        }

        [Test]
        public void EachReport_HasATab_AndOnlyTheChosenOneShows()
        {
            Start();
            Open(Report("a", 2));
            Open(Report("b", 3));

            Assert.That(TabNames, Is.EqualTo(new[] { "a.rdl", "b.rdl" }));
            Assert.That(_reader.ActiveDocument.Title, Is.EqualTo("b.rdl"));
            Assert.That(_reader.Text, Does.EndWith(" - [b.rdl]"));
            Assert.That(_reader.Documents.Select(d => d.Visible), Is.EqualTo(new[] { false, true }));

            Tabs.SelectedIndex = 0;     // as a click on it does
            Assert.That(_reader.ActiveDocument.Title, Is.EqualTo("a.rdl"));
            Assert.That(_reader.Documents.Select(d => d.Visible), Is.EqualTo(new[] { true, false }));
            Assert.That(Viewer.PageCount, Is.EqualTo(2));
        }

        [Test]
        public void OpeningAReportThatIsOpen_ShowsItsTab_AndOpensNoOther()
        {
            Start();
            string a = Report("a");
            Open(a);
            Open(Report("b"));
            Open(a);

            Assert.That(TabNames, Is.EqualTo(new[] { "a.rdl", "b.rdl" }));
            Assert.That(_reader.ActiveDocument.Title, Is.EqualTo("a.rdl"));
            Assert.That(Tabs.SelectedIndex, Is.Zero);
        }

        [Test]
        public void ClosingReports_ShowsTheOneBefore_AndInTheEndNone()
        {
            Start();
            foreach (string name in new[] { "a", "b", "c" })
                Open(Report(name));
            ReaderDocument closed = _reader.ActiveDocument;

            Run(Ids.FileClose);
            Assert.That(_reader.ActiveDocument.Title, Is.EqualTo("b.rdl"));
            Assert.That(Tabs.SelectedTab.Text, Is.EqualTo("b.rdl"));
            Assert.That(closed.IsDisposed, Is.True);

            _reader.CloseDocument(_reader.Documents[0]);
            Assert.That(_reader.ActiveDocument.Title, Is.EqualTo("b.rdl"), "closing another leaves it");
            Assert.That(Tabs.SelectedTab.Text, Is.EqualTo("b.rdl"));

            Run(Ids.FileClose);
            Assert.That(_reader.ActiveDocument, Is.Null);
            Assert.That(TabNames, Is.Empty);
            Assert.That(_reader.Text, Does.Not.Contain("["));
            Assert.That(_reader.Chrome.Commands[Ids.FileClose].CanExecute, Is.False);
            Paint();
        }

        [Test]
        public void CloseAll_ClosesEveryReport()
        {
            Start();
            foreach (string name in new[] { "a", "b", "c" })
                Open(Report(name));
            _reader.ActivateDocument(_reader.Documents[1]);

            Run(Ids.WindowCloseAll);
            Assert.That(_reader.Documents, Is.Empty);
            Assert.That(TabNames, Is.Empty);
        }

        [Test]
        public void AReportThatCannotBeRead_IsOnItsTab_SayingWhy()
        {
            Start();
            string bad = Path.Combine(_folder, "bad.rdl");
            File.WriteAllText(bad, "<Report>");
            Open(bad);

            Assert.That(TabNames, Is.EqualTo(new[] { "bad.rdl" }));
            Assert.That(Viewer.State, Is.EqualTo(ViewerState.Error));
        }

        [Test]
        public void NothingOfTheMdiWindow_IsLeft()
        {
            Start();
            Open(Report("a"));

            Assert.That(_reader.IsMdiContainer, Is.False);
            Assert.That(_reader.MdiChildren, Is.Empty);
            Assert.That(typeof(RdlReader).Assembly.GetTypes().Select(t => t.Name), Does.Not.Contain("MDIChild"));
            Assert.That(_reader.Controls.OfType<MenuStrip>(), Is.Empty);
            Assert.That(_reader.Controls.OfType<ToolStrip>().Where(t => t.GetType() == typeof(ToolStrip)), Is.Empty);
        }

        // ── Commands ─────────────────────────────────────────────────────────────

        private static IEnumerable<ToolStripItem> Below(ToolStripItem item) => new[] { item }.Concat(
            item is ToolStripDropDownItem menu ? menu.DropDownItems.OfType<ToolStripItem>().SelectMany(Below) : Enumerable.Empty<ToolStripItem>());

        private IEnumerable<ToolStripItem> RibbonItems() =>
            _reader.Chrome.Ribbon.TabPages.Cast<RibbonTabPage>().SelectMany(p => p.Groups.Cast<RibbonItemGroup>()).SelectMany(g => g.Items.Cast<MenuItem>())
                .SelectMany(i => i is RibbonItemStack stack ? stack.Rows.SelectMany(r => r.Items.Cast<MenuItem>()) : new[] { i })
                .OfType<ToolStripItem>().Concat(new[] { (ToolStripItem)_reader.Chrome.Ribbon.ApplicationButton }).SelectMany(Below);

        // What the menus of the MDI window offered, but for arranging its child windows.
        [TestCase(Ids.FileOpen)]
        [TestCase(Ids.FileClose)]
        [TestCase(Ids.FileSaveAs)]
        [TestCase(Ids.FilePrint)]
        [TestCase(Ids.FileExit)]
        [TestCase(Ids.EditSelectTool)]
        [TestCase(Ids.EditCopy)]
        [TestCase(Ids.EditFind)]
        [TestCase(Ids.ZoomTo)]
        [TestCase(Ids.ZoomActualSize)]
        [TestCase(Ids.ZoomFitPage)]
        [TestCase(Ids.ZoomFitWidth)]
        [TestCase(Ids.LayoutSinglePage)]
        [TestCase(Ids.LayoutContinuous)]
        [TestCase(Ids.LayoutFacing)]
        [TestCase(Ids.LayoutContinuousFacing)]
        [TestCase(Ids.WindowCloseAll)]
        [TestCase(Ids.HelpAbout)]
        public void EveryCommandTheMenusHad_IsOnTheRibbonOrTheFileMenu(string command)
        {
            Start();
            Assert.That(_reader.Chrome.Ribbon.ApplicationButton.Visible, Is.True, "the File menu");
            Assert.That(RibbonItems().Select(i => _reader.Chrome.CommandFor(i)?.Id), Does.Contain(command));
        }

        [Test]
        public void TheAboutBox_LooksLikeTheDesigners_AndKeepsTheLicenceNotice()
        {
            var opened = new List<string>();
            Action<string> usual = DialogAbout.OpenUrl;
            DialogAbout.OpenUrl = opened.Add;
            try
            {
                using var about = new DialogAbout();
                about.Show();
                HeadlessRenderer.CapturePng(about, about.ClientSize.Width, about.ClientSize.Height);
                Control[] all = Under(about.Controls.OfType<Control>()).ToArray();
                Assert.That(all.OfType<PictureBox>(), Is.Empty, "the picture of the product's former name");
                DialogHeader header = all.OfType<DialogHeader>().Single();
                Assert.That(all.OfType<Label>().Select(l => l.Text), Does.Contain("Majorsilence Reporting Reader"));
                Assert.That(header.About, Does.StartWith("Version "));
                Assert.That(all.OfType<TextBox>().Single().Text,
                    Does.Contain("fyiReporting Software, LLC").And.Contain("Peter Gill").And.Contain("Apache License"), "the notice the licence requires");

                foreach (LinkLabel link in all.OfType<LinkLabel>())
                {
                    Point p = about.PointToClient(link.PointToScreen(new Point(20, link.Height / 2)));
                    HeadlessRenderer.MouseDown(about, p.X, p.Y);
                    HeadlessRenderer.MouseUp(about, p.X, p.Y);
                }
                Assert.That(opened, Is.EquivalentTo(new[] { "https://github.com/majorsilence/Reporting", "mailto:peter@majorsilence.com" }));
            }
            finally
            {
                DialogAbout.OpenUrl = usual;
            }
        }

        private static IEnumerable<Control> Under(IEnumerable<Control> controls) =>
            controls.SelectMany(c => new[] { c }.Concat(Under(c.Controls.OfType<Control>())));

        [Test]
        public void EveryItem_HasANameInTheResources()
        {
            Start();
            foreach (ToolStripItem item in RibbonItems().Where(i => i.Name != null))
            {
                Assert.That(item.Text, Is.Not.EqualTo("Command." + item.Name), "no caption");
                Assert.That(item.Text, Does.Not.StartWith("Ribbon."), "no caption");
            }
        }

        [Test]
        public void TheRibbon_ActsOnTheReportOnScreen_AndFollowsIt()
        {
            Start();
            Assert.That(_reader.Chrome.Commands[Ids.FilePrint].CanExecute, Is.False, "nothing open");
            Open(Report("a", 3, labels: true));
            Open(Report("b", 5));

            Run(Ids.PageNext);
            Assert.That(Viewer.PageCurrent, Is.EqualTo(2));
            Assert.That(_reader.Chrome.PageBox.Text, Is.EqualTo("2"));
            Assert.That(_reader.Chrome.PageCount.Text, Is.EqualTo("of 5"));
            Assert.That(_reader.Chrome.Commands[Ids.ViewDocumentMap].CanExecute, Is.False, "it has none");

            _reader.ActivateDocument(_reader.Documents[0]);
            Assert.That(_reader.Chrome.PageBox.Text, Is.EqualTo("1"));
            Assert.That(_reader.Chrome.PageCount.Text, Is.EqualTo("of 3"));
            Assert.That(_reader.Chrome.Commands[Ids.ViewDocumentMap].CanExecute, Is.True);

            _reader.Chrome.PageBox.Focus();
            _reader.Chrome.PageBox.Text = "3";
            HeadlessRenderer.KeyDown(_reader, Keys.Enter);
            Assert.That(Viewer.PageCurrent, Is.EqualTo(3));
            Assert.That(_reader.Documents[1].Viewer.PageCurrent, Is.EqualTo(2), "the other report stays where it was");

            Run(Ids.ZoomFitPage);
            Assert.That(_reader.Chrome.ZoomMenu.Text, Is.EqualTo("Fit page"));
            ToolStripItem fitPage = RibbonItems().First(i => _reader.Chrome.CommandFor(i)?.Id == Ids.ZoomFitPage);
            Assert.That(fitPage.Checked, Is.True);
        }

        // Counts how often a key runs its command: the ribbon, the File menu and the window all know the key.
        [TestCase(Keys.Control | Keys.O, Ids.FileOpen)]
        [TestCase(Keys.Control | Keys.W, Ids.FileClose)]
        [TestCase(Keys.Control | Keys.S, Ids.FileSaveAs)]
        [TestCase(Keys.Control | Keys.P, Ids.FilePrint)]
        [TestCase(Keys.Control | Keys.Q, Ids.FileExit)]
        [TestCase(Keys.Control | Keys.C, Ids.EditCopy)]
        [TestCase(Keys.Control | Keys.F, Ids.EditFind)]
        [TestCase(Keys.Control | Keys.Shift | Keys.W, Ids.WindowCloseAll)]
        public void AShortcut_RunsItsCommandOnce(Keys keys, string command)
        {
            Start();
            Open(Report("a"));
            Viewer.Focus();
            int runs = 0;
            ShellCommand real = _reader.Chrome.CommandForKeys(keys);
            Assert.That(real?.Id, Is.EqualTo(command));
            FieldInfo execute = typeof(ShellCommand).GetField("_execute", BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo canExecute = typeof(ShellCommand).GetField("_canExecute", BindingFlags.NonPublic | BindingFlags.Instance);
            execute.SetValue(real, new Action(() => runs++));
            canExecute.SetValue(real, new Func<bool>(() => true));

            HeadlessRenderer.KeyDown(_reader, keys);
            HeadlessRenderer.KeyUp(_reader, keys);

            Assert.That(runs, Is.EqualTo(1));
        }

        [Test]
        public void CtrlC_InATextBox_IsTheBoxs()
        {
            Start();
            Open(Report("a"));
            int runs = 0;
            ShellCommand copy = _reader.Chrome.Commands[Ids.EditCopy];
            typeof(ShellCommand).GetField("_execute", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(copy, new Action(() => runs++));
            typeof(ShellCommand).GetField("_canExecute", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(copy, new Func<bool>(() => true));

            Viewer.ShowFindPanel = true;        // its box takes the focus
            HeadlessRenderer.KeyDown(_reader, Keys.Control | Keys.C);
            Assert.That(runs, Is.Zero, "in the find bar");

            Viewer.ShowFindPanel = false;
            _reader.Chrome.PageBox.Focus();
            HeadlessRenderer.KeyDown(_reader, Keys.Control | Keys.C);
            Assert.That(runs, Is.Zero, "in the page box");

            Viewer.Focus();
            HeadlessRenderer.KeyDown(_reader, Keys.Control | Keys.C);
            Assert.That(runs, Is.EqualTo(1), "on the report");
        }

        [Test]
        public void CtrlF_OpensTheFindBar_AndCtrlWClosesTheReport()
        {
            Start();
            Open(Report("a"));
            HeadlessRenderer.KeyDown(_reader, Keys.Control | Keys.F);
            Assert.That(Viewer.ShowFindPanel, Is.True);
            HeadlessRenderer.KeyDown(_reader, Keys.Control | Keys.W);
            Assert.That(_reader.Documents, Is.Empty);
        }

        [Test]
        public void Export_SavesTheReportOnScreen()
        {
            Start();
            Open(Report("a"));
            string file = Path.Combine(_folder, "out.csv");
            HeadlessRenderer.SaveFileResponse = _ => file;
            try
            {
                Run(Ids.FileExportPrefix + "csv");
                Until(() => File.Exists(file));
            }
            finally
            {
                HeadlessRenderer.SaveFileResponse = null;
            }
        }

        // ── What is kept ─────────────────────────────────────────────────────────

        [Test]
        public void TheSession_ComesBack_WithTheRecentFiles_AndOnlyTheReportOnScreenRun()
        {
            Start();
            string a = Report("a"), b = Report("b");
            Open(a);
            Open(b);
            Run(Ids.FileExit);
            Assert.That(_reader.IsDisposed || !_reader.Visible, Is.True);
            _reader = null;

            Start();
            Until(() => _reader.ActiveDocument != null && Viewer.PageCount == 2);
            Assert.That(TabNames, Is.EqualTo(new[] { "a.rdl", "b.rdl" }));
            Assert.That(_reader.ActiveDocument.Title, Is.EqualTo("b.rdl"));
            Assert.That(_reader.Documents[0].Viewer.PageCount, Is.Zero, "not run until its tab is chosen");
            Assert.That(_reader.Chrome.RecentFilesMenu.DropDownItems.Cast<ToolStripItem>().Select(i => i.Text), Is.EqualTo(new[] { "1 " + b, "2 " + a }));

            _reader.ActivateDocument(_reader.Documents[0]);
            Until(() => Viewer.PageCount == 2);
        }

        [Test]
        public void SettingsOfEarlierVersions_AreRead_AndTheRecentListKeepsFive()
        {
            string[] files = Enumerable.Range(1, 6).Select(n => Report("r" + n)).ToArray();
            WriteState($@"<?xml version='1.0' encoding='UTF-8'?>
<readerstate><CurrentFiles><file>{files[0]}</file><file>{Path.Combine(_folder, "gone.rdl")}</file></CurrentFiles>
<RecentFiles>{string.Concat(files.Take(5).Select(f => $"<file>{f}</file>"))}</RecentFiles></readerstate>");

            Start();
            Until(() => _reader.ActiveDocument != null);
            Assert.That(TabNames, Is.EqualTo(new[] { "r1.rdl" }), "a file that is gone is left out");
            string[] Recent() => _reader.Chrome.RecentFilesMenu.DropDownItems.Cast<ToolStripItem>().Select(i => Path.GetFileName(i.Text)).ToArray();
            Assert.That(Recent(), Is.EqualTo(new[] { "r5.rdl", "r4.rdl", "r3.rdl", "r2.rdl", "r1.rdl" }), "written with the latest last");

            Open(files[5]);
            Assert.That(Recent(), Is.EqualTo(new[] { "r6.rdl", "r5.rdl", "r4.rdl", "r3.rdl", "r2.rdl" }));
        }

        [Test]
        public void ARecentFile_OpensFromTheMenu()
        {
            string a = Report("a", 4);
            WriteState($"<readerstate><CurrentFiles/><RecentFiles><file>{a}</file></RecentFiles></readerstate>");
            Start();

            _reader.Chrome.RecentFilesMenu.DropDownItems.Cast<ToolStripItem>().Single().PerformClick();
            Until(() => _reader.ActiveDocument != null && Viewer.PageCount == 4);
        }

        [Test]
        public void DamagedSettings_AreIgnored()
        {
            WriteState("<readerstate><Curr");
            Start();
            Assert.That(_reader.Documents, Is.Empty);
        }

        [Test]
        public void TheThemeSwitch_ChangesTheThemeAndItsPicture_AndIsKept()
        {
            Start();
            System.Drawing.Color Ink() => PictureInk((Majorsilence.Forms.Drawing.Bitmap)RibbonItems().First(i => i.Name == Ids.FilePrint).Image);
            Assert.That(ChromeColors.IsDarkTheme, Is.False);
            Assert.That(Ink().GetBrightness(), Is.LessThan(0.4f));

            _reader.Chrome.ThemeButton.PerformClick();
            Assert.That(ChromeColors.IsDarkTheme, Is.True);
            Assert.That(Ink().GetBrightness(), Is.GreaterThan(0.6f));
            Assert.That(XDocument.Load(ReaderState.FileName).Root.Element("Theme").Value, Is.EqualTo("Modern Dark"));

            _reader.Close();
            ThemeApplier.Apply(null, "Default", null);
            Start();
            Assert.That(ChromeColors.IsDarkTheme, Is.True, "the next run starts with it");
        }

        [TestCase(null, "Modern Light")]
        [TestCase("<Theme>Modern Dark</Theme>", "Modern Dark")]
        [TestCase("<Theme>Dark</Theme>", null)]
        [TestCase("", null)]        // a file of an earlier version: the look it had
        public void TheThemeAtTheStart_IsModernLight_UnlessTheStateFileIsThereAlready(string state, string sheet)
        {
            if (state != null)
                WriteState($"<readerstate><CurrentFiles/>{state}</readerstate>");
            Theme.SetBuiltInTheme(state == "<Theme>Dark</Theme>" ? BuiltInTheme.Dark : BuiltInTheme.Default);
            System.Drawing.Color background = Theme.BackgroundColor;
            Theme.SetBuiltInTheme(BuiltInTheme.Default);

            Start();

            Assert.That(Theme.CurrentStyleSheets.LastOrDefault()?.Name, Is.EqualTo(sheet));
            if (sheet == null)
                Assert.That(Theme.BackgroundColor, Is.EqualTo(background));
        }

        [TestCase("Modern Light")]
        [TestCase("Modern Dark")]
        public void TheRibbon_CanBeRead_AtRest_UnderThePointer_AndChecked(string theme)
        {
            WriteState($"<readerstate><CurrentFiles/><Theme>{theme}</Theme></readerstate>");
            Application.UiScale = 2;
            try
            {
                Start();
                Open(Report("a"));
                Until(() => Viewer.PageCount == 2);
                Run(Ids.ZoomFitWidth);
                ToolStripItem Large(string id) => RibbonItems().First(i => i.Name == id);
                Ribbon ribbon = _reader.Chrome.Ribbon;
                RibbonReadability.Check(_reader, ribbon, Large(Ids.FilePrint), Large(Ids.ZoomFitWidth));
            }
            finally
            {
                Application.UiScale = 1;
            }
        }

        [Test]
        public void AtADisplayScaleOfTwo_TheReportTabsAreDrawnAtTwiceTheSize_WithPlusJustAfterThem()
        {
            Start();
            foreach (string name in new[] { "Invoice", "Regional sales", "Receipts", "Permits", "Payroll", "Taxes" })
                Open(Report(name));
            int one = TitleHeight(1), plus = _reader.Chrome.OpenTabButton.Left;
            try
            {
                Application.UiScale = 2;
                Application.DoEvents();
                Assert.That(_reader.Chrome.OpenTabButton.Left, Is.EqualTo(Tabs.Left + Tabs.GetTabRect(Tabs.TabCount - 1).Right + 4));
                Assert.That(_reader.Chrome.OpenTabButton.Left, Is.Not.EqualTo(plus), "the tabs' widths are others: the test would prove nothing");
                Assert.That(TitleHeight(2), Is.EqualTo(one * 2).Within(2));
            }
            finally
            {
                Application.UiScale = 1;
            }
        }

        // The height of the active tab's title as drawn, in the display's pixels.
        private int TitleHeight(int scale)
        {
            HeadlessRenderer.CapturePng(_reader, 1200 * scale, 760 * scale);
            using var picture = SkiaSharp.SKBitmap.Decode(HeadlessRenderer.CapturePng(_reader, 1200 * scale, 760 * scale));
            System.Drawing.Point row = _reader.PointToClient(Tabs.PointToScreen(System.Drawing.Point.Empty));
            System.Drawing.Rectangle tab = Tabs.GetTabRect(Tabs.SelectedIndex);
            tab.Offset(row);
            tab.Inflate(-4, -4);        // clear of the line under it
            var ink = Enumerable.Range(tab.Left * scale, tab.Width * scale)
                .SelectMany(x => Enumerable.Range(tab.Top * scale, tab.Height * scale).Select(y => (x, y)))
                .Where(p => picture.GetPixel(p.x, p.y).Green < 120).ToArray();
            Assert.That(ink, Is.Not.Empty);
            return ink.Max(p => p.y) - ink.Min(p => p.y) + 1;
        }

        private static System.Drawing.Color PictureInk(Majorsilence.Forms.Drawing.Bitmap picture) =>
            Enumerable.Range(0, picture.Width).SelectMany(x => Enumerable.Range(0, picture.Height).Select(y => picture.GetPixel(x, y)))
                .OrderByDescending(p => p.A).First();

        // ── Pictures and text ────────────────────────────────────────────────────

        [Test]
        public void EveryPictureTheReaderNames_IsThere_AndIsOfACommandItHas()
        {
            Start();
            foreach (var (key, name) in ReaderIcons.Lucide)
            {
                Assert.That(ViewerIcons.Set.Exists(name), Is.True, name);
                Assert.That(_reader.Chrome.Commands.Contains(key) || !key.Contains('.') || key.StartsWith("Ribbon.") || key == ReaderIcons.OpenTab || key == ReaderIcons.ThemeSwitchInDarkTheme,
                    Is.True, key + " is no command");
            }
            Assert.That(ViewerIcons.SharedByDesignerAndReader.Except(ReaderIcons.Lucide.Values), Is.Empty, "embedded for the reader, which does not show it");
        }

        [Test]
        public void TheTranslationsOfTheOldMenus_AreTheRibbonsNow()
        {
            CultureInfo.CurrentUICulture = new CultureInfo("ru-RU");
            Start();
            Assert.That(_reader.Chrome.Caption(Ids.FileOpen), Is.EqualTo("Открыть"));
            Assert.That(_reader.Text, Is.EqualTo("Просмотр отчётов"));
            Assert.That(_reader.Chrome.Caption(Ids.ViewThumbnails), Is.EqualTo("Page thumbnails"), "new, so English");
        }

        [Test]
        public void InFrench_TheFileButton_IsFichier()
        {
            CultureInfo.CurrentUICulture = new CultureInfo("fr");
            Start();
            Ribbon ribbon = _reader.Chrome.Ribbon;
            Assert.That(ribbon.ApplicationButton.Text, Is.EqualTo("Fichier"), "File, not the tool");
            Assert.That(ribbon.TabPages[0].Groups.Select(g => g.Text), Does.Contain("Fichier").And.Not.Contain("Lime"));
        }
    }
}
