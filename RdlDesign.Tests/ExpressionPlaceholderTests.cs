// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using Majorsilence.Reporting.Rdl.Utility;
using Majorsilence.Reporting.RdlViewer;
using NUnit.Framework;
using Bitmap = Majorsilence.Forms.Drawing.Bitmap;
using Graphics = Majorsilence.Forms.Drawing.Graphics;
using Ids = Majorsilence.Reporting.RdlDesign.Commands.DesignerCommandIds;

namespace Majorsilence.Reporting.RdlDesign.Tests
{
    // The [Field] placeholders the design surface draws in place of expressions, and the View tab's
    // Show Expressions that turns them off. The report itself never changes by either.
    [TestFixture]
    [NonParallelizable]     // the settings folder is process-wide
    public class ExpressionPlaceholderTests
    {
        private IDisposable _uiThread;
        private string _settingsFolder;

        [SetUp]
        public void SetUp()
        {
            HeadlessRenderer.Use();
            _uiThread = HeadlessRenderer.UseSynchronizationContext();
            _settingsFolder = "ExpressionPlaceholderTests" + Guid.NewGuid().ToString("N");
            ReportingBranding.Current.SettingsFolderName = _settingsFolder;
        }

        [TearDown]
        public void TearDown()
        {
            _uiThread.Dispose();
            ReportingBranding.Current = new ReportingBranding();
            Paths.ApplicationFolderName = "MajorsilenceReporting";
            foreach (var folder in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData })
            {
                string dir = Path.Combine(Environment.GetFolderPath(folder), _settingsFolder);
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
        }

        // The spacing and the unusual quoting are there to be kept: a report read and written again would lose them.
        private static string Rdl(string value) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>4in</Width>
  <PageWidth>5in</PageWidth>
  <PageHeight>6in</PageHeight>
  <Body>
    <Height>2in</Height>
    <ReportItems>
      <Textbox   Name=""A""><Top>0.25in</Top><Left>0.25in</Left><Width>3in</Width><Height>0.25in</Height><Value>{value}</Value></Textbox>
    </ReportItems>
  </Body>
</Report>";

        // ── The rules ────────────────────────────────────────────────────────────

        [TestCase("=Fields!Name.Value", "[Name]")]
        [TestCase("=fields!Name.VALUE", "[Name]")]
        [TestCase("=  Fields ! Name . Value \r\n", "[Name]")]
        [TestCase("=Fields!Name", "[Name]")]
        [TestCase("={Name}", "[Name]")]
        [TestCase("=Fields!Prix_2é.Value", "[Prix_2é]")]
        [TestCase("=Sum(Fields!Sales.Value)", "[Sum(Sales)]")]
        [TestCase("= SUM ( Fields!Sales.Value ) ", "[Sum(Sales)]")]
        [TestCase("=countdistinct(Fields!Sales.Value)", "[CountDistinct(Sales)]")]
        [TestCase("=StDevP({Sales})", "[StDevP(Sales)]")]
        [TestCase("=Parameters!P.Value", "[@P]")]
        [TestCase("=parameters!P", "[@P]")]
        [TestCase("={?P}", "[@P]")]
        [TestCase("=Globals!PageNumber", "[&PageNumber]")]
        [TestCase("={@PageNumber}", "[&PageNumber]")]
        [TestCase(" =Fields!Name.Value", "[Name]")]     // to the engine too: white space may come first
        [TestCase("\r\n\t\t=Sum(Fields!Sales.Value)\r\n\t", "[Sum(Sales)]")]
        public void ASimpleReference_IsDrawnByItsName(string value, string drawn) =>
            Assert.That(ExpressionPlaceholder.For(value), Is.EqualTo(drawn));

        [TestCase("=")]
        [TestCase("=1")]
        [TestCase("=Fields!A.Value + Fields!B.Value")]
        [TestCase("=Fields!A.IsMissing")]
        [TestCase("=Fields!A.Value.ToString()")]
        [TestCase("=-Fields!A.Value")]
        [TestCase("=Sum(Fields!A.Value, \"Group\")")]
        [TestCase("=Sum(Fields!A.Value * 2)")]
        [TestCase("=Sum(Fields!A.Value) / 2")]
        [TestCase("=CountRows()")]
        [TestCase("=UCase(Fields!A.Value)")]
        [TestCase("=Parameters!P.Label")]
        [TestCase("=\"Page \" & Globals!PageNumber")]
        [TestCase("=User!UserID")]
        [TestCase("=ReportItems!A.Value")]
        [TestCase("\n\t=Fields!A.Value + 1")]
        public void AnythingMore_IsDrawnAsExpr(string value) =>
            Assert.That(ExpressionPlaceholder.For(value), Is.EqualTo("«Expr»"));

        [TestCase("")]
        [TestCase(null)]
        [TestCase("Total")]
        [TestCase("[Name]")]
        [TestCase("Fields!Name.Value")]
        [TestCase("  spaces  kept ")]
        public void ALiteral_IsDrawnAsItIs(string value) =>
            Assert.That(ExpressionPlaceholder.For(value), Is.EqualTo(value));

        // ── The drawing ──────────────────────────────────────────────────────────

        private static async Task<string> Drawing(string value, bool showExpressions = false)
        {
            var report = new XmlDocument();
            report.LoadXml(Rdl(value.Replace("&", "&amp;")));
            using var draw = new DesignXmlDraw { Width = 500, Height = 300, ReportDocument = report, ShowExpressions = showExpressions };
            using var picture = new Bitmap(500, 300);
            using (Graphics g = Graphics.FromImage(picture))
                await draw.Draw(g, 0, 0, new System.Drawing.Rectangle(0, 0, 500, 300));
            using var bytes = new MemoryStream();
            picture.Save(bytes, Majorsilence.Forms.Drawing.Imaging.ImageFormat.Png);
            return Convert.ToBase64String(bytes.ToArray());
        }

        [TestCase("=Fields!Name.Value", "[Name]")]
        [TestCase("=Sum(Fields!Sales.Value)", "[Sum(Sales)]")]
        [TestCase("=Globals!PageNumber", "[&PageNumber]")]
        [TestCase("=Fields!A.Value + 1", "«Expr»")]
        public async Task TheSurface_DrawsThePlaceholder_UnlessExpressionsAreShown(string value, string drawn)
        {
            // a literal of the same text is the measure of what was drawn
            string placeholder = await Drawing(value);
            Assert.That(placeholder == await Drawing(drawn), Is.True, "the placeholder is what is drawn");
            Assert.That(placeholder == await Drawing(value, showExpressions: true), Is.False, "the expression in full is something else");
            Assert.That(await Drawing(drawn, showExpressions: true) == placeholder, Is.True, "a literal is the same either way");
        }

        // ── Show Expressions ─────────────────────────────────────────────────────

        private static void Wait(Task task)
        {
            HeadlessRenderer.PumpUntil(() => task.IsCompleted);
            task.GetAwaiter().GetResult();
        }

        private static DesignerDocument Open(RdlDesigner designer, string rdl)
        {
            Task<DesignerDocument> open = designer.OpenDocumentAsync(null, rdl, false);
            Wait(open);
            return open.Result;
        }

        [Test]
        public void ShowExpressions_OfTheWindow_AppliesToEveryReport_AndChangesNone()
        {
            const string value = "=Fields!Name.Value";
            using var designer = new RdlDesigner("ExpressionPlaceholderTests", false);
            DesignerDocument first = Open(designer, Rdl(value));
            ToolStripItem button = DesignerShell.TabItem(designer, "View", Ids.ViewShowExpressions);
            string before = first.SourceRdl, xml = first.ReportDocument.OuterXml;
            Assert.That(before, Does.Contain(value));
            Assert.That(button.Enabled, Is.True);
            Assert.That(button.Checked, Is.False, "off until it is chosen");
            Assert.That(first.DrawCtl.ShowExpressions, Is.False);

            first.DrawCtl.SetSelection(first.ReportDocument.SelectSingleNode("//*[@Name='A']"), false);
            DesignerShell.Invoke(designer, "SelectionChanged", designer, EventArgs.Empty);
            TextBox fx = DesignerShell.Field<TextBox>(designer, "ctlEditTextbox");
            HeadlessRenderer.PumpUntil(() => fx.Text == value);
            Assert.That(fx.Text, Is.EqualTo(value), "the fx box edits the expression, not its placeholder");

            button.PerformClick();

            Assert.That(button.Checked, Is.True);
            Assert.That(first.DrawCtl.ShowExpressions, Is.True);
            Assert.That(fx.Text, Is.EqualTo(value));
            Assert.That(Open(designer, Rdl(value)).DrawCtl.ShowExpressions, Is.True, "a report opened later is drawn as the others are");

            button.PerformClick();

            Assert.That(button.Checked, Is.False);
            Assert.That(designer.Documents.Select(d => d.DrawCtl.ShowExpressions), Is.All.False);
            Assert.That(first.SourceRdl, Is.EqualTo(before), "the report, byte for byte");
            Assert.That(first.ReportDocument.OuterXml, Is.EqualTo(xml));
            Assert.That(first.Modified, Is.False);
            Assert.That(first.RdlEditor.CanUndo, Is.False, "nothing to undo");
        }

        [Test]
        public void ShowExpressions_OfTheWindow_IsKeptInItsStateFile()
        {
            using (var designer = new RdlDesigner("ExpressionPlaceholderTests", false))
            {
                Wait((Task)DesignerShell.Invoke(designer, "GetStartupStateAsync"));
                Open(designer, Rdl("a"));
                DesignerShell.TabItem(designer, "View", Ids.ViewShowExpressions).PerformClick();
                DesignerShell.Invoke(designer, "SaveStartupState");
            }

            using var next = new RdlDesigner("ExpressionPlaceholderTests", false);
            Assert.That(DesignerShell.Chrome(next).ShowExpressions, Is.False);
            Wait((Task)DesignerShell.Invoke(next, "GetStartupStateAsync"));
            Assert.That(DesignerShell.Chrome(next).ShowExpressions, Is.True);
            Assert.That(Open(next, Rdl("a")).DrawCtl.ShowExpressions, Is.True);
        }

        [Test]
        public void ShowExpressions_OfTheControl_IsItsOwn_AndIsNotSaved()
        {
            using var host = new Form { Width = 1000, Height = 700 };
            var control = new RdlUserControl { Dock = DockStyle.Fill };
            host.Controls.Add(control);
            control.SourceRdl = Rdl("=Fields!Name.Value");
            string before = control.SourceRdl;
            RdlEditPreview editor = DesignerShell.Field<RdlEditPreview>(control, "rdlEditPreview1");
            ToolStripItem button = DesignerShell.TabItem(control, "View", Ids.ViewShowExpressions);
            Assert.That(button.Checked, Is.False);

            button.PerformClick();

            Assert.That(button.Checked, Is.True);
            Assert.That(editor.DrawCtl.ShowExpressions, Is.True);
            Assert.That(control.SourceRdl, Is.EqualTo(before));
            Assert.That(control.Modified, Is.False);

            using var other = new RdlUserControl();
            Assert.That(DesignerShell.Chrome(other).ShowExpressions, Is.False);
            Assert.That(File.Exists(Path.Combine(Paths.MajorsilenceRoamingFolder(), "designerstate.xml")), Is.False);
        }
    }
}
