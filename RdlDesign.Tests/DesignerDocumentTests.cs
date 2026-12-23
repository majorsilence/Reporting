// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Drawing;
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
using Majorsilence.Reporting.RdlViewer;
using Majorsilence.Reporting.RdlViewer.Shell;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlDesign.Tests
{
    // The designer shell's open reports: each is a document (a control, not a window) with a tab.
    // One is active; it alone shows in the document area and the rest of the shell follows it.
    [TestFixture]
    [NonParallelizable]     // each test builds a whole designer window; some move the settings folder
    public class DesignerDocumentTests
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

        private RdlDesigner _designer;
        private string _folder;             // report files the tests open
        private string _settingsFolder;     // set by the tests that read or write designerstate.xml

        [SetUp]
        public void SetUp()
        {
            // The window is never shown, so its Load handler does not run: no saved session is
            // reopened and no settings are read or written.
            _designer = new RdlDesigner("DesignerDocumentTests", false);
            _folder = Path.Combine(Path.GetTempPath(), "designer-documents-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);

            // The tab row is live, as it is in a window that has been shown: choosing a tab is
            // announced. (Only the tab row: the window itself stays unloaded.)
            Tabs.CreateControl();
        }

        [TearDown]
        public void TearDown()
        {
            _designer.Dispose();
            Directory.Delete(_folder, true);

            if (_settingsFolder != null)
            {
                ReportingBranding.Current = new ReportingBranding();
                Paths.ApplicationFolderName = "MajorsilenceReporting";
                foreach (var folder in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData })
                {
                    string dir = Path.Combine(Environment.GetFolderPath(folder), _settingsFolder);
                    if (Directory.Exists(dir))
                        Directory.Delete(dir, true);
                }
                _settingsFolder = null;
            }
        }

        // a field of the window, or of its ribbon shell
        private T Field<T>(string name) where T : class => DesignerShell.Field<T>(_designer, name);

        private object Invoke(string method, params object[] args) => DesignerShell.Invoke(_designer, method, args);

        private TabControl Tabs => Field<TabControl>("mainTC");

        // Save in the document row and Bold on the Home tab: one command that needs a report and
        // one that needs it on its Design tab.
        private Button SaveButton => DesignerShell.RowButton(_designer, DesignerCommandIds.FileSave);

        private ToolStripItem BoldButton => DesignerShell.TabItem(_designer, "Home", DesignerCommandIds.FormatBold);

        private Panel DocumentArea => Field<Panel>("documentPanel");

        private ShellCommand Command(string id) => _designer.Commands[id];

        private string[] TabTitles => Tabs.TabPages.Select(p => p.Text).ToArray();

        // The documents showing in the document area.
        private DesignerDocument[] Showing =>
            DocumentArea.Controls.OfType<DesignerDocument>().Where(d => d.Visible).ToArray();

        // Opens a report that has no file yet, as File > New does.
        private async Task<DesignerDocument> OpenNewAsync()
        {
            DesignerDocument document = await _designer.OpenDocumentAsync(null, Rdl, false);
            Assert.That(document, Is.Not.Null, "the report did not open");
            Assert.That(document.Modified, Is.False, "a report nothing was done to has no unsaved changes");
            return document;
        }

        private string ReportFile(string name)
        {
            string file = Path.Combine(_folder, name);
            File.WriteAllText(file, Rdl);
            return file;
        }

        private async Task<DesignerDocument> OpenFileAsync(string name)
        {
            DesignerDocument document = await _designer.OpenDocumentAsync(new Uri(ReportFile(name)), null, false);
            Assert.That(document, Is.Not.Null, "the report did not open");
            return document;
        }

        // An answer waiting for a message box: whether one came up and was answered.
        private sealed class Answer
        {
            public bool Given;
            public bool Withdrawn;      // set once the test has moved on, so it answers no later box
        }

        // Answers the "save changes?" question the next message box asks, once messages are handled
        // while it is up: see CloseWhileAsked.
        private static Answer AnswerNextMessageBox(string button)
        {
            var answer = new Answer();
            Platform.Backend.Post(() =>
            {
                if (answer.Withdrawn)
                    return;
                Form box = Application.OpenForms.Cast<Form>().LastOrDefault(f => f is MessageBoxForm);
                if (box == null)
                    return;
                answer.Given = true;
                AllControls(box).OfType<Button>().First(b => b.Text == button).PerformClick();
            });
            return answer;
        }

        // File, Close, with the messages handled that the question it asks needs for its answer.
        private async Task CloseWhileAsked()
        {
            Task close = Command(DesignerCommandIds.FileClose).ExecuteAsync();
            HeadlessRenderer.PumpUntil(() => close.IsCompleted);
            await close;
        }

        private static void AssertAsked(Answer answer)
        {
            answer.Withdrawn = true;
            Assert.That(answer.Given, Is.True, "nothing asked whether to save the changes");
        }

        private static IEnumerable<Control> AllControls(Form form) => form.Controls.Cast<Control>().SelectMany(Self);

        private static IEnumerable<Control> Self(Control c) =>
            new[] { c }.Concat(c.Controls.Cast<Control>().SelectMany(Self));

        // Has the designer keep its settings in a folder of the test's own.
        private string UseOwnSettingsFolder()
        {
            _settingsFolder = "DesignerDocumentTests" + Guid.NewGuid().ToString("N");
            ReportingBranding.Current.SettingsFolderName = _settingsFolder;
            return Path.Combine(Paths.MajorsilenceRoamingFolder(), "designerstate.xml");
        }

        [Test]
        public async Task OpeningTwoReports_GivesTwoDocumentsAndTwoTabs_AndShowsOnlyTheSecond()
        {
            DesignerDocument first = await OpenFileAsync("first.rdl");
            DesignerDocument second = await OpenFileAsync("second.rdl");

            Assert.That(_designer.Documents, Is.EqualTo(new[] { first, second }));
            Assert.That(TabTitles, Is.EqualTo(new[] { "first.rdl", "second.rdl" }));
            Assert.That(_designer.ActiveDocument, Is.SameAs(second));
            Assert.That(Tabs.SelectedTab, Is.SameAs(second.Tab));
            Assert.That(Showing, Is.EqualTo(new[] { second }), "only the active report shows");
            Assert.That(first.Parent, Is.SameAs(DocumentArea), "a report that is not showing is still in the document area");
        }

        [Test]
        public async Task SelectingATab_ActivatesItsDocument()
        {
            DesignerDocument first = await OpenFileAsync("first.rdl");
            DesignerDocument second = await OpenFileAsync("second.rdl");

            Tabs.SelectedIndex = 0;

            Assert.That(_designer.ActiveDocument, Is.SameAs(first));
            Assert.That(Showing, Is.EqualTo(new[] { first }));

            Tabs.SelectTab(second.Tab);

            Assert.That(_designer.ActiveDocument, Is.SameAs(second));
            Assert.That(Showing, Is.EqualTo(new[] { second }));
        }

        [Test]
        public async Task OpeningAFileThatIsAlreadyOpen_ActivatesItsDocument_InsteadOfOpeningItAgain()
        {
            DesignerDocument first = await OpenFileAsync("first.rdl");
            DesignerDocument second = await OpenFileAsync("second.rdl");

            DesignerDocument again = await _designer.OpenDocumentAsync(first.SourceFile, null, false);

            Assert.That(again, Is.SameAs(first));
            Assert.That(_designer.Documents, Is.EqualTo(new[] { first, second }));
            Assert.That(Tabs.TabCount, Is.EqualTo(2));
            Assert.That(_designer.ActiveDocument, Is.SameAs(first));
            Assert.That(Tabs.SelectedTab, Is.SameAs(first.Tab));
            Assert.That(Showing, Is.EqualTo(new[] { first }));
        }

        [Test]
        public async Task ClosingTheActiveDocument_RemovesItsTab_AndActivatesTheOneBeforeIt()
        {
            DesignerDocument first = await OpenFileAsync("first.rdl");
            DesignerDocument second = await OpenFileAsync("second.rdl");
            DesignerDocument third = await OpenFileAsync("third.rdl");
            _designer.ActivateDocument(second);

            await Command(DesignerCommandIds.FileClose).ExecuteAsync();

            Assert.That(_designer.Documents, Is.EqualTo(new[] { first, third }));
            Assert.That(TabTitles, Is.EqualTo(new[] { "first.rdl", "third.rdl" }));
            Assert.That(_designer.ActiveDocument, Is.SameAs(first));
            Assert.That(Tabs.SelectedTab, Is.SameAs(first.Tab));
            Assert.That(Showing, Is.EqualTo(new[] { first }));
            Assert.That(second.IsDisposed, Is.True, "the closed report is let go");
            Assert.That(DocumentArea.Controls.Contains(second), Is.False);
        }

        [Test]
        public async Task ClosingTheFirstDocument_ActivatesTheOneThatIsNowFirst()
        {
            DesignerDocument first = await OpenFileAsync("first.rdl");
            DesignerDocument second = await OpenFileAsync("second.rdl");
            await OpenFileAsync("third.rdl");
            _designer.ActivateDocument(first);

            await Command(DesignerCommandIds.FileClose).ExecuteAsync();

            Assert.That(_designer.ActiveDocument, Is.SameAs(second));
            Assert.That(Tabs.SelectedTab, Is.SameAs(second.Tab));
            Assert.That(Showing, Is.EqualTo(new[] { second }));
        }

        [Test]
        public async Task ClosingADocumentThatIsNotActive_LeavesTheActiveOneAsItIs()
        {
            DesignerDocument first = await OpenFileAsync("first.rdl");
            DesignerDocument second = await OpenFileAsync("second.rdl");
            DesignerDocument third = await OpenFileAsync("third.rdl");
            DesignerDocument fourth = await OpenFileAsync("fourth.rdl");
            _designer.ActivateDocument(third);

            // one whose tab is before the active report's, and not next to it
            Assert.That(await first.CloseAsync(), Is.True);

            Assert.That(_designer.Documents, Is.EqualTo(new[] { second, third, fourth }));
            Assert.That(TabTitles, Is.EqualTo(new[] { "second.rdl", "third.rdl", "fourth.rdl" }));
            Assert.That(_designer.ActiveDocument, Is.SameAs(third));
            Assert.That(Tabs.SelectedTab, Is.SameAs(third.Tab));
            Assert.That(Showing, Is.EqualTo(new[] { third }));

            // one whose tab is after it
            Assert.That(await fourth.CloseAsync(), Is.True);

            Assert.That(_designer.Documents, Is.EqualTo(new[] { second, third }));
            Assert.That(TabTitles, Is.EqualTo(new[] { "second.rdl", "third.rdl" }));
            Assert.That(_designer.ActiveDocument, Is.SameAs(third));
            Assert.That(Tabs.SelectedTab, Is.SameAs(third.Tab));
            Assert.That(Showing, Is.EqualTo(new[] { third }));
        }

        [Test]
        public async Task CloseAllButThis_LeavesOnlyTheActiveDocument()
        {
            await OpenFileAsync("first.rdl");
            DesignerDocument second = await OpenFileAsync("second.rdl");
            await OpenFileAsync("third.rdl");
            _designer.ActivateDocument(second);

            await Command(DesignerCommandIds.WindowCloseAllButCurrent).ExecuteAsync();

            Assert.That(_designer.Documents, Is.EqualTo(new[] { second }));
            Assert.That(TabTitles, Is.EqualTo(new[] { "second.rdl" }));
            Assert.That(_designer.ActiveDocument, Is.SameAs(second));
            Assert.That(Showing, Is.EqualTo(new[] { second }));
        }

        [Test]
        public async Task CloseAll_LeavesNoDocument_AndTheShellHasNothingToActOn()
        {
            string caption = _designer.Text;
            await OpenFileAsync("first.rdl");
            await OpenFileAsync("second.rdl");
            Assert.That(Command(DesignerCommandIds.WindowCloseAll).CanExecute, Is.True);
            Assert.That(Command(DesignerCommandIds.WindowCloseAll).ShortcutKeys, Is.EqualTo(Keys.Control | Keys.Shift | Keys.W));

            await Command(DesignerCommandIds.WindowCloseAll).ExecuteAsync();

            Assert.That(_designer.Documents, Is.Empty);
            Assert.That(Tabs.TabCount, Is.Zero);
            Assert.That(_designer.ActiveDocument, Is.Null);
            Assert.That(DocumentArea.Controls.Count, Is.Zero);
            Assert.That(Command(DesignerCommandIds.WindowCloseAll).CanExecute, Is.False);
            Assert.That(Command(DesignerCommandIds.FileSave).CanExecute, Is.False);
            Assert.That(SaveButton.Enabled, Is.False, "the Save button with no report open");
            Assert.That(BoldButton.Enabled, Is.False, "the Bold button with no report open");
            Assert.That(_designer.Text, Is.EqualTo(caption), "the caption names no report");
            Assert.That(Tabs.SelectedTab, Is.Null, "the tab row has no tab selected");

            // and a report opened after that is the active one, on the only tab
            DesignerDocument again = await OpenFileAsync("first.rdl");

            Assert.That(_designer.Documents, Is.EqualTo(new[] { again }));
            Assert.That(_designer.ActiveDocument, Is.SameAs(again));
            Assert.That(Tabs.SelectedTab, Is.SameAs(again.Tab));
            Assert.That(Showing, Is.EqualTo(new[] { again }));
        }

        [Test]
        public async Task TheDesigner_IsNotAnMdiContainer_AndADocumentIsAControlInIt()
        {
            DesignerDocument document = await OpenNewAsync();

            Assert.That(_designer.IsMdiContainer, Is.False);
            Assert.That(_designer.MdiChildren, Is.Empty);
            Assert.That(typeof(Form).IsAssignableFrom(typeof(DesignerDocument)), Is.False, "a document is not a window");
            Assert.That(document, Is.InstanceOf<UserControl>());
            Assert.That(document.Parent, Is.SameAs(DocumentArea));
            Assert.That(document.FindForm(), Is.SameAs(_designer));
        }

        [Test]
        public async Task TheDocumentArea_IsBetweenTheExpressionRowAndTheStatusBar_BesideTheProperties_AndTheDocumentFillsIt()
        {
            DesignerDocument document = await OpenNewAsync();
            _designer.PerformLayout();
            Control documentRow = Tabs.Parent;      // the top row of the window, which holds the tabs
            Control ribbon = DesignerShell.Ribbon(_designer);
            Control expressionRow = Field<Panel>("expressionRow");
            Control status = Field<StatusStrip>("statusStrip1");
            Control splitter = Field<Splitter>("mainSP");

            // top to bottom: the document row, the ribbon, the expression row, then the reports
            Assert.That(Tabs.Visible, Is.True, "the tab row is always shown");
            Assert.That(documentRow.Top, Is.Zero);
            Assert.That(ribbon.Top, Is.EqualTo(documentRow.Bottom));
            Assert.That(expressionRow.Top, Is.EqualTo(ribbon.Bottom));
            Assert.That(new[] { documentRow.Width, ribbon.Width, expressionRow.Width, status.Width },
                Is.All.EqualTo(_designer.ClientSize.Width), "the rows span the window");
            Assert.That(DocumentArea.Left, Is.Zero);
            Assert.That(DocumentArea.Top, Is.EqualTo(expressionRow.Bottom));
            Assert.That(DocumentArea.Bottom, Is.EqualTo(status.Top));
            Assert.That(DocumentArea.Right, Is.EqualTo(splitter.Left), "the properties window and its splitter are beside it");
            Assert.That(DocumentArea.Width, Is.GreaterThan(_designer.ClientSize.Width / 2));
            Assert.That(DocumentArea.Height, Is.GreaterThan(_designer.ClientSize.Height / 2));
            Assert.That(document.Bounds, Is.EqualTo(DocumentArea.ClientRectangle));

            // and goes on filling it as the window is resized
            Size area = DocumentArea.Size;
            _designer.ClientSize = new Size(_designer.ClientSize.Width + 200, _designer.ClientSize.Height + 100);
            _designer.PerformLayout();

            Assert.That(DocumentArea.Size, Is.EqualTo(new Size(area.Width + 200, area.Height + 100)));
            Assert.That(document.Bounds, Is.EqualTo(DocumentArea.ClientRectangle));
        }

        [Test]
        public async Task Save_CanRun_OnceADocumentIsActive_AndNotOnceTheLastHasClosed()
        {
            Button save = SaveButton;
            ToolStripItem bold = BoldButton;
            Assert.That(Command(DesignerCommandIds.FileSave).CanExecute, Is.False, "Save with no report open");

            DesignerDocument document = await OpenNewAsync();

            // (no report's view changed: making it the active one is what brought the ribbon along)
            Assert.That(Command(DesignerCommandIds.FileSave).CanExecute, Is.True);
            Assert.That(save.Enabled, Is.True, "the Save button once a report is active");
            Assert.That(bold.Enabled, Is.True, "the Bold button once a report is active on its Design tab");

            Assert.That(await document.CloseAsync(), Is.True);

            Assert.That(Command(DesignerCommandIds.FileSave).CanExecute, Is.False, "Save after the last report closed");
            Assert.That(save.Enabled, Is.False, "the Save button after the last report closed");
            Assert.That(bold.Enabled, Is.False, "the Bold button after the last report closed");
        }

        [Test]
        public async Task ActivatingADocument_BringsTheRibbonTheStatusBarAndThePropertiesWithIt()
        {
            ToolStripItem insertTextbox = DesignerShell.TabItem(_designer, "Home", DesignerCommandIds.InsertTextbox);
            ToolStripItem selected = Field<ToolStripItem>("statusSelected");
            PropertyCtl properties = Field<PropertyCtl>("mainProperties");

            // the first report has a textbox selected and the insert tool armed ...
            DesignerDocument first = await OpenFileAsync("first.rdl");
            first.DrawCtl.SetSelection(first.ReportDocument.SelectSingleNode("//*[@Name='B']"), false);
            Command(DesignerCommandIds.InsertTextbox).Execute();
            Assert.That(insertTextbox.Checked, Is.True);
            Assert.That(first.SelectionName, Is.EqualTo("B in Body"));
            Assert.That(PropertiesOf(properties), Is.SameAs(first.DrawCtl));

            // ... the second has neither
            DesignerDocument second = await OpenFileAsync("second.rdl");
            Assert.That(insertTextbox.Checked, Is.False, "the insert tool of the report that became active");
            Assert.That(selected.Text, Is.Empty, "the selection of the report that became active");
            Assert.That(PropertiesOf(properties), Is.SameAs(second.DrawCtl), "the properties window shows the active report");

            _designer.ActivateDocument(first);

            Assert.That(insertTextbox.Checked, Is.True, "back on the report whose insert tool is armed");
            Assert.That(selected.Text, Is.EqualTo("B in Body"), "back on the report with a textbox selected");
            Assert.That(PropertiesOf(properties), Is.SameAs(first.DrawCtl));
        }

        [Test]
        public async Task ActivatingADocument_ChecksTheTextStyleButtons_FromItsSelection()
        {
            ToolStripItem bold = BoldButton;

            // a bold textbox is selected in the first report, a plain one in the second
            DesignerDocument first = await OpenFileAsync("first.rdl");
            first.DrawCtl.SetSelection(first.ReportDocument.SelectSingleNode("//*[@Name='A']"), false);
            Command(DesignerCommandIds.FormatBold).Execute();
            Assert.That(bold.Checked, Is.True);

            DesignerDocument second = await OpenFileAsync("second.rdl");
            second.DrawCtl.SetSelection(second.ReportDocument.SelectSingleNode("//*[@Name='A']"), false);
            _designer.ActivateDocument(first);
            await StyleReadAsync(() => bold.Checked);

            _designer.ActivateDocument(second);
            await StyleReadAsync(() => !bold.Checked);
            Assert.That(bold.Checked, Is.False, "the Bold button on a report whose selected textbox is plain");

            _designer.ActivateDocument(first);
            await StyleReadAsync(() => bold.Checked);
            Assert.That(bold.Checked, Is.True, "the Bold button on a report whose selected textbox is bold");
        }

        // The selection's text style is read asynchronously: gives the read time to show.
        private static async Task StyleReadAsync(Func<bool> shown)
        {
            for (int i = 0; i < 100 && !shown(); i++)
            {
                Application.DoEvents();
                await Task.Delay(10);
            }
        }

        private static DesignXmlDraw PropertiesOf(PropertyCtl properties) =>
            (DesignXmlDraw)typeof(PropertyCtl).GetField("_Draw", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(properties);

        [Test]
        public async Task ADocumentsTab_ShowsItsTitle_AndTheCaptionNamesTheActiveReportAndItsUnsavedChanges()
        {
            string caption = _designer.Text;
            DesignerDocument untitled = await OpenNewAsync();
            Assert.That(untitled.Title, Is.EqualTo("Untitled"));
            Assert.That(TabTitles, Is.EqualTo(new[] { "Untitled" }));
            Assert.That(_designer.Text, Is.EqualTo(caption + " - [Untitled]"));

            untitled.Modified = true;

            Assert.That(untitled.DisplayTitle, Is.EqualTo("Untitled*"));
            Assert.That(_designer.Text, Is.EqualTo(caption + " - [Untitled*]"));
            Assert.That(TabTitles, Is.EqualTo(new[] { "Untitled" }), "the tab keeps the report's name");

            DesignerDocument saved = await OpenFileAsync("saved.rdl");

            Assert.That(saved.Tab.ToolTipText, Is.EqualTo(saved.SourceFile.LocalPath));
            Assert.That(_designer.Text, Is.EqualTo(caption + " - [saved.rdl]"), "the caption follows the active report");

            untitled.Modified = false;      // a report that is not the active one does not touch the caption
            Assert.That(_designer.Text, Is.EqualTo(caption + " - [saved.rdl]"));

            saved.Title = "renamed.rdl";    // as Save As does

            Assert.That(TabTitles, Is.EqualTo(new[] { "Untitled", "renamed.rdl" }));
            Assert.That(_designer.Text, Is.EqualTo(caption + " - [renamed.rdl]"));
        }

        [Test]
        public async Task ClosingADocumentWithUnsavedChanges_AsksToSave_AndCancelKeepsItOpen()
        {
            DesignerDocument first = await OpenFileAsync("first.rdl");
            DesignerDocument second = await OpenFileAsync("second.rdl");
            second.Modified = true;

            Answer cancel = AnswerNextMessageBox("Cancel");
            await CloseWhileAsked();

            AssertAsked(cancel);
            Assert.That(_designer.Documents, Is.EqualTo(new[] { first, second }));
            Assert.That(Tabs.TabCount, Is.EqualTo(2));
            Assert.That(_designer.ActiveDocument, Is.SameAs(second));
            Assert.That(second.IsDisposed, Is.False);
        }

        [Test]
        public async Task ClosingADocumentWithUnsavedChanges_AsksToSave_AndNoClosesItUnsaved()
        {
            DesignerDocument first = await OpenFileAsync("first.rdl");
            DesignerDocument second = await OpenFileAsync("second.rdl");
            second.Modified = true;
            string file = second.SourceFile.LocalPath;
            DateTime written = File.GetLastWriteTimeUtc(file);

            Answer no = AnswerNextMessageBox("No");
            await CloseWhileAsked();

            AssertAsked(no);
            Assert.That(_designer.Documents, Is.EqualTo(new[] { first }));
            Assert.That(_designer.ActiveDocument, Is.SameAs(first));
            Assert.That(File.GetLastWriteTimeUtc(file), Is.EqualTo(written), "the report was not saved");
        }

        [Test]
        public async Task ClosingTheWindow_AsksAboutUnsavedChanges_AndCancelLeavesEverythingOpen()
        {
            string state = UseOwnSettingsFolder();
            DesignerDocument first = await OpenFileAsync("first.rdl");
            DesignerDocument second = await OpenFileAsync("second.rdl");
            first.Modified = true;      // not the active report: every open report is asked about
            var closing = new FormClosingEventArgs(CloseReason.UserClosing, false);

            Answer cancel = AnswerNextMessageBox("Cancel");
            Invoke("RdlDesigner_Closing", _designer, closing);
            Assert.That(closing.Cancel, Is.True, "decided before the question is answered");
            HeadlessRenderer.PumpUntil(() => cancel.Given);

            AssertAsked(cancel);
            Assert.That(closing.Cancel, Is.True, "the window stays open");
            Assert.That(_designer.Documents, Is.EqualTo(new[] { first, second }));
            Assert.That(File.Exists(state), Is.False, "nothing is saved for a close that did not happen");
        }

        [TestCase("left", DockStyle.Left)]
        [TestCase("bottom", DockStyle.Bottom)]
        [TestCase("right", DockStyle.Right)]
        public async Task SavedState_PutsThePropertiesPanelWhereItWasLeft(string saved, DockStyle expected)
        {
            string state = UseOwnSettingsFolder();
            File.WriteAllText(state, $@"<designerstate><CurrentFiles /><RecentFiles /><PropertiesLocation>{saved}</PropertiesLocation></designerstate>");

            await (Task)Invoke("GetStartupStateAsync");

            Assert.That(_designer.PropertiesLocation, Is.EqualTo(expected));
            Assert.That(Field<Control>("mainProperties").Dock, Is.EqualTo(expected));
            Assert.That(Field<Control>("mainSP").Dock, Is.EqualTo(expected), "the splitter beside it");
        }

        [Test]
        public async Task ClosingTheWindow_SavesTheOpenFilesOfTheSession_InTabOrder()
        {
            string state = UseOwnSettingsFolder();
            await (Task)Invoke("GetStartupStateAsync");     // as the window does when it loads; there is no saved state yet
            DesignerDocument first = await OpenFileAsync("first.rdl");
            await OpenNewAsync();       // has no file: not part of the session
            DesignerDocument third = await OpenFileAsync("third.rdl");
            _designer.ActivateDocument(first);
            var closing = new FormClosingEventArgs(CloseReason.UserClosing, false);

            Invoke("RdlDesigner_Closing", _designer, closing);

            Assert.That(closing.Cancel, Is.False);
            var saved = new XmlDocument();
            saved.Load(state);
            string[] files = saved.SelectNodes("/designerstate/CurrentFiles/file").Cast<XmlNode>().Select(n => n.InnerText).ToArray();
            Assert.That(files, Is.EqualTo(new[] { first.SourceFile.LocalPath, third.SourceFile.LocalPath }));
        }

        [Test]
        public async Task SavedState_FromAVersionWithTheTabbedInterfaceOption_IsRead_AndTheOptionIsNotWrittenBack()
        {
            string state = UseOwnSettingsFolder();
            File.WriteAllText(state, @"<?xml version='1.0' encoding='UTF-8'?>
<designerstate>
  <CurrentFiles />
  <RecentFiles />
  <EditLines>false</EditLines>
  <ShowTabbedInterface>false</ShowTabbedInterface>
  <RecentFilesMax>7</RecentFilesMax>
  <PropertiesAutoHide>false</PropertiesAutoHide>
</designerstate>");

            await (Task)Invoke("GetStartupStateAsync");

            // what comes before and after the option in the file was read
            Assert.That(_designer.ShowEditLines, Is.False);
            Assert.That(_designer.RecentFilesMax, Is.EqualTo(7));
            Assert.That(_designer.PropertiesAutoHide, Is.False);

            // reports are tabbed whatever the file said
            await OpenNewAsync();
            Assert.That(Tabs.Visible, Is.True);
            Assert.That(Tabs.TabCount, Is.EqualTo(1));

            Invoke("SaveStartupState");

            var saved = new XmlDocument();
            saved.Load(state);
            Assert.That(saved.SelectSingleNode("/designerstate/RecentFilesMax")?.InnerText, Is.EqualTo("7"), "the state was saved");
            Assert.That(saved.SelectSingleNode("//ShowTabbedInterface"), Is.Null);
        }

        [Test]
        public void CascadeAndTile_AreGone_AndTheFileMenuClosesAllReports()
        {
            // what the Window menu still held is under File now, with its keys
            ToolStripMenuItem closeAll = DesignerShell.FileEntry(_designer, DesignerCommandIds.WindowCloseAll);
            Assert.That(closeAll.ShortcutKeyDisplayString, Is.EqualTo("Ctrl+Shift+W"));
            Assert.That(_designer.CommandForKeys(Keys.Control | Keys.Shift | Keys.W)?.Id, Is.EqualTo(DesignerCommandIds.WindowCloseAll));
            Assert.That(DesignerShell.Clickables(_designer).OfType<ToolStripItem>().Select(i => i.Text),
                Has.None.Contains("Cascade").And.None.Contains("Tile"));

            Assert.That(_designer.Commands.Select(c => c.Id).Where(id => id.StartsWith("Window.", StringComparison.Ordinal)),
                Is.EquivalentTo(new[] { DesignerCommandIds.WindowCloseAll, DesignerCommandIds.WindowCloseAllButCurrent }));
            Keys[] layoutKeys = { Keys.Control | Keys.Shift | Keys.J, Keys.Control | Keys.Shift | Keys.K, Keys.Control | Keys.Shift | Keys.L };
            Assert.That(_designer.Commands.Where(c => layoutKeys.Contains(c.ShortcutKeys)).Select(c => c.Id), Is.Empty,
                "commands on the keys Cascade and Tile had");

            // the tabs' own menu still closes the others
            ToolStripMenuItem[] tabMenu = DesignerShell.TabMenu(_designer).ToArray();
            Assert.That(tabMenu.Select(i => _designer.CommandFor(i)?.Id), Is.EqualTo(new[]
            {
                DesignerCommandIds.FileClose, DesignerCommandIds.FileSave, DesignerCommandIds.WindowCloseAllButCurrent,
            }));
        }

        [Test]
        public async Task TheOptionsDialog_HasNoTabbedInterfaceOption()
        {
            UseOwnSettingsFolder();
            await (Task)Invoke("GetStartupStateAsync");     // the dialog shows the settings the window loaded

            using var options = new DialogToolOptions(_designer);
            CheckBox[] checks = AllControls(options).OfType<CheckBox>().ToArray();

            Assert.That(checks.Select(c => c.Name), Does.Contain("cbShowReportWaitDialog"), "the General tab's check boxes were found");
            Assert.That(checks.Where(c => c.Name == "cbTabInterface" || c.Text.Contains("tabbed", StringComparison.OrdinalIgnoreCase)), Is.Empty);
        }
    }
}
