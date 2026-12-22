// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Xml;
using Majorsilence.Forms;
using Majorsilence.Forms.Backends;
using Majorsilence.Forms.Headless;
using Majorsilence.Reporting.Rdl.Utility;
using Majorsilence.Reporting.RdlDesign.Commands;
using Majorsilence.Reporting.RdlDesign.Icons;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.RdlViewer.Shell;
using NUnit.Framework;
using SkiaSharp;
using Bitmap = Majorsilence.Forms.Drawing.Bitmap;
using Image = Majorsilence.Forms.Drawing.Image;
using Ids = Majorsilence.Reporting.RdlDesign.Commands.DesignerCommandIds;

namespace Majorsilence.Reporting.RdlDesign.Tests
{
    // The designer window's chrome: the document row, the ribbon and its File menu, the expression
    // row and the status bar, which took the place of the menu bar and the two toolbars. Everything
    // the menus and toolbars offered is still offered, runs the same command, and keeps its keys.
    [TestFixture]
    [NonParallelizable]     // each test builds a whole designer window; the theme, the culture and the settings folder are process-wide
    public class RibbonShellTests
    {
        private const string Rdl = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>8in</Width>
  <PageWidth>8.5in</PageWidth>
  <PageHeight>11in</PageHeight>
  <Body>
    <Height>4in</Height>
    <ReportItems>
      <Textbox Name=""A""><Top>0.25in</Top><Left>0.25in</Left><Width>1in</Width><Height>0.25in</Height><Value>a</Value></Textbox>
      <Textbox Name=""B""><Top>1in</Top><Left>0.25in</Left><Width>1in</Width><Height>0.25in</Height><Value>b</Value></Textbox>
    </ReportItems>
  </Body>
  <Height>4in</Height>
</Report>";

        // The same report with two data sets.
        private static readonly string RdlWithDataSets = Rdl.Replace("<Width>8in</Width>", @"<Width>8in</Width>
  <DataSources>
    <DataSource Name=""DS1""><ConnectionProperties><DataProvider>xml</DataProvider><ConnectString /></ConnectionProperties></DataSource>
  </DataSources>
  <DataSets>
    <DataSet Name=""Sales""><Query><DataSourceName>DS1</DataSourceName><CommandText>sales</CommandText></Query><Fields><Field Name=""Amount""><DataField>Amount</DataField></Field></Fields></DataSet>
    <DataSet Name=""Regions""><Query><DataSourceName>DS1</DataSourceName><CommandText>regions</CommandText></Query><Fields><Field Name=""Region""><DataField>Region</DataField></Field></Fields></DataSet>
  </DataSets>");

        // Every key the menu bar had, and the command it ran.
        private static readonly (Keys Keys, string Command)[] Shortcuts =
        {
            (Keys.Control | Keys.N, Ids.FileNew),
            (Keys.Control | Keys.O, Ids.FileOpen),
            (Keys.Control | Keys.W, Ids.FileClose),
            (Keys.Control | Keys.S, Ids.FileSave),
            (Keys.Control | Keys.P, Ids.FilePrint),
            (Keys.Control | Keys.Q, Ids.FileExit),
            (Keys.Control | Keys.Z, Ids.EditUndo),
            (Keys.Control | Keys.Y, Ids.EditRedo),
            (Keys.Control | Keys.X, Ids.EditCut),
            (Keys.Control | Keys.C, Ids.EditCopy),
            (Keys.Control | Keys.V, Ids.EditPaste),
            (Keys.Control | Keys.Delete, Ids.EditDelete),
            (Keys.Control | Keys.A, Ids.EditSelectAll),
            (Keys.Control | Keys.F, Ids.EditFind),
            (Keys.Control | Keys.F3, Ids.EditFindNext),
            (Keys.Control | Keys.H, Ids.EditReplace),
            (Keys.Control | Keys.G, Ids.EditGoTo),
            (Keys.F7, Ids.ViewDesigner),
            (Keys.Shift | Keys.F7, Ids.ViewRdlText),
            (Keys.F5, Ids.ViewPreview),
            (Keys.F6, Ids.ViewShowReportInBrowser),
            (Keys.F4, Ids.ViewPropertiesWindow),
            (Keys.Control | Keys.Shift | Keys.W, Ids.WindowCloseAll),
        };

        private RdlDesigner _designer;
        private IDisposable _uiThread;
        private string _folder;             // report files the tests open
        private string _settingsFolder;     // every test has its own: some read or write the settings
        private CultureInfo _culture;
        private string _units;

        [SetUp]
        public void SetUp()
        {
            // As in the running application: what a handler awaits resumes on this thread. Nothing
            // here may block on a task, then; Wait pumps until it is done.
            HeadlessRenderer.Use();
            _uiThread = HeadlessRenderer.UseSynchronizationContext();

            _culture = CultureInfo.CurrentUICulture;
            _units = RdlDesigner.MeasureUnits;
            _settingsFolder = "RibbonShellTests" + Guid.NewGuid().ToString("N");
            ReportingBranding.Current.SettingsFolderName = _settingsFolder;
            _folder = Path.Combine(Path.GetTempPath(), "ribbon-shell-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);

            // Not shown, so its Load handler does not run, except in the tests that show it.
            _designer = new RdlDesigner("RibbonShellTests", false);
        }

        [TearDown]
        public void TearDown()
        {
            _designer.Dispose();
            _uiThread.Dispose();
            Directory.Delete(_folder, true);

            CultureInfo.CurrentUICulture = _culture;
            RdlDesigner.MeasureUnits = _units;
            DesignerTheme.Apply(nameof(BuiltInTheme.Default), null);
            ReportingBranding.Current = new ReportingBranding();
            Paths.ApplicationFolderName = "MajorsilenceReporting";
            foreach (var folder in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData })
            {
                string dir = Path.Combine(Environment.GetFolderPath(folder), _settingsFolder);
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
        }

        // ── Helpers ──────────────────────────────────────────────────────────────

        private T Field<T>(string name) where T : class => DesignerShell.Field<T>(_designer, name);

        private ShellCommand Command(string id) => _designer.Commands[id];

        private ToolStripItem OnTab(string tab, string commandId) => DesignerShell.TabItem(_designer, tab, commandId);

        private static void Wait(Task task)
        {
            HeadlessRenderer.PumpUntil(() => task.IsCompleted);
            task.GetAwaiter().GetResult();
        }

        private static T Wait<T>(Task<T> task)
        {
            HeadlessRenderer.PumpUntil(() => task.IsCompleted);
            return task.GetAwaiter().GetResult();
        }

        private DesignerDocument Open(string rdl = null)
        {
            DesignerDocument document = Wait(_designer.OpenDocumentAsync(null, rdl ?? Rdl, false));
            Assert.That(document, Is.Not.Null, "the report did not open");
            return document;
        }

        private string ReportFile(string name)
        {
            string file = Path.Combine(_folder, name);
            File.WriteAllText(file, Rdl);
            return file;
        }

        // Selects a textbox of the report and has the window hear of it, as a click on it does.
        private void Select(DesignerDocument document, string name)
        {
            document.DrawCtl.SetSelection(document.ReportDocument.SelectSingleNode($"//*[@Name='{name}']"), false);
            DesignerShell.Invoke(_designer, "SelectionChanged", _designer, EventArgs.Empty);
        }

        // Shows the window, which loads it: its saved state is read (from this test's own folder).
        private void Show()
        {
            _designer.Show();
            // loading ends by having the ribbon show the state the window starts in; a little longer
            // than it takes, as nothing says when it is done
            var clock = System.Diagnostics.Stopwatch.StartNew();
            HeadlessRenderer.PumpUntil(() => _designer.KeyPreview && clock.ElapsedMilliseconds > 150);
        }

        // Replaces what a command does with a count of the times it ran, and lets it run whatever the
        // state of the window: the command object stays the one the keys, the ribbon and the menus hold.
        private static Func<int> CountRuns(ShellCommand command)
        {
            int runs = 0;
            SetField(command, "_execute", (Action)(() => runs++));
            SetField(command, "_executeAsync", null);
            SetField(command, "_canExecute", (Func<bool>)(() => true));
            return () => runs;
        }

        private static void SetField(ShellCommand command, string name, object value)
        {
            FieldInfo field = typeof(ShellCommand).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(field, Is.Not.Null, $"ShellCommand has no field '{name}'");
            field.SetValue(command, value);
        }

        private static IEnumerable<Control> Descendants(Form form) =>
            form.Controls.Cast<Control>().SelectMany(c => new[] { c }.Concat(Descendants(c)));

        private static IEnumerable<Control> Descendants(Control control) =>
            control.Controls.Cast<Control>().SelectMany(c => new[] { c }.Concat(Descendants(c)));

        // ── Nothing was lost ─────────────────────────────────────────────────────

        [Test]
        public void EveryCommand_CanBeReachedFromTheWindow()
        {
            DesignerShell.Invoke(_designer, "BuildCustomItemsInsertMenu");     // as the window does when it loads

            HashSet<string> reachable = DesignerShell.ReachableCommandIds(_designer);

            Assert.That(_designer.Commands.Count, Is.AtLeast(100));
            Assert.That(_designer.Commands.Select(c => c.Id).Where(id => !reachable.Contains(id)), Is.Empty,
                "commands that neither the ribbon, the File menu, the document row, the status bar nor the report tabs' menu offers");
        }

        [Test]
        public void TheWindow_HasNoMenuBarAndNoToolbar()
        {
            Control status = Field<StatusStrip>("statusStrip1");
            Control[] all = Descendants(_designer).ToArray();

            Assert.That(_designer.MainMenuStrip, Is.Null);
            Assert.That(all.OfType<MenuStrip>(), Is.Empty);
            Assert.That(all.OfType<ToolStrip>().Where(strip => !ReferenceEquals(strip, status)), Is.Empty,
                "the status bar is the only strip the window has");

            // what took their place, top to bottom
            Assert.That(_designer.Controls.Cast<Control>().Select(c => c.Name),
                Is.EquivalentTo(new[] { "documentRow", "ribbon", "expressionRow", "documentPanel", "mainSP", "mainProperties", "statusStrip1" }));
            Assert.That(DesignerShell.Ribbon(_designer).TabPages.Select(p => p.Text), Is.EqualTo(DesignerShell.Tabs));
            Assert.That(DesignerShell.Ribbon(_designer).ApplicationButton.Visible, Is.True, "the File button");
            Assert.That(DesignerShell.Ribbon(_designer).ApplicationButton.Text, Is.EqualTo("File"));
        }

        [Test]
        public void TheFileMenu_HoldsWhatTheFileMenuHeld_WithItsKeys()
        {
            ToolStripDropDownButton file = DesignerShell.Ribbon(_designer).ApplicationButton;
            string[] top = file.DropDownItems.OfType<ToolStripMenuItem>().Select(i => i.Text).ToArray();

            Assert.That(top, Is.EqualTo(new[]
            {
                "New Report", "Open", "Close", "Close All", "Save", "Save As", "Print", "Export", "Recent Files",
                "Options", "Help", "Support", "About", "Exit",
            }));
            Assert.That(Field<ToolStripMenuItem>("exportMenu").DropDownItems.OfType<ToolStripMenuItem>().Select(i => _designer.CommandFor(i)?.Id),
                Is.EquivalentTo(_designer.Commands.Select(c => c.Id).Where(id => id.StartsWith(Ids.FileExportPrefix, StringComparison.Ordinal))),
                "every export format, and nothing else, under Export");
            Assert.That(Field<ToolStripMenuItem>("exportMenu").DropDownItems.Count, Is.EqualTo(13));

            // the keys are shown, and belong to the command rather than to the entry
            ToolStripMenuItem save = DesignerShell.FileEntry(_designer, Ids.FileSave);
            Assert.That(save.ShortcutKeyDisplayString, Is.EqualTo("Ctrl+S"));
            Assert.That(DesignerShell.FileEntry(_designer, Ids.FileExit).ShortcutKeyDisplayString, Is.EqualTo("Ctrl+Q"));
            Assert.That(DesignerShell.FileEntry(_designer, Ids.FileSaveAs).ShortcutKeyDisplayString, Is.Empty);
            Assert.That(DesignerShell.FileMenu(_designer).Where(e => e.ShortcutKeys != Keys.None).Select(e => e.Name), Is.Empty,
                "an entry with keys of its own would run its command a second time");
        }

        // ── Keys ─────────────────────────────────────────────────────────────────

        [Test]
        public void EveryKeyTheMenuBarHad_StillRunsItsCommand_Once()
        {
            Assert.That(Shortcuts.Length, Is.EqualTo(23));
            Assert.That(_designer.Commands.Where(c => c.ShortcutKeys != Keys.None).Select(c => (c.ShortcutKeys, c.Id)),
                Is.EquivalentTo(Shortcuts), "the keys the commands have");

            var runs = new Dictionary<string, Func<int>>();
            foreach (ShellCommand command in _designer.Commands)
                runs[command.Id] = CountRuns(command);
            Show();

            foreach ((Keys keys, string id) in Shortcuts)
            {
                int[] before = runs.Values.Select(count => count()).ToArray();

                bool handled = HeadlessRenderer.KeyDown(_designer, keys);

                Assert.That(handled, Is.True, $"{keys} was not taken");
                Assert.That(runs[id]() - before[Array.IndexOf(runs.Keys.ToArray(), id)], Is.EqualTo(1), $"{keys} ran {id} this many times");
                Assert.That(runs.Values.Sum(count => count()) - before.Sum(), Is.EqualTo(1), $"{keys} ran something else as well");
            }
        }

        [Test]
        public void AKey_WhoseCommandCannotRun_IsLeftToWhateverHasTheFocus()
        {
            Show();
            Assert.That(Command(Ids.FileSave).CanExecute, Is.False, "Save with no report open");

            Assert.That(HeadlessRenderer.KeyDown(_designer, Keys.Control | Keys.S), Is.False);
            Assert.That(_designer.CommandForKeys(Keys.Control | Keys.K), Is.Null, "a key no command has");
            Assert.That(HeadlessRenderer.KeyDown(_designer, Keys.Control | Keys.K), Is.False);
        }

        [Test]
        public void CtrlS_SavesTheReport_WithoutTheFileMenuHavingBeenOpened()
        {
            Show();
            string file = ReportFile("saved.rdl");
            DesignerDocument document = Wait(_designer.OpenDocumentAsync(new Uri(file), null, false));
            Select(document, "A");
            Command(Ids.FormatBold).Execute();
            Assert.That(document.Modified, Is.True);

            Assert.That(HeadlessRenderer.KeyDown(_designer, Keys.Control | Keys.S), Is.True);
            HeadlessRenderer.PumpUntil(() => !document.Modified);

            Assert.That(File.ReadAllText(file), Does.Contain("Bold"));
        }

        // ── The ribbon follows the report, its view and its selection ────────────

        [Test]
        public void TheRibbon_FollowsTheActiveReport_ItsViewAndItsSelection()
        {
            Button save = DesignerShell.RowButton(_designer, Ids.FileSave);
            ToolStripItem bold = OnTab("Home", Ids.FormatBold);
            ToolStripItem alignRight = OnTab("Home", Ids.FormatTextAlignRight);
            ToolStripItem insert = OnTab("Home", Ids.InsertTextbox);
            ToolStripItem[] views = { OnTab("Home", Ids.ViewDesigner), OnTab("Home", Ids.ViewRdlText), OnTab("Home", Ids.ViewPreview) };
            ToolStripItem[] viewsOnViewTab = { OnTab("View", Ids.ViewDesigner), OnTab("View", Ids.ViewRdlText), OnTab("View", Ids.ViewPreview) };

            // no report: nothing to save, format or look at
            Show();     // a report's view only changes in a window that is showing
            Assert.That(new[] { save.Enabled, bold.Enabled, alignRight.Enabled, insert.Enabled }, Is.All.False);
            Assert.That(views.Select(v => v.Enabled), Is.All.False);
            Assert.That(views.Select(v => v.Checked), Is.All.False);

            // a report becomes the active one, in Design
            DesignerDocument first = Open();
            Assert.That(new[] { save.Enabled, bold.Enabled, alignRight.Enabled, insert.Enabled }, Is.All.True);
            Assert.That(views.Select(v => v.Enabled), Is.All.True);
            Assert.That(views.Select(v => v.Checked), Is.EqualTo(new[] { true, false, false }), "Design is the view that shows");
            Assert.That(viewsOnViewTab.Select(v => v.Checked), Is.EqualTo(new[] { true, false, false }));

            // its selection: A is made bold and right-aligned, B is left as it was
            Select(first, "A");
            ((ToolStripButton)bold).PerformClick();
            ((ToolStripButton)alignRight).PerformClick();
            Assert.That(bold.Checked, Is.True);
            Assert.That(alignRight.Checked, Is.True);
            Assert.That(OnTab("Home", Ids.FormatTextAlignLeft).Checked, Is.False);

            Select(first, "B");
            HeadlessRenderer.PumpUntil(() => !bold.Checked && !alignRight.Checked);
            Select(first, "A");
            HeadlessRenderer.PumpUntil(() => bold.Checked && alignRight.Checked);

            // the insert tool, armed in this report only
            ((ToolStripButton)insert).PerformClick();
            Assert.That(insert.Checked, Is.True);
            Assert.That(first.CurrentInsert, Is.EqualTo("Textbox"));

            // another report becomes the active one: plain, nothing armed
            DesignerDocument second = Open();
            Select(second, "A");
            HeadlessRenderer.PumpUntil(() => !bold.Checked);
            Assert.That(insert.Checked, Is.False);
            Assert.That(alignRight.Checked, Is.False);

            _designer.ActivateDocument(first);
            HeadlessRenderer.PumpUntil(() => bold.Checked);
            Assert.That(insert.Checked, Is.True);

            // its view changes: the text of the report is not formatted or inserted into
            ((ToolStripButton)views[1]).PerformClick();
            Assert.That(first.DesignTab, Is.EqualTo(DesignTabs.Edit));
            Assert.That(views.Select(v => v.Checked), Is.EqualTo(new[] { false, true, false }), "Source is the view that shows");
            Assert.That(viewsOnViewTab.Select(v => v.Checked), Is.EqualTo(new[] { false, true, false }));
            Assert.That(new[] { bold.Enabled, alignRight.Enabled, insert.Enabled }, Is.All.False);
            Assert.That(save.Enabled, Is.True);

            ((ToolStripButton)viewsOnViewTab[0]).PerformClick();
            Assert.That(views.Select(v => v.Checked), Is.EqualTo(new[] { true, false, false }));
            Assert.That(new[] { bold.Enabled, alignRight.Enabled, insert.Enabled }, Is.All.True);

            // and the last report closes (nothing asks whether to save a report that says it has no changes)
            first.Modified = false;
            second.Modified = false;
            Wait(Command(Ids.WindowCloseAll).ExecuteAsync());
            Assert.That(new[] { save.Enabled, bold.Enabled, alignRight.Enabled, insert.Enabled }, Is.All.False);
            Assert.That(views.Select(v => v.Checked), Is.All.False);
        }

        [Test]
        public void ADropDownOfTheRibbon_IsEnabledByWhatItsEntriesNeed_AndItsEntriesAsItOpens()
        {
            ToolStripDropDownButton align = DesignerShell.TabItems(_designer, "Home").OfType<ToolStripDropDownButton>()
                .Single(d => DesignerShell.Entries(d).Any(e => _designer.CommandFor(e)?.Id == Ids.FormatAlignLefts));
            ToolStripMenuItem lefts = DesignerShell.Entries(align).Single(e => _designer.CommandFor(e)?.Id == Ids.FormatAlignLefts);
            DesignerShell.Invoke(_designer, "DesignTabChanged", _designer, EventArgs.Empty);
            Assert.That(align.Enabled, Is.False, "nothing to align with no report open");

            DesignerDocument document = Open();
            Select(document, "A");
            Assert.That(align.Enabled, Is.False, "one item is not aligned with itself");

            Command(Ids.EditSelectAll).Execute();
            DesignerShell.Invoke(_designer, "SelectionChanged", _designer, EventArgs.Empty);
            Assert.That(document.DrawCtl.SelectedCount, Is.EqualTo(2));
            Assert.That(align.Enabled, Is.True, "two items selected");
            DesignerShell.Opening(align);
            Assert.That(lefts.Enabled, Is.True);

            // and the same command on the Layout tab, where it is a button
            Assert.That(OnTab("Layout", Ids.FormatAlignLefts).Enabled, Is.True);
        }

        // ── Lists filled in from elsewhere ───────────────────────────────────────

        [Test]
        public void TheDataSetsDropDown_ListsTheDataSetsOfTheActiveReport()
        {
            ToolStripDropDownButton dataSets = Field<ToolStripDropDownButton>("dataSetsDropDown");
            string[] Listed()
            {
                DesignerShell.Opening(dataSets);
                return dataSets.DropDownItems.OfType<ToolStripMenuItem>().Select(i => i.Text).ToArray();
            }

            Assert.That(DesignerShell.TabItems(_designer, "Data"), Does.Contain(dataSets));
            Assert.That(Listed(), Is.EqualTo(new[] { "New" }), "with no report open");
            Assert.That(_designer.CommandFor(dataSets.DropDownItems[0])?.Id, Is.EqualTo(Ids.DataDataSetsNew));

            DesignerDocument withDataSets = Open(RdlWithDataSets);
            Assert.That(Listed(), Is.EqualTo(new[] { "New", "Sales", "Regions" }));
            Assert.That(Listed(), Is.EqualTo(new[] { "New", "Sales", "Regions" }), "opened a second time");

            Open();
            Assert.That(Listed(), Is.EqualTo(new[] { "New" }), "a report with no data sets became the active one");

            _designer.ActivateDocument(withDataSets);
            Assert.That(Listed(), Is.EqualTo(new[] { "New", "Sales", "Regions" }));
        }

        [Test]
        public void RecentFiles_AreListedUnderFile_AndChoosingOneOpensIt()
        {
            ToolStripMenuItem recent = Field<ToolStripMenuItem>("recentFilesMenu");
            string first = ReportFile("first.rdl");
            string second = ReportFile("second.rdl");
            Wait((Task)DesignerShell.Invoke(_designer, "GetStartupStateAsync"));      // as the window does when it loads; nothing is saved yet
            _designer.RecentFilesMenu();
            Assert.That(recent.DropDownItems.Count, Is.Zero);
            DesignerShell.Opening(DesignerShell.Ribbon(_designer).ApplicationButton);
            Assert.That(recent.Enabled, Is.False, "Recent Files with no recent file");

            // opening a report from its file makes it a recent one
            Wait(_designer.OpenDocumentAsync(new Uri(first), null, true));
            Wait(_designer.OpenDocumentAsync(new Uri(second), null, true));
            Wait(Command(Ids.WindowCloseAll).ExecuteAsync());

            ToolStripMenuItem[] entries = recent.DropDownItems.OfType<ToolStripMenuItem>().ToArray();
            Assert.That(entries.Select(e => e.Text), Is.EqualTo(new[] { "1 " + first, "2 " + second }));
            DesignerShell.Opening(DesignerShell.Ribbon(_designer).ApplicationButton);
            Assert.That(recent.Enabled, Is.True);

            entries[0].PerformClick();
            HeadlessRenderer.PumpUntil(() => _designer.Documents.Count == 1);

            Assert.That(_designer.ActiveDocument.SourceFile.LocalPath, Is.EqualTo(first));
        }

        [Test]
        public void ACustomReportItem_IsOfferedUnderInsert_AndArmsItsInsertTool()
        {
            DesignerShell.Invoke(_designer, "BuildCustomItemsInsertMenu");
            ToolStripItem[] custom = DesignerShell.TabItems(_designer, "Insert")
                .Where(i => _designer.CommandFor(i)?.Id.StartsWith(Ids.InsertCustomPrefix, StringComparison.Ordinal) == true)
                .ToArray();
            Assume.That(custom, Is.Not.Empty, "no custom report items are configured here");
            var button = (ToolStripButton)custom[0];
            string type = (string)button.Tag;
            Assert.That(DesignerShell.Entries(Field<ToolStripDropDownButton>("insertMoreDropDown")).Select(e => (string)e.Tag),
                Does.Contain(type), "and under More on the Home tab");

            DesignerDocument document = Open();
            Assert.That(button.Enabled, Is.True);
            button.PerformClick();

            Assert.That(document.CurrentInsert, Is.EqualTo(type));
            Assert.That(button.Checked, Is.True);
        }

        // ── Theme ────────────────────────────────────────────────────────────────

        [Test]
        public void TheLightDarkSwitch_ChangesTheTheme_AndTheChoiceIsKept()
        {
            DesignerTheme.Apply(RdlDesigner.LightThemeName, null);
            Button theme = DesignerShell.RowButton(_designer, Ids.ViewToggleTheme);
            Assert.That(ChromeColors.IsDarkTheme, Is.False);

            theme.PerformClick();

            Assert.That(ChromeColors.IsDarkTheme, Is.True);
            Assert.That(Theme.BackgroundColor, Is.Not.EqualTo(System.Drawing.Color.White));
            Assert.That(DialogToolOptions.DesktopConfiguration.Theme, Is.EqualTo("Modern Dark"), "what Options reads, and the application applies as it starts");
            Assert.That(DialogToolOptions.DesktopConfiguration.ThemeCss, Is.Null.Or.Empty);

            theme.PerformClick();

            Assert.That(ChromeColors.IsDarkTheme, Is.False);
            Assert.That(DialogToolOptions.DesktopConfiguration.Theme, Is.EqualTo("Modern Light"));
        }

        [Test]
        public void TheLightDarkSwitch_KeepsTheOtherSettings()
        {
            string config = Path.Combine(Paths.MajorsilenceRoamingFolder(), "config.xml");
            File.WriteAllText(config, "<?xml version=\"1.0\" encoding=\"UTF-8\"?><config><Language>fr</Language><theme>Aero</theme></config>");

            _designer.ToggleTheme();

            var saved = new XmlDocument();
            saved.Load(config);
            Assert.That(saved.SelectSingleNode("/config/Language")?.InnerText, Is.EqualTo("fr"));
            Assert.That(saved.SelectNodes("/config/theme")!.Count, Is.EqualTo(1));
            Assert.That(saved.SelectSingleNode("/config/theme")?.InnerText, Is.EqualTo("Modern Dark"), "from a light theme the switch goes to the dark one");
        }

        [Test]
        public void TheExpressionBox_TakesTheThemesFieldColours_InADarkTheme()
        {
            DesignerTheme.Apply(RdlDesigner.LightThemeName, null);
            Show();     // a theme change reaches a window that is showing
            TextBox expression = Field<TextBox>("ctlEditTextbox");
            System.Drawing.Color light = expression.BackColor;

            _designer.ToggleTheme();
            Application.DoEvents();

            // readable: the theme's text on the theme's field, not on the white a text box otherwise keeps
            Assert.That(expression.BackColor.ToArgb(), Is.EqualTo(Theme.ControlLowColor.ToArgb()));
            Assert.That(expression.ForeColor.ToArgb(), Is.EqualTo(Theme.ForegroundColor.ToArgb()));

            _designer.ToggleTheme();
            Application.DoEvents();

            Assert.That(expression.BackColor, Is.EqualTo(light), "as it was in a light theme");
        }

        // ── Icons ────────────────────────────────────────────────────────────────

        private sealed class FixedIconProvider : IDesignerIconProvider
        {
            private readonly string _name;
            private readonly Image _icon;

            public FixedIconProvider(string name, Image icon)
            {
                _name = name;
                _icon = icon;
            }

            public Image GetIcon(string name) => name == _name ? _icon : null;
        }

        // A document row button draws its built-in picture itself (sharp at any display scale): the
        // picture it draws as it stands.
        private Bitmap RowIcon(Button button) => (Bitmap)DesignerShell.Invoke(_designer, "RowIcon", button);

        // How many pixels of the window's picture, where a control is, differ from the colour at its
        // top left corner (its background).
        private int DrawnPixels(Control control)
        {
            using SKBitmap window = SKBitmap.Decode(HeadlessRenderer.CapturePng(_designer));
            int left = 0, top = 0;
            for (Control c = control; c != null && !ReferenceEquals(c, _designer); c = c.Parent)
            {
                left += c.Left;
                top += c.Top;
            }
            SKColor background = window.GetPixel(left + 1, top + 1);
            int count = 0;
            for (int y = top; y < top + control.Height; y++)
            {
                for (int x = left; x < left + control.Width; x++)
                {
                    if (window.GetPixel(x, y) != background)
                        count++;
                }
            }
            return count;
        }

        // The most opaque pixel of a picture: a pixel of its stroke, in the colour it is drawn in.
        private static System.Drawing.Color StrokePixel(Bitmap bitmap)
        {
            System.Drawing.Color best = System.Drawing.Color.Transparent;
            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = 0; x < bitmap.Width; x++)
                {
                    System.Drawing.Color c = bitmap.GetPixel(x, y);
                    if (c.A > best.A)
                        best = c;
                }
            }
            return best;
        }

        private static int Rgb(System.Drawing.Color c) => System.Drawing.Color.FromArgb(c.R, c.G, c.B).ToArgb();

        // A picture is drawn in a colour: its stroke is that colour, give or take the rounding of an
        // edge pixel's colour against its coverage (a 16px Lucide stroke covers no pixel entirely).
        private static void AssertDrawnIn(Bitmap picture, System.Drawing.Color expected, string message = null)
        {
            System.Drawing.Color stroke = StrokePixel(picture);
            Assert.That(stroke.A, Is.GreaterThan(100), message);
            Assert.That(new[] { stroke.R - expected.R, stroke.G - expected.G, stroke.B - expected.B }.Max(Math.Abs), Is.LessThanOrEqualTo(3),
                (message ?? "") + $": drawn in {stroke}, not {expected}");
        }

        [Test]
        public void AnIconProvider_ReplacesTheNamedIcon_WhereverTheCommandIsShown()
        {
            Button saveInRow = DesignerShell.RowButton(_designer, Ids.FileSave);
            ToolStripMenuItem saveInMenu = DesignerShell.FileEntry(_designer, Ids.FileSave);
            ToolStripItem cut = OnTab("Home", Ids.EditCut);
            Image builtInSave = saveInMenu.Image;
            Image builtInCut = cut.Image;
            Assert.That(builtInSave, Is.Not.Null, "Save has a built-in icon");
            Assert.That(builtInCut, Is.Not.Null, "Cut has a built-in icon");
            Assert.That(saveInRow.Image, Is.Null, "the row's button draws its built-in icon itself");

            // asked by the name the icon had before the Lucide icons: still honoured
            var replacement = new Bitmap(16, 16);
            _designer.IconProvider = new FixedIconProvider("document_save", replacement);

            Assert.That(saveInRow.Image, Is.SameAs(replacement));
            Assert.That(saveInMenu.Image, Is.SameAs(replacement));
            Assert.That(cut.Image, Is.SameAs(builtInCut), "icons the provider returns null for keep their default");

            // and by the command's id, which every item has
            var byId = new Bitmap(16, 16);
            _designer.IconProvider = new FixedIconProvider(Ids.EditCut, byId);
            Assert.That(cut.Image, Is.SameAs(byId));
            Assert.That(saveInMenu.Image, Is.SameAs(builtInSave), "a new provider: the last one's icons are gone");
            Assert.That(saveInRow.Image, Is.Null);

            _designer.IconProvider = null;
            Assert.That(cut.Image, Is.SameAs(builtInCut), "no provider: the built-in icons again");
        }

        [Test]
        public void AHostsIcon_StaysThroughAThemeChange()
        {
            DesignerTheme.Apply(RdlDesigner.LightThemeName, null);
            Show();     // a theme change reaches a window that is showing
            ToolStripItem table = OnTab("Insert", Ids.InsertTable);
            Button save = DesignerShell.RowButton(_designer, Ids.FileSave);
            var tableIcon = new Bitmap(32, 32);
            var saveIcon = new Bitmap(16, 16);
            _designer.IconProvider = new MapIconProvider(new Dictionary<string, Image> { [Ids.InsertTable] = tableIcon, [Ids.FileSave] = saveIcon });

            _designer.ToggleTheme();
            Application.DoEvents();

            Assert.That(table.Image, Is.SameAs(tableIcon), "not drawn over in the new theme's colours");
            Assert.That(save.Image, Is.SameAs(saveIcon));
        }

        private sealed class MapIconProvider : IDesignerIconProvider
        {
            private readonly Dictionary<string, Image> _icons;
            public MapIconProvider(Dictionary<string, Image> icons) => _icons = icons;
            public Image GetIcon(string name) => _icons.TryGetValue(name, out Image icon) ? icon : null;
        }

        [Test]
        public void TheLightDarkSwitch_DrawsTheIconsAgain_InTheNewThemesTextColour()
        {
            DesignerTheme.Apply(RdlDesigner.LightThemeName, null);
            Show();     // a theme change reaches a window that is showing
            ToolStripItem cut = OnTab("Home", Ids.EditCut);
            ToolStripItem table = OnTab("Insert", Ids.InsertTable);
            ToolStripMenuItem open = DesignerShell.FileEntry(_designer, Ids.FileOpen);
            System.Drawing.Color lightText = Theme.ForegroundColor;
            AssertDrawnIn((Bitmap)cut.Image, lightText);
            AssertDrawnIn((Bitmap)table.Image, lightText);

            _designer.ToggleTheme();
            Application.DoEvents();

            System.Drawing.Color darkText = Theme.ForegroundColor;
            Assert.That(Rgb(darkText), Is.Not.EqualTo(Rgb(lightText)));
            Assert.Multiple(() =>
            {
                AssertDrawnIn((Bitmap)cut.Image, darkText, "a small item");
                AssertDrawnIn((Bitmap)table.Image, darkText, "a large item");
                AssertDrawnIn((Bitmap)open.Image, darkText, "a File menu entry");
                AssertDrawnIn(RowIcon(DesignerShell.RowButton(_designer, Ids.FileNew)), darkText, "a document row button");
            });

            _designer.ToggleTheme();
            Application.DoEvents();

            AssertDrawnIn((Bitmap)cut.Image, lightText);
        }

        [Test]
        public void TheLightDarkSwitch_ShowsAMoonInALightTheme_AndASunInADarkOne()
        {
            DesignerTheme.Apply(RdlDesigner.LightThemeName, null);
            Show();
            Button theme = DesignerShell.RowButton(_designer, Ids.ViewToggleTheme);
            Bitmap moon = RowIcon(theme);
            Assert.That(moon, Is.SameAs(LucideIcons.Render("moon", RdlDesigner.SmallIconSize, 1, Theme.ForegroundColor)));

            _designer.ToggleTheme();
            Application.DoEvents();

            Assert.That(RowIcon(theme), Is.SameAs(LucideIcons.Render("sun", RdlDesigner.SmallIconSize, 1, Theme.ForegroundColor)));
        }

        [Test]
        public void TheDocumentRowsButtons_DrawTheirIcons()
        {
            DesignerTheme.Apply(RdlDesigner.LightThemeName, null);
            Show();
            Button newReport = DesignerShell.RowButton(_designer, Ids.FileNew);
            int drawn = DrawnPixels(newReport);
            Assert.That(drawn, Is.GreaterThan(10), "the + is drawn");

            // a host's picture instead: an empty one, so the button shows nothing
            _designer.IconProvider = new FixedIconProvider(Icons.DesignerIcons.NewReportTab, new Bitmap(16, 16));
            Application.DoEvents();
            Assert.That(DrawnPixels(newReport), Is.LessThan(drawn / 4), "the host's picture, not the + as well");
        }

        [Test]
        public void ADisabledRowButton_DrawsItsIconInTheDisabledColour()
        {
            DesignerTheme.Apply(RdlDesigner.LightThemeName, null);
            Button newReport = DesignerShell.RowButton(_designer, Ids.FileNew);
            Assert.That(newReport.Enabled, Is.True);
            AssertDrawnIn(RowIcon(newReport), Theme.ForegroundColor);

            newReport.Enabled = false;

            // greyed as the toolkit greys the image of a disabled button
            AssertDrawnIn(RowIcon(newReport), Theme.ForegroundDisabledColor);
        }

        [Test]
        public void EveryItemOfTheWindow_HasAnIcon_TheLargeOnesDrawnAt32Pixels()
        {
            var missing = new List<string>();
            var ribbonItems = DesignerShell.TabItems(_designer).Where(i => i is not ToolStripControlHost).ToList();
            var dropDownEntries = ribbonItems.OfType<ToolStripDropDownItem>().SelectMany(DesignerShell.Entries);
            ToolStripMenuItem recent = Field<ToolStripMenuItem>("recentFilesMenu");
            var fileMenu = Ribbon().ApplicationButton.DropDownItems.OfType<ToolStripMenuItem>()
                .Concat(DesignerShell.FileMenu(_designer)).Where(e => !recent.DropDownItems.Contains(e)).Distinct();

            foreach (ToolStripItem item in ribbonItems.Concat(dropDownEntries).Concat(fileMenu))
            {
                if (item.Image == null)
                    missing.Add(item.Name);
            }
            foreach (Button button in DesignerShell.DocumentRow(_designer))
            {
                string key = (string)DesignerShell.Invoke(_designer, "RowIconKey", button);
                if (Icons.DesignerIcons.LucideName(key) == null)
                    missing.Add(button.Name);
            }

            Assert.That(missing, Is.Empty);

            // a large item is given a 32px drawing (at the window's scale), not a 16px one stretched
            var large = DesignerShell.Tab(_designer, "Home").Groups.SelectMany(g => g.Items.OfType<ToolStripItem>()).ToList();
            Assert.That(large.Select(i => i.Text), Is.SupersetOf(new[] { "Paste", "More", "Design", "Source", "Preview" }));
            Assert.That(large.Select(i => i.Image.Width).Distinct(), Is.EqualTo(new[] { RdlDesigner.LargeIconSize }));
            Assert.That(OnTab("Home", Ids.EditCut).Image.Width, Is.EqualTo(RdlDesigner.SmallIconSize));
        }

        private Ribbon Ribbon() => DesignerShell.Ribbon(_designer);

        [Test]
        public void AtADisplayScaleOfTwo_TheIconsAreDrawnWithTwiceThePixels()
        {
            Show();
            // a window notices a new scale against the one it was last drawn at: drawn once, then
            HeadlessRenderer.CapturePng(_designer);
            ToolStripItem cut = OnTab("Home", Ids.EditCut);
            ToolStripItem table = OnTab("Insert", Ids.InsertTable);
            Assert.That(cut.Image.Width, Is.EqualTo(16));

            try
            {
                Application.UiScale = 2;
                Application.DoEvents();

                Assert.That(cut.Image.Width, Is.EqualTo(32));
                Assert.That(table.Image.Width, Is.EqualTo(64));
                Assert.That(RowIcon(DesignerShell.RowButton(_designer, Ids.FileNew)).Width, Is.EqualTo(32), "a document row button");
            }
            finally
            {
                Application.UiScale = 1;
            }
            Application.DoEvents();
            Assert.That(cut.Image.Width, Is.EqualTo(16));
        }

        // The report tabs as they are drawn, in logical pixels: the line under the active one, and the
        // left edge and height of its title.
        private (int LineLeft, int LineWidth, int TitleLeft, int TitleHeight, int Plus) DrawnTabRow(int scale)
        {
            HeadlessRenderer.CapturePng(_designer, 1200 * scale, 700 * scale);
            using SKBitmap picture = SKBitmap.Decode(HeadlessRenderer.CapturePng(_designer, 1200 * scale, 700 * scale));
            TabControl tabs = Field<TabControl>("mainTC");
            System.Drawing.Point row = _designer.PointToClient(tabs.PointToScreen(System.Drawing.Point.Empty));
            System.Drawing.Color accent = Theme.AccentColor2, field = Theme.ControlLowColor;

            int line = (row.Y + tabs.Height) * scale - 1;
            int[] marked = Enumerable.Range(row.X * scale, Math.Min(tabs.Width * scale, picture.Width - row.X * scale))
                .Where(x => picture.GetPixel(x, line) == new SKColor(accent.R, accent.G, accent.B)).ToArray();
            Assert.That(marked, Is.Not.Empty, "the active tab's line is at the bottom of the row");
            marked = marked.TakeWhile((x, i) => x == marked[0] + i).ToArray();      // the window's own border may have its colour

            var ink = new List<(int X, int Y)>();
            for (int x = marked[0]; x <= marked[^1]; x++)
            {
                for (int y = row.Y * scale; y < line - 2 * scale; y++)
                {
                    if (Math.Abs(picture.GetPixel(x, y).Green - field.G) > 100)
                        ink.Add((x, y));
                }
            }
            return (marked[0] / scale, marked.Length / scale, ink.Min(i => i.X) / scale,
                (ink.Max(i => i.Y) - ink.Min(i => i.Y) + 1) / scale, Field<Button>("newReportButton").Left - row.X);
        }

        [Test]
        public void AtADisplayScaleOfTwo_TheReportTabsAreDrawnAsAtOne_WithPlusJustAfterThem()
        {
            Show();
            for (int i = 0; i < 6; i++)     // enough for their widths, a little other at each scale, to add up
                Open();
            var one = DrawnTabRow(1);
            try
            {
                Application.UiScale = 2;
                Application.DoEvents();
                TabControl tabs = Field<TabControl>("mainTC");
                int plus = Field<Button>("newReportButton").Left - tabs.Left;      // before a paint lays the row out again
                Assert.That(plus, Is.EqualTo(tabs.GetTabRect(tabs.TabCount - 1).Right + 4), "+ is placed by the tabs as they now are");
                var two = DrawnTabRow(2);
                Assert.That(two.Plus, Is.EqualTo(plus));

                // text is measured in the display's pixels, so a tab may be a pixel wider or narrower
                Assert.That(two.LineLeft, Is.EqualTo(one.LineLeft).Within(8));
                Assert.That(two.LineWidth, Is.EqualTo(one.LineWidth).Within(2));
                Assert.That(two.TitleLeft, Is.EqualTo(one.TitleLeft).Within(9));
                Assert.That(two.TitleHeight, Is.EqualTo(one.TitleHeight).Within(1), "the title's size");
            }
            finally
            {
                Application.UiScale = 1;
            }
        }

        // ── Language ─────────────────────────────────────────────────────────────

        [Test]
        public void InFrench_TheRibbonIsInFrench_WhereItWasTranslated()
        {
            CultureInfo.CurrentUICulture = new CultureInfo("fr");
            using var french = new RdlDesigner("RibbonShellTests", false);

            Assert.That(DesignerShell.Ribbon(french).ApplicationButton.Text, Is.EqualTo("Fichier"), "File, not the tool");
            Assert.That(DesignerShell.FileEntry(french, Ids.FileSave).Text, Is.EqualTo("Sauvegarder"));
            Assert.That(DesignerShell.Tab(french, "Insérer"), Is.Not.Null);
            Assert.That(DesignerShell.TabItem(french, "Insérer", Ids.InsertTextbox).Text, Is.EqualTo("Zone de texte"));
            Assert.That(DesignerShell.TabItems(french).First(i => french.CommandFor(i)?.Id == Ids.ViewPreview).Text, Is.EqualTo("Aperçu"));
            Assert.That(DesignerShell.Field<ToolStripMenuItem>(french, "exportMenu").Text, Is.EqualTo("Exportation"));

            // no accelerator marks or ellipses came along with the translations
            Assert.That(DesignerShell.Clickables(french).OfType<ToolStripItem>().Select(i => i.Text)
                .Where(text => text.Contains('&') || text.EndsWith("...", StringComparison.Ordinal)), Is.Empty);

            // what has no French yet is shown in English rather than left empty
            Assert.That(DesignerShell.TabItems(french).First(i => french.CommandFor(i)?.Id == Ids.EditPaste).Text, Is.EqualTo("Paste"));
        }

        [Test]
        public void InRussian_TheRibbonIsInRussian()
        {
            CultureInfo.CurrentUICulture = new CultureInfo("ru-RU");
            using var russian = new RdlDesigner("RibbonShellTests", false);

            Assert.That(DesignerShell.Ribbon(russian).ApplicationButton.Text, Is.EqualTo("Файл"));
            Assert.That(DesignerShell.FileEntry(russian, Ids.FileSave).Text, Is.EqualTo("Сохранить"));
            Assert.That(DesignerShell.TabItems(russian).First(i => russian.CommandFor(i)?.Id == Ids.ViewPreview).Text, Is.EqualTo("Просмотр"));
            Assert.That(DesignerShell.Clickables(russian).OfType<ToolStripItem>().Select(i => i.Text)
                .Where(text => text.Contains('&') || text.EndsWith("...", StringComparison.Ordinal)), Is.Empty);
        }

        [Test]
        public void InEnglish_NoCaptionHasAnAcceleratorMarkOrAnEllipsis_AndNoneIsMissing()
        {
            DesignerShell.Invoke(_designer, "BuildCustomItemsInsertMenu");
            ToolStripItem[] items = DesignerShell.Clickables(_designer).OfType<ToolStripItem>().ToArray();

            Assert.That(items.Select(i => i.Text).Where(text => text.Contains('&') || text.EndsWith("...", StringComparison.Ordinal)), Is.Empty);
            Assert.That(items.Where(i => string.IsNullOrWhiteSpace(i.Text)).Select(i => i.Name), Is.Empty, "items with no caption");
            Assert.That(items.Where(i => i.Text.StartsWith("Command.", StringComparison.Ordinal) || i.Text.StartsWith("Ribbon.", StringComparison.Ordinal))
                .Select(i => i.Text), Is.Empty, "captions that are not in the resources");
            Assert.That(DesignerShell.Tab(_designer, "Home").Groups.Select(g => g.Text),
                Is.EqualTo(new[] { "Clipboard", "Font", "Alignment", "Insert", "Arrange", "Editing", "View" }));
        }

        // ── Status bar ───────────────────────────────────────────────────────────

        [Test]
        public void TheStatusBar_ShowsTheUnits_AndChangesThem()
        {
            ToolStripDropDownButton units = Field<ToolStripDropDownButton>("statusUnits");
            ToolStripMenuItem[] entries = DesignerShell.Entries(units).ToArray();
            ToolStripMenuItem Entry(string id) => entries.Single(e => _designer.CommandFor(e)?.Id == id);
            _designer.SetMeasureUnits(MeasureUnits.Inches);
            Assert.That(units.Text, Is.EqualTo("Inches"));
            Assert.That(entries.Select(e => e.Text), Is.EqualTo(new[] { "Inches", "Centimeters", "Millimeters" }));

            Entry(Ids.ViewUnitsMillimeters).PerformClick();

            Assert.That(RdlDesigner.MeasureUnits, Is.EqualTo(MeasureUnits.Millimeters));
            Assert.That(units.Text, Is.EqualTo("Millimeters"));
            Assert.That(DialogToolOptions.DesktopConfiguration.Units, Is.EqualTo(MeasureUnits.Millimeters), "where Options keeps them");
            DesignerShell.Opening(units);
            Assert.That(entries.Select(e => e.Checked), Is.EqualTo(new[] { false, false, true }));
        }

        [Test]
        public void TheStatusBar_CountsTheProblemsOfTheLastValidation_UntilAnotherReportIsActive()
        {
            ToolStripItem problems = Field<ToolStripStatusLabel>("statusProblems");
            Assert.That(problems.Visible, Is.False, "nothing was validated yet");
            Assert.That(_designer.CommandFor(problems)?.Id, Is.EqualTo(Ids.ToolsValidateRdl), "a click on it validates again");
            Open();

            _designer.NoteValidationResult(3);
            Assert.That(problems.Visible, Is.True);
            Assert.That(problems.Text, Is.EqualTo("3 problems"));

            _designer.NoteValidationResult(1);
            Assert.That(problems.Text, Is.EqualTo("1 problem"));

            _designer.NoteValidationResult(0);
            Assert.That(problems.Text, Is.EqualTo("No problems"));

            Open();
            Assert.That(problems.Visible, Is.False, "the count was of another report");
        }

        [Test]
        public void TheUndoButton_NamesWhatItWouldUndo()
        {
            Button undo = DesignerShell.RowButton(_designer, Ids.EditUndo);
            ToolTip tips = Field<ToolTip>("_shellToolTip");
            // as the toolbar's Undo button was: there wherever editing is possible, whether or not
            // anything was done yet
            DesignerDocument document = Open();
            Assert.That(undo.Enabled, Is.True);
            Assert.That(Command(Ids.EditUndo).CanExecute, Is.False, "nothing to undo in a report nothing was done to");
            Assert.That(DesignerShell.RowButton(_designer, Ids.EditRedo).Enabled, Is.True);

            Select(document, "A");
            Command(Ids.FormatBold).Execute();
            DesignerShell.Invoke(_designer, "SelectionChanged", _designer, EventArgs.Empty);

            Assert.That(tips.GetToolTip(undo), Does.StartWith("Undo ").And.EndsWith("(Ctrl+Z)"));
            Assert.That(tips.GetToolTip(undo), Does.Contain(document.Editor.UndoDescription));
            Assert.That(document.Editor.UndoDescription, Is.Not.Empty);
        }

        // ── Exit ─────────────────────────────────────────────────────────────────

        [Test]
        public void Exit_AsksAboutUnsavedChangesOnce_AndAsksAgainWhenAnotherWindowStopsIt()
        {
            Show();
            DesignerDocument document = Open();
            document.Modified = true;

            // a window of the host's that stays open, so that the application running the tests does too
            using var other = new Form();
            bool reached = false;
            other.FormClosing += (sender, e) => e.Cancel = reached = true;
            other.Show();
            try
            {
                Assert.That(QuestionsAskedByExit("No"), Is.EqualTo(1));
                Assert.That(reached, Is.True, "the application was closing");

                // it did not close, so the answer is not for the changes made from here on
                Assert.That(QuestionsAskedByExit("Cancel"), Is.EqualTo(1));
            }
            finally
            {
                document.Modified = false;
            }
        }

        // Runs File, Exit, giving every message box the same answer; returns how many there were.
        private int QuestionsAskedByExit(string answer)
        {
            var asked = new HashSet<Form>();
            bool done = false;
            void Look()
            {
                // a look still queued when this returns must not answer the next exit's question
                if (done)
                    return;
                Form box = Application.OpenForms.Cast<Form>().LastOrDefault(f => f is MessageBoxForm);
                if (box != null && asked.Add(box))
                    box.Controls.OfType<Control>().SelectMany(Under).OfType<Button>().First(b => b.Text == answer).PerformClick();
            }
            using var looking = new System.Threading.Timer(_ => Platform.Backend.Post(Look), null, 0, 20);
            Task exit = Command(Ids.FileExit).ExecuteAsync();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            HeadlessRenderer.PumpUntil(() => exit.IsCompleted && clock.ElapsedMilliseconds > 200);     // the closing handler asks on its own
            exit.GetAwaiter().GetResult();
            done = true;
            return asked.Count;
        }

        private static IEnumerable<Control> Under(Control c) => new[] { c }.Concat(c.Controls.OfType<Control>().SelectMany(Under));

        // ── Saved state ──────────────────────────────────────────────────────────

        [Test]
        public void AStateFileWithAToolbarLayout_StillLoads_AndTheLayoutIsNotWrittenAgain()
        {
            string state = Path.Combine(Paths.MajorsilenceRoamingFolder(), "designerstate.xml");
            string recent = ReportFile("recent.rdl");
            File.WriteAllText(state, $@"<?xml version=""1.0"" encoding=""utf-8""?>
<designerstate>
  <RecentFiles><file>{recent}</file></RecentFiles>
  <RecentFilesMax>7</RecentFilesMax>
  <Toolbar><item>New</item><item>Open</item><item>Save</item><item>Space</item><item>Bold</item></Toolbar>
  <EditLines>true</EditLines>
</designerstate>");

            Wait((Task)DesignerShell.Invoke(_designer, "GetStartupStateAsync"));

            Assert.That(_designer.RecentFilesMax, Is.EqualTo(7), "what follows the toolbar layout in the file was read");
            Assert.That(_designer.RecentFiles.Values, Is.EqualTo(new[] { recent }));

            DesignerShell.Invoke(_designer, "SaveStartupState");

            var saved = new XmlDocument();
            saved.Load(state);
            Assert.That(saved.SelectSingleNode("/designerstate/RecentFilesMax")?.InnerText, Is.EqualTo("7"), "the state was saved");
            Assert.That(saved.SelectSingleNode("//Toolbar"), Is.Null);
        }

        [Test]
        public void TheOptionsDialog_HasNoToolbarTab()
        {
            Wait((Task)DesignerShell.Invoke(_designer, "GetStartupStateAsync"));     // the dialog shows the settings the window loaded

            using var options = new DialogToolOptions(_designer);
            string[] tabs = Descendants(options).OfType<TabPage>().Select(t => t.Text).ToArray();

            Assert.That(tabs, Is.Not.Empty, "the dialog's tabs were found");
            Assert.That(tabs.Where(t => t.Contains("Toolbar", StringComparison.OrdinalIgnoreCase)), Is.Empty);
        }

        // ── Preview ──────────────────────────────────────────────────────────────

        [TestCase(true)]
        [TestCase(false)]
        public void ThePreview_ShowsItsProgressInPlace_WhenTheOptionIsOn_AndNeverTheOldDialog(bool on)
        {
            _designer.ShowPreviewWaitDialog = on;
            RdlViewer.RdlViewer preview = Preview(Open());
            Assert.That(preview.ShowProgress, Is.EqualTo(on));
            Assert.That(preview.ShowWaitDialog, Is.False);
        }

        [Test]
        public void ThePreview_OfAReport_ShowsItsPages_WithoutAToolbarOrAnOpenButton()
        {
            DesignerDocument document = Open();
            Show();
            document.DesignTab = DesignTabs.Preview;
            RdlViewer.RdlViewer preview = Preview(document);
            HeadlessRenderer.PumpUntil(() =>
            {
                HeadlessRenderer.CapturePng(_designer, 1100, 700);
                return preview.PageCount > 0;
            }, TimeSpan.FromSeconds(10));

            Assert.That(preview.State, Is.EqualTo(ViewerState.Report));
            Assert.That(preview.ShowThumbnails, Is.False);
            Assert.That(preview.OpenReport == null, Is.True, "opening is the designer's");
            Assert.That(document.Controls.OfType<Control>().SelectMany(Below).OfType<ViewerToolstrip>(), Is.Empty);
        }

        private static RdlViewer.RdlViewer Preview(DesignerDocument document) =>
            document.Controls.OfType<Control>().SelectMany(Below).OfType<RdlViewer.RdlViewer>().Single();

        private static IEnumerable<Control> Below(Control control) =>
            new[] { control }.Concat(control.Controls.OfType<Control>().SelectMany(Below));

        [TestCase(nameof(BuiltInTheme.Light))]
        [TestCase(nameof(BuiltInTheme.Dark))]
        public void TheExpressionBox_WritesInAnInkThatShows(string theme)
        {
            DesignerTheme.Apply(theme, null);
            var box = Field<TextBox>("ctlEditTextbox");
            Assert.That(box.ForeColor.A, Is.EqualTo(255));
            Assert.That(Math.Abs(box.ForeColor.GetBrightness() - box.BackColor.GetBrightness()), Is.GreaterThan(0.5f));
        }
    }
}
