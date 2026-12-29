// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using Majorsilence.Reporting.RdlDesign.Commands;
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.RdlViewer.Shell;
using NUnit.Framework;
using Bitmap = Majorsilence.Forms.Drawing.Bitmap;
using Ids = Majorsilence.Reporting.RdlDesign.Commands.DesignerCommandIds;

namespace Majorsilence.Reporting.RdlDesign.Tests
{
    // The embeddable designer has the designer window's chrome -- its ribbon, expression row and
    // status bar, built by the same shell and bound to the same commands -- less what only a window
    // of many reports has, inside a host application's form.
    [TestFixture]
    [NonParallelizable]     // a whole form is built and shown; the theme is process-wide
    public class EmbeddedRibbonShellTests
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

        // The designer window's keys, less those of what the control does not do: close a report
        // (Ctrl+W), close them all (Ctrl+Shift+W), exit (Ctrl+Q) and show the report in a browser (F6).
        private static readonly (Keys Keys, string Command)[] Shortcuts =
        {
            (Keys.Control | Keys.N, Ids.FileNew),
            (Keys.Control | Keys.O, Ids.FileOpen),
            (Keys.Control | Keys.S, Ids.FileSave),
            (Keys.Control | Keys.P, Ids.FilePrint),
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
            (Keys.F4, Ids.ViewPropertiesWindow),
        };

        private IDisposable _uiThread;
        private Form _host;
        private TextBox _sibling;
        private RdlUserControl _designer;

        [SetUp]
        public void SetUp()
        {
            HeadlessRenderer.Use();
            _uiThread = HeadlessRenderer.UseSynchronizationContext();

            // a host application's form: a box of its own above the designer
            _host = new Form { Width = 1200, Height = 800 };
            _designer = new RdlUserControl { Dock = DockStyle.Fill };
            _sibling = new TextBox { Name = "hostBox", Dock = DockStyle.Top };
            _host.Controls.Add(_designer);
            _host.Controls.Add(_sibling);
        }

        [TearDown]
        public void TearDown()
        {
            _host.Dispose();
            _uiThread.Dispose();
            DesignerTheme.Apply(nameof(BuiltInTheme.Default), null);
        }

        // ── Helpers ──────────────────────────────────────────────────────────────

        private DesignerChrome Chrome => DesignerShell.Chrome(_designer);

        private ShellCommand Command(string id) => Chrome.Commands[id];

        private ToolStripItem OnTab(string tab, string commandId) => DesignerShell.TabItem(_designer, tab, commandId);

        private RdlEditPreview Editor => DesignerShell.Field<RdlEditPreview>(_designer, "rdlEditPreview1");

        private void Show()
        {
            _host.Show();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            HeadlessRenderer.PumpUntil(() => clock.ElapsedMilliseconds > 150);
        }

        // Selects a textbox of the report and has the control hear of it, as a click on it does.
        private void Select(string name)
        {
            Editor.DrawCtl.SetSelection(Editor.ReportDocument.SelectSingleNode($"//*[@Name='{name}']"), false);
            DesignerShell.Invoke(_designer, "SelectionChanged");
        }

        // Replaces what a command does with a count of the times it ran, and lets it run whatever the
        // state of the control: the command object stays the one the keys and the ribbon hold.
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

        private static IEnumerable<Control> Descendants(Control control) =>
            control.Controls.Cast<Control>().SelectMany(c => new[] { c }.Concat(Descendants(c)));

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

        private static void AssertDrawnIn(Bitmap picture, System.Drawing.Color expected, string message)
        {
            System.Drawing.Color stroke = StrokePixel(picture);
            Assert.That(stroke.A, Is.GreaterThan(100), message);
            Assert.That(new[] { stroke.R - expected.R, stroke.G - expected.G, stroke.B - expected.B }.Max(Math.Abs), Is.LessThanOrEqualTo(3),
                $"{message}: drawn in {stroke}, not {expected}");
        }

        // ── What the control shows ───────────────────────────────────────────────

        [Test]
        public void TheControl_ShowsTheRibbon_TheExpressionRow_AndTheStatusBar_WithoutReportTabs()
        {
            Control[] all = Descendants(_designer).ToArray();
            Control status = DesignerShell.Field<StatusStrip>(_designer, "statusStrip1");

            // top to bottom: the row above the ribbon, the ribbon, the expression row, the report, the status bar
            Assert.That(_designer.Controls.Cast<Control>().Select(c => c.Name),
                Is.EquivalentTo(new[] { "documentRow", "ribbon", "expressionRow", "splitContainer1", "statusStrip1" }));
            Assert.That(DesignerShell.Ribbon(_designer).TabPages.Select(p => p.Text), Is.EqualTo(DesignerShell.Tabs));
            Assert.That(all.OfType<ToolStrip>().Where(strip => !ReferenceEquals(strip, status)), Is.Empty,
                "the old toolbars are gone: the status bar is the only strip");
            Assert.That(DesignerShell.Field<TextBox>(_designer, "ctlEditTextbox"), Is.Not.Null, "the expression box");
            Assert.That(DesignerShell.StatusBar(_designer).Select(i => i.Name), Does.Contain("statusSelected").And.Contain("statusPosition"));

            // one report: no tabs, and no "+" to add another
            Assert.That(Descendants(DesignerShell.Field<Panel>(_designer, "documentRow")).OfType<TabControl>(), Is.Empty, "no report tabs");
            Assert.That(DesignerShell.TryField<TabControl>(_designer, "mainTC"), Is.Null);
            Assert.That(DesignerShell.TryField<Button>(_designer, "newReportButton"), Is.Null, "no \"+\"");
            Assert.That(DesignerShell.DocumentRow(_designer).Select(b => DesignerShell.CommandFor(_designer, b)?.Id),
                Is.EqualTo(new[] { Ids.FileSave, Ids.EditUndo, Ids.EditRedo, Ids.ViewToggleTheme }));
        }

        [Test]
        public void TheFileButton_HoldsOnlyWhatTheControlCanDo()
        {
            ToolStripDropDownButton file = DesignerShell.Ribbon(_designer).ApplicationButton;

            Assert.That(file.Visible, Is.True, "the File button is shown by default");
            Assert.That(_designer.ShowFileButton, Is.True);
            Assert.That(file.DropDownItems.OfType<ToolStripMenuItem>().Select(i => i.Text),
                Is.EqualTo(new[] { "New Report", "Open", "Save", "Save As", "Print", "Export" }));
            Assert.That(DesignerShell.Field<ToolStripMenuItem>(_designer, "exportMenu").DropDownItems.Count, Is.EqualTo(13));
            Assert.That(DesignerShell.TryField<ToolStripMenuItem>(_designer, "recentFilesMenu"), Is.Null, "no Recent Files");
            Assert.That(DesignerShell.TryField<ToolStripMenuItem>(_designer, "aboutMenuItem"), Is.Null, "no About");
        }

        [Test]
        public void ShowFileButton_Off_HidesTheFileButton_AndTheSaveButton()
        {
            Show();
            ToolStripDropDownButton file = DesignerShell.Ribbon(_designer).ApplicationButton;
            Button save = DesignerShell.RowButton(_designer, Ids.FileSave);
            Button undo = DesignerShell.RowButton(_designer, Ids.EditUndo);
            int undoLeft = undo.Left;

            _designer.ShowFileButton = false;

            Assert.That(file.Visible, Is.False);
            Assert.That(save.Visible, Is.False);
            Assert.That(undo.Left, Is.LessThan(undoLeft), "Undo moves into the place Save left");

            _designer.ShowFileButton = true;
            Assert.That(file.Visible, Is.True);
            Assert.That(save.Visible, Is.True);
        }

        [Test]
        public void TheThemeSwitch_IsHiddenByDefault_AndShownByItsProperty()
        {
            Show();
            Button theme = DesignerShell.RowButton(_designer, Ids.ViewToggleTheme);

            Assert.That(_designer.ShowThemeSwitch, Is.False);
            Assert.That(theme.Visible, Is.False, "the theme is the host's to choose");

            _designer.ShowThemeSwitch = true;
            Assert.That(theme.Visible, Is.True);
            Assert.That(theme.Right, Is.LessThanOrEqualTo(theme.Parent.Width).And.GreaterThan(theme.Parent.Width / 2), "at the right of the row");

            // it switches this control's theme only
            DesignerTheme.Apply(DesignerChrome.LightThemeName, null);
            theme.PerformClick();
            Assert.That(_designer.ThemeScope, Is.Not.Null);
            using (_designer.ThemeScope.Enter())
                Assert.That(ChromeColors.IsDarkTheme, Is.True);
            Assert.That(ChromeColors.IsDarkTheme, Is.False, "the host application keeps its theme");
        }

        [Test]
        public void EveryCommand_TheControlRegisters_CanBeReachedFromIt()
        {
            HashSet<string> reachable = DesignerShell.ReachableCommandIds(_designer);
            string[] registered = Chrome.Commands.Select(c => c.Id).ToArray();

            Assert.That(registered.Length, Is.AtLeast(90));
            Assert.That(registered.Where(id => !reachable.Contains(id)), Is.Empty,
                "commands that neither the ribbon, the File menu, the row above the ribbon nor the status bar offers");
            Assert.That(reachable.Where(id => !registered.Contains(id)), Is.Empty);

            // what is the designer window's alone
            Assert.That(registered, Has.None.EqualTo(Ids.FileClose).And.None.EqualTo(Ids.FileExit)
                .And.None.EqualTo(Ids.ToolsOptions).And.None.EqualTo(Ids.HelpAbout).And.None.EqualTo(Ids.WindowCloseAll));
        }

        // ── Keys ─────────────────────────────────────────────────────────────────

        [Test]
        public void EveryKey_RunsItsCommandOnce_WhenTheFocusIsInTheControl()
        {
            Assert.That(Chrome.Commands.Where(c => c.ShortcutKeys != Keys.None).Select(c => (c.ShortcutKeys, c.Id)),
                Is.EquivalentTo(Shortcuts), "the keys the commands have");

            var runs = new Dictionary<string, Func<int>>();
            foreach (ShellCommand command in Chrome.Commands)
                runs[command.Id] = CountRuns(command);
            Show();
            Editor.Focus();
            Assert.That(_host.ActiveControl, Is.Not.SameAs(_sibling), "the focus is in the control");

            foreach ((Keys keys, string id) in Shortcuts)
            {
                int[] before = runs.Values.Select(count => count()).ToArray();

                bool handled = HeadlessRenderer.KeyDown(_host, keys);

                Assert.That(handled, Is.True, $"{keys} was not taken");
                Assert.That(runs[id]() - before[Array.IndexOf(runs.Keys.ToArray(), id)], Is.EqualTo(1), $"{keys} ran {id} this many times");
                Assert.That(runs.Values.Sum(count => count()) - before.Sum(), Is.EqualTo(1), $"{keys} ran something else as well");
            }
        }

        [Test]
        public void TheKeys_AreTheHostsOwn_WhenTheFocusIsElsewhereOnItsForm()
        {
            var runs = new Dictionary<string, Func<int>>();
            foreach (ShellCommand command in Chrome.Commands)
                runs[command.Id] = CountRuns(command);

            // the host's form has a menu with keys of its own
            int hostSaves = 0;
            var hostSave = new ToolStripMenuItem("Save") { ShortcutKeys = Keys.Control | Keys.S };
            hostSave.Click += (sender, e) => hostSaves++;
            var menu = new MenuStrip();
            menu.Items.Add(new ToolStripMenuItem("File", null, hostSave));
            _host.Controls.Add(menu);
            _host.MainMenuStrip = menu;
            Show();

            _sibling.Focus();
            Assert.That(_host.ActiveControl, Is.SameAs(_sibling));

            foreach ((Keys keys, string _) in Shortcuts)
                HeadlessRenderer.KeyDown(_host, keys);

            Assert.That(runs.Values.Sum(count => count()), Is.EqualTo(0), "the control took a key pressed in the host's box");
            Assert.That(hostSaves, Is.EqualTo(1), "Ctrl+S went to the host's menu");

            // the focus in the control, with its File button hidden: the File keys are the host's
            _designer.ShowFileButton = false;
            Editor.Focus();
            HeadlessRenderer.KeyDown(_host, Keys.Control | Keys.S);
            Assert.That(runs[Ids.FileSave](), Is.EqualTo(0), "the control kept a File key it gave up");
            Assert.That(hostSaves, Is.EqualTo(2));

            HeadlessRenderer.KeyDown(_host, Keys.Control | Keys.X);
            Assert.That(runs[Ids.EditCut](), Is.EqualTo(1), "the other keys are still the control's");
        }

        // ── The ribbon follows the report ────────────────────────────────────────

        [Test]
        public void BoldAlignmentAndInsert_FollowTheSelection()
        {
            ToolStripItem bold = OnTab("Home", Ids.FormatBold);
            ToolStripItem alignRight = OnTab("Home", Ids.FormatTextAlignRight);
            ToolStripItem insert = OnTab("Insert", Ids.InsertTable);

            Assert.That(new[] { bold.Enabled, insert.Enabled }, Is.All.False, "no report yet");

            Show();
            _designer.SourceRdl = Rdl;
            Assert.That(new[] { bold.Enabled, alignRight.Enabled, insert.Enabled }, Is.All.True, "a report, in Design");

            Select("A");
            ((ToolStripButton)bold).PerformClick();
            ((ToolStripButton)alignRight).PerformClick();
            Assert.That(bold.Checked, Is.True);
            Assert.That(alignRight.Checked, Is.True);
            Assert.That(_designer.Modified, Is.True);

            Select("B");
            HeadlessRenderer.PumpUntil(() => !bold.Checked && !alignRight.Checked);
            Select("A");
            HeadlessRenderer.PumpUntil(() => bold.Checked && alignRight.Checked);

            // the insert tool is armed, and put away once the item is placed
            ((ToolStripButton)insert).PerformClick();
            Assert.That(insert.Checked, Is.True);
            Assert.That(_designer.CurrentInsert, Is.EqualTo("Table"));
            Chrome.ReportItemInserted();
            Assert.That(insert.Checked, Is.False);
            Assert.That(_designer.CurrentInsert, Is.Null);
        }

        [Test]
        public void UseTheme_DrawsTheIconsAgain_InTheThemesTextColour()
        {
            Show();
            ToolStripItem cut = OnTab("Home", Ids.EditCut);
            ToolStripMenuItem open = DesignerShell.FileEntry(_designer, Ids.FileOpen);

            _designer.UseTheme(DesignerChrome.LightThemeName);
            System.Drawing.Color lightText = _designer.ThemeScope.ForegroundColor;
            AssertDrawnIn((Bitmap)cut.Image, lightText, "light");

            _designer.UseTheme(DesignerChrome.DarkThemeName);
            System.Drawing.Color darkText = _designer.ThemeScope.ForegroundColor;
            Assert.That(darkText.ToArgb(), Is.Not.EqualTo(lightText.ToArgb()));
            AssertDrawnIn((Bitmap)cut.Image, darkText, "a ribbon item in the dark theme");
            AssertDrawnIn((Bitmap)open.Image, darkText, "a File menu entry in the dark theme");
        }

        // ── Submenus ─────────────────────────────────────────────────────────────

        // Before Majorsilence.Forms 26.13.1 only the submenu closed in a browser, and the File menu stayed open over the report.
        [Test]
        public void AnEntryOfASubmenu_ClosesTheMenuItIsIn()
        {
            _designer.SourceRdl = DialogOutputTests.Report;
            Show();
            Editor.DrawCtl.SetSelection(DialogOutputTests.Named(Editor.DrawCtl, "Title"), false);
            Chrome.SelectionChanged();
            var padding = (ToolStripDropDownButton)DesignerShell.TabItems(_designer, "Home").First(i => i.Name == "Ribbon.Group.Padding" || i.Name == "Ribbon.Menu.Padding");
            var sub = padding.DropDownItems.OfType<ToolStripMenuItem>().First();
            var entry = sub.DropDownItems.OfType<ToolStripMenuItem>().First();
            padding.ShowDropDown();
            sub.ShowDropDown();
            Assert.That(padding.IsDropDownOpened && sub.IsDropDownOpened, Is.True);
            bool clicked = false;
            entry.Click += (_, _) => clicked = true;

            // With the mouse: PerformClick only runs the entry.
            WindowBase popup = PopupOf(entry), menu = PopupOf(sub);
            Assert.That(popup.Visible && menu.Visible && popup != menu, Is.True);
            HeadlessRenderer.CapturePng(popup);     // lays the entries out
            HeadlessRenderer.Click(popup, entry.Bounds.X + entry.Bounds.Width / 2, entry.Bounds.Y + entry.Bounds.Height / 2);

            Assert.That(clicked, Is.True);
            Assert.That(popup.Visible, Is.False, "the submenu");
            Assert.That(menu.Visible, Is.False, "the menu it is in");
        }

        private static WindowBase PopupOf(ToolStripItem entry) =>
            (WindowBase)typeof(Control).GetMethod("FindWindow", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(entry.GetCurrentParent(), null);

        // ── The keyboard in a text field ─────────────────────────────────────────

        // Cut in a property's field took the selected items out of the report, and Select All selected all of them.
        [Test]
        public void TheClipboardAndSelectAllKeys_AreTheFocusedTextFields()
        {
            _designer.SourceRdl = DialogOutputTests.Report;
            Show();
            var draw = Editor.DrawCtl;
            draw.SetSelection(DialogOutputTests.Named(draw, "Title"), false);
            Chrome.SelectionChanged();
            string report = _designer.GetRdlText();
            var panel = DesignerShell.Field<PropertyCtl>(_designer, "mainProperties");
            TextBox field = panel.CommonView.TextFieldFor("Value").Box;
            string value = field.Text;
            Assert.That(value, Is.Not.Empty);
            field.Focus();

            HeadlessRenderer.KeyDown(_host, Keys.Control | Keys.A);
            Assert.That(field.SelectionLength, Is.EqualTo(value.Length));
            Assert.That(draw.SelectedCount, Is.EqualTo(1), "the report's selection is left alone");

            HeadlessRenderer.KeyDown(_host, Keys.Control | Keys.X);
            Assert.That(field.Text, Is.Empty);
            Assert.That(Clipboard.GetText(), Is.EqualTo(value));
            Assert.That(_designer.GetRdlText(), Is.EqualTo(report), "nothing is taken out of the report");

            HeadlessRenderer.KeyDown(_host, Keys.Control | Keys.V);
            Assert.That(field.Text, Is.EqualTo(value));
            Assert.That(_designer.GetRdlText(), Is.EqualTo(report));
        }
    }
}
