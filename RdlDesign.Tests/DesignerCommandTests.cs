// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Xml;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlDesign.Commands;
using Majorsilence.Reporting.RdlViewer.Shell;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlDesign.Tests
{
    // The designer's command layer: every button of the ribbon, entry of a menu and button of the
    // document row runs a ShellCommand, and the command says when it can run and whether it is checked.
    [TestFixture]
    [NonParallelizable]     // each test builds a whole designer window
    public class DesignerCommandTests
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

        [SetUp]
        public void SetUp()
        {
            // The window is never shown, so its Load handler does not run: no saved session is
            // reopened and no settings are read.
            _designer = new RdlDesigner("DesignerCommandTests", false);
        }

        [TearDown]
        public void TearDown()
        {
            _designer.Dispose();
        }

        // a field of the window, or of its ribbon shell
        private T Field<T>(string name) where T : class => DesignerShell.Field<T>(_designer, name);

        private ShellCommand Command(string id) => _designer.Commands[id];

        // Opens the test report in the designer, on its Design tab. It becomes the active report,
        // which has the ribbon follow it.
        private async Task<DesignerDocument> OpenReportAsync()
        {
            DesignerDocument document = await _designer.OpenDocumentAsync(null, Rdl, false);
            Assert.That(document, Is.Not.Null, "the report did not open");
            Assert.That(_designer.ActiveDocument, Is.SameAs(document), "the report that was opened is not the active one");
            return document;
        }

        private void ViewChanged()
        {
            typeof(RdlDesigner).GetMethod("DesignTabChanged", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(_designer, new object[] { _designer, EventArgs.Empty });
        }

        private static XmlNode Textbox(DesignerDocument document, string name) =>
            document.ReportDocument.SelectSingleNode($"//*[@Name='{name}']");

        private static void Select(DesignerDocument document, string name) =>
            document.DrawCtl.SetSelection(Textbox(document, name), false);

        private static string FontWeight(DesignerDocument document, string name) =>
            Textbox(document, name).SelectSingleNode("*[local-name()='Style']/*[local-name()='FontWeight']")?.InnerText;

        private static IEnumerable<string> CommandIds() =>
            typeof(DesignerCommandIds)
                .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                .Where(f => f.IsLiteral && f.FieldType == typeof(string) && !f.Name.EndsWith("Prefix", StringComparison.Ordinal))
                .Select(f => (string)f.GetRawConstantValue());

        [Test]
        public void CommandIds_AreUnique_AndEachIsACommand()
        {
            string[] ids = CommandIds().ToArray();

            Assert.That(ids, Is.Not.Empty);
            Assert.That(ids, Is.Unique);
            Assert.That(ids.Where(id => !_designer.Commands.Contains(id)), Is.Empty, "ids with no command");
            Assert.That(_designer.Commands.Select(c => c.Id), Is.EquivalentTo(ids), "commands under an id DesignerCommandIds does not list");
        }

        [Test]
        public void Registry_RefusesASecondCommandWithTheSameId()
        {
            var registry = new ShellCommandRegistry();
            registry.Add(new ShellCommand("Test.Once", () => { }));

            Assert.Throws<ArgumentException>(() => registry.Add(new ShellCommand("Test.Once", () => { })));
            Assert.That(registry.Count, Is.EqualTo(1));
        }

        [Test]
        public void EveryRibbonButtonMenuEntryAndDocumentRowButton_RunsACommand()
        {
            DesignerShell.Invoke(_designer, "BuildCustomItemsInsertMenu");     // as the window does when it loads
            object[] items = DesignerShell.Clickables(_designer).ToArray();

            // The 91 actions the menus had and the 33 buttons of the toolbars are all still here, some
            // of them in two places: 14 entries of the File menu and its 13 exports, the buttons and
            // drop-down entries of the five tabs, 5 buttons of the document row, 3 units of the status
            // bar and the 3 entries of the report tabs' menu.
            Assert.That(items.Length, Is.AtLeast(150), "not all of the ribbon, the menus and the document row were found");
            Assert.That(items.Where(i => _designer.CommandFor(i) == null).Select(Name), Is.Empty,
                "items that run no command");
        }

        private static string Name(object item) => item is ToolStripItem strip ? strip.Name + " '" + strip.Text + "'" : ((Control)item).Name;

        [Test]
        public void CustomReportItems_EachGetAnInsertCommand_HoweverOftenTheyAreRebuilt()
        {
            ToolStripDropDownButton more = Field<ToolStripDropDownButton>("insertMoreDropDown");
            RibbonItemGroup insertTab = Field<RibbonItemGroup>("insertTabGroup");
            int builtInMore = more.DropDownItems.OfType<ToolStripMenuItem>().Count();
            int builtInTab = DesignerShell.GroupItems(insertTab).Count();

            DesignerShell.Invoke(_designer, "BuildCustomItemsInsertMenu");
            DesignerShell.Invoke(_designer, "BuildCustomItemsInsertMenu");     // the designer rebuilds them when its options change

            // under More on the Home tab ...
            ToolStripMenuItem[] entries = more.DropDownItems.OfType<ToolStripMenuItem>().Skip(builtInMore).ToArray();
            string[] custom = entries.Select(i => (string)i.Tag).ToArray();
            Assume.That(custom, Is.Not.Empty, "no custom report items are configured here");
            Assert.That(custom, Is.Unique);
            Assert.That(entries.Select(i => _designer.CommandFor(i)?.Id),
                Is.EqualTo(custom.Select(type => DesignerCommandIds.InsertCustomPrefix + type)));

            // ... and as buttons of the Insert tab
            ToolStripItem[] buttons = DesignerShell.GroupItems(insertTab).Skip(builtInTab).ToArray();
            Assert.That(buttons.Select(i => (string)i.Tag), Is.EqualTo(custom));
            Assert.That(buttons.Select(i => _designer.CommandFor(i)?.Id),
                Is.EqualTo(custom.Select(type => DesignerCommandIds.InsertCustomPrefix + type)));
            Assert.That(buttons.Select(i => i.Text), Is.EqualTo(custom), "a custom item is called what its type is called");
        }

        [Test]
        public void DocumentCommands_CannotRun_WithNoReportOpen()
        {
            string[] ids = CommandIds()
                .Where(id => id.StartsWith(DesignerCommandIds.FileExportPrefix, StringComparison.Ordinal))
                .Concat(new[]
                {
                    DesignerCommandIds.FileSave, DesignerCommandIds.FileSaveAs, DesignerCommandIds.FileClose,
                    DesignerCommandIds.FilePrint,
                })
                .ToArray();

            Assert.That(ids.Length, Is.EqualTo(17), "13 export formats, Save, Save As, Close and Print");
            Assert.That(ids.Where(id => Command(id).CanExecute), Is.Empty, "commands that can run with no report open");

            // and the window shows it: the document row at once, the File menu as it opens
            ViewChanged();
            Assert.That(DesignerShell.RowButton(_designer, DesignerCommandIds.FileSave).Enabled, Is.False);
            DesignerShell.Opening(DesignerShell.Ribbon(_designer).ApplicationButton);
            Assert.That(DesignerShell.FileEntry(_designer, DesignerCommandIds.FileSave).Enabled, Is.False);
            Assert.That(DesignerShell.FileEntry(_designer, DesignerCommandIds.FilePrint).Enabled, Is.False);
            Assert.That(DesignerShell.FileEntry(_designer, DesignerCommandIds.FileExportPdf).Enabled, Is.False);
            Assert.That(Field<ToolStripMenuItem>("exportMenu").Enabled, Is.False, "the Export submenu with nothing to export");
            Assert.That(DesignerShell.FileEntry(_designer, DesignerCommandIds.FileOpen).Enabled, Is.True, "Open needs no report");
        }

        [Test]
        public async Task Save_CanRun_OnceAReportIsOpen()
        {
            await OpenReportAsync();

            Assert.That(Command(DesignerCommandIds.FileSave).CanExecute, Is.True);
            Assert.That(Command(DesignerCommandIds.FileSaveAs).CanExecute, Is.True);
            Assert.That(Command(DesignerCommandIds.FileClose).CanExecute, Is.True);
            Assert.That(DesignerShell.RowButton(_designer, DesignerCommandIds.FileSave).Enabled, Is.True);
            DesignerShell.Opening(DesignerShell.Ribbon(_designer).ApplicationButton);
            Assert.That(DesignerShell.FileEntry(_designer, DesignerCommandIds.FileSave).Enabled, Is.True);

            // printing and exporting work on the rendered report, which the Design tab does not show
            Assert.That(Command(DesignerCommandIds.FilePrint).CanExecute, Is.False);
            Assert.That(Command(DesignerCommandIds.FileExportPdf).CanExecute, Is.False);
            Assert.That(DesignerShell.FileEntry(_designer, DesignerCommandIds.FilePrint).Enabled, Is.False);
        }

        [Test]
        public async Task UndoAndRedo_FollowTheReport()
        {
            ShellCommand undo = Command(DesignerCommandIds.EditUndo);
            ShellCommand redo = Command(DesignerCommandIds.EditRedo);
            Assert.That(undo.CanExecute, Is.False, "undo with no report open");
            Assert.That(redo.CanExecute, Is.False, "redo with no report open");

            DesignerDocument document = await OpenReportAsync();
            Assert.That(undo.CanExecute, Is.False, "undo in a report nothing was done to");
            Assert.That(redo.CanExecute, Is.False, "redo in a report nothing was done to");

            Select(document, "A");
            Command(DesignerCommandIds.FormatBold).Execute();
            Assert.That(undo.CanExecute, Is.True, "undo after a change");
            Assert.That(redo.CanExecute, Is.False, "redo after a change");

            undo.Execute();
            Assert.That(FontWeight(document, "A"), Is.Not.EqualTo("Bold"), "the change was not undone");
            Assert.That(undo.CanExecute, Is.False, "undo after undoing the only change");
            Assert.That(redo.CanExecute, Is.True, "redo after an undo");

            redo.Execute();
            Assert.That(FontWeight(document, "A"), Is.EqualTo("Bold"), "the change was not redone");
            Assert.That(undo.CanExecute, Is.True, "undo after a redo");
            Assert.That(redo.CanExecute, Is.False, "redo after redoing the only undo");
        }

        [Test]
        public async Task Redo_IsForgotten_WhenTheReportChangesAfterAnUndo()
        {
            DesignerDocument document = await OpenReportAsync();
            Select(document, "A");
            Command(DesignerCommandIds.FormatBold).Execute();
            Command(DesignerCommandIds.EditUndo).Execute();

            Select(document, "B");
            Command(DesignerCommandIds.FormatItalic).Execute();

            Assert.That(Command(DesignerCommandIds.EditRedo).CanExecute, Is.False);
            Assert.That(FontWeight(document, "A"), Is.Not.EqualTo("Bold"));
        }

        [Test]
        public async Task Bold_MakesTheSelectedTextboxBold_AndPlainAgain()
        {
            DesignerDocument document = await OpenReportAsync();
            Select(document, "A");
            ShellCommand bold = Command(DesignerCommandIds.FormatBold);
            Assert.That(bold.CanExecute, Is.True);
            Assert.That(bold.IsChecked, Is.False);

            bold.Execute();

            Assert.That(FontWeight(document, "A"), Is.EqualTo("Bold"));
            Assert.That(FontWeight(document, "B"), Is.Not.EqualTo("Bold"), "only the selected textbox changes");
            Assert.That(bold.IsChecked, Is.True);

            bold.Execute();

            Assert.That(FontWeight(document, "A"), Is.EqualTo("Normal"));
            Assert.That(bold.IsChecked, Is.False);
        }

        [Test]
        public async Task BoldButton_RunsTheBoldCommand()
        {
            DesignerDocument document = await OpenReportAsync();
            Select(document, "A");
            var button = (ToolStripButton)DesignerShell.TabItem(_designer, "Home", DesignerCommandIds.FormatBold);
            Assert.That(button.Enabled, Is.True, "the Bold button on the Design tab");

            button.PerformClick();

            Assert.That(FontWeight(document, "A"), Is.EqualTo("Bold"));
            Assert.That(button.Checked, Is.True);

            button.PerformClick();

            Assert.That(FontWeight(document, "A"), Is.EqualTo("Normal"));
            Assert.That(button.Checked, Is.False);
        }

        [Test]
        public async Task InsertCommand_ArmsTheInsertTool_AndChecksItsButtonOnBothTabs()
        {
            DesignerDocument document = await OpenReportAsync();
            var onHome = (ToolStripButton)DesignerShell.TabItem(_designer, "Home", DesignerCommandIds.InsertTextbox);
            var onInsert = (ToolStripButton)DesignerShell.TabItem(_designer, "Insert", DesignerCommandIds.InsertTextbox);

            onHome.PerformClick();

            Assert.That(document.CurrentInsert, Is.EqualTo("Textbox"));
            Assert.That(Command(DesignerCommandIds.InsertTextbox).IsChecked, Is.True);
            Assert.That(onHome.Checked, Is.True);
            Assert.That(onInsert.Checked, Is.True);
            Assert.That(Command(DesignerCommandIds.InsertTable).IsChecked, Is.False);
            Assert.That(DesignerShell.TabItem(_designer, "Insert", DesignerCommandIds.InsertTable).Checked, Is.False);

            onInsert.PerformClick();

            Assert.That(document.CurrentInsert, Is.Null);
            Assert.That(onHome.Checked, Is.False);
            Assert.That(onInsert.Checked, Is.False);
        }

        [Test]
        public async Task InsertCommand_UnderMore_IsCheckedAsTheDropDownOpens()
        {
            await OpenReportAsync();
            ToolStripDropDownButton more = Field<ToolStripDropDownButton>("insertMoreDropDown");
            ToolStripMenuItem matrix = DesignerShell.Entries(more).Single(e => _designer.CommandFor(e)?.Id == DesignerCommandIds.InsertMatrix);

            Command(DesignerCommandIds.InsertMatrix).Execute();
            DesignerShell.Opening(more);

            Assert.That(matrix.Checked, Is.True);
            Assert.That(DesignerShell.TabItem(_designer, "Insert", DesignerCommandIds.InsertMatrix).Checked, Is.True);

            // another report becomes the active one, with nothing armed: the entry is brought up to
            // date the next time the drop-down opens
            await OpenReportAsync();
            DesignerShell.Opening(more);

            Assert.That(matrix.Checked, Is.False);
            Assert.That(DesignerShell.TabItem(_designer, "Insert", DesignerCommandIds.InsertMatrix).Checked, Is.False);
        }

        [Test]
        public async Task DesignerHost_IsFoundFromAControlInsideAReport()
        {
            DesignerDocument document = await OpenReportAsync();

            Assert.That(DesignerHostFinder.HostOf(document.DrawCtl), Is.SameAs(_designer));
            Assert.That(DesignerHostFinder.DocumentOf(document.DrawCtl), Is.SameAs(document));
            Assert.That(_designer.Documents, Is.EqualTo(new[] { document }));
        }

        [Test]
        public void DesignerHost_IsFoundFromTheShellsOwnControls()
        {
            Control properties = Field<Control>("mainProperties");

            Assert.That(DesignerHostFinder.HostOf(properties), Is.SameAs(_designer));
            Assert.That(DesignerHostFinder.DocumentOf(properties), Is.Null);
        }

        [Test]
        public void DesignerHost_IsNotFound_InTheEmbeddableDesigner()
        {
            using var embedded = new RdlUserControl();
            var editor = Embedded<RdlEditPreview>(embedded, "rdlEditPreview1");

            Assert.That(DesignerHostFinder.HostOf(editor.DrawCtl), Is.Null);
            Assert.That(DesignerHostFinder.DocumentOf(editor.DrawCtl), Is.Null);
            Assert.That(DesignerHostFinder.HostOf(null), Is.Null);
        }

        [Test]
        public void EmbeddableDesigner_FillsItsFontSizeAndZoomLists()
        {
            using var embedded = new RdlUserControl();

            Assert.That(Items(embedded, "fontSizeToolStripComboBox1"), Is.EqualTo(StaticLists.FontSizeList));
            Assert.That(Items(embedded, "zoomToolStripComboBox1"), Is.EqualTo(StaticLists.ZoomList));
            Assert.That(Items(embedded, "fontToolStripComboBox1"),
                Is.EqualTo(Majorsilence.Forms.Drawing.FontFamily.Families.Select(f => f.Name).ToArray()));
        }

        [Test]
        public void EmbeddableDesigner_EditTextbox_ChangesTheSelectedTextboxsValue()
        {
            using var embedded = new RdlUserControl();
            embedded.SourceRdl = Rdl;
            var editor = Embedded<RdlEditPreview>(embedded, "rdlEditPreview1");
            XmlNode textbox = editor.ReportDocument.SelectSingleNode("//*[@Name='A']");
            editor.DrawCtl.SetSelection(textbox, false);
            DesignerShell.Invoke(embedded, "SelectionChanged");    // as the design surface reports a click
            var edit = Embedded<TextBox>(embedded, "ctlEditTextbox");
            Assert.That(edit.Enabled, Is.True, "a textbox selected alone: its value is in the expression box");

            // leaving the expression box gives its text to the selected textbox
            edit.Text = "=Today()";
            Raise(embedded, "ExpressionBoxValidated", EventArgs.Empty);

            Assert.That(editor.DrawCtl.GetElementValue(textbox, "Value", ""), Is.EqualTo("=Today()"));
            Assert.That(embedded.Modified, Is.True);

            // Escape puts back what the selected textbox holds
            edit.Text = "mistyped";
            var escape = new KeyEventArgs(Keys.Escape);
            Raise(embedded, "ExpressionBoxKeyDown", escape);

            Assert.That(edit.Text, Is.EqualTo("=Today()"));
            Assert.That(escape.Handled, Is.True);
        }

        // a field of the control, or of its ribbon shell
        private static T Embedded<T>(RdlUserControl embedded, string field) where T : class =>
            DesignerShell.Field<T>(embedded, field);

        private static void Raise(RdlUserControl embedded, string handler, EventArgs e) =>
            DesignerShell.Invoke(embedded, handler, embedded, e);

        private static string[] Items(RdlUserControl embedded, string comboBox) =>
            Embedded<ToolStripComboBox>(embedded, comboBox).Items.Cast<object>().Select(i => i.ToString()).ToArray();
    }
}
