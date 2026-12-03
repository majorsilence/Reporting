// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Forms.Automation;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlViewer.Tests
{
    // What the browser app (Majorsilence.Reporting.UI.Browser) needs from the Forms viewer: a report whose
    // rows come from code (SetReport), and toolstrip commands whose dialogs are awaited.
    [TestFixture]
    public class ViewerBrowserHostTests
    {
        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        [TearDown]
        public void ClearAnswers() => FileDialogAnswers.Clear();

        public sealed record Row(string Product, int Units);

        private const string RowsRdl = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"" xmlns:rd=""http://schemas.microsoft.com/SQLServer/reporting/reportdesigner"">
  <Width>6in</Width><PageWidth>8.5in</PageWidth><PageHeight>11in</PageHeight>
  <Body><Height>1in</Height><ReportItems>
    <Table Name=""T1""><DataSetName>Data</DataSetName><Width>4in</Width>
      <TableColumns><TableColumn><Width>2in</Width></TableColumn><TableColumn><Width>2in</Width></TableColumn></TableColumns>
      <Details><TableRows><TableRow><Height>0.25in</Height><TableCells>
        <TableCell><ReportItems><Textbox Name=""C1""><Value>=Fields!Product.Value</Value></Textbox></ReportItems></TableCell>
        <TableCell><ReportItems><Textbox Name=""C2""><Value>=Fields!Units.Value</Value></Textbox></ReportItems></TableCell>
      </TableCells></TableRow></TableRows></Details>
    </Table>
  </ReportItems></Body>
  <DataSources><DataSource Name=""DS1""><ConnectionProperties><DataProvider>Json</DataProvider><ConnectString>file=unused.json</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>DS1</DataSourceName><CommandText>unused</CommandText></Query><Fields>
    <Field Name=""Product""><DataField>Product</DataField><rd:TypeName>System.String</rd:TypeName></Field>
    <Field Name=""Units""><DataField>Units</DataField><rd:TypeName>System.Int32</rd:TypeName></Field>
  </Fields></DataSet></DataSets>
</Report>";

        private static async Task<Report> ReportWithRows(params Row[] rows)
        {
            var parser = new RDLParser(RowsRdl) { SkipDatabaseSchemaValidation = true };
            Report report = await parser.Parse();
            report.DataSets["Data"].SetData(new List<Row>(rows));
            return report;
        }

        [Test]
        public async Task SetReport_ShowsRowsSuppliedFromCode()
        {
            using var viewer = new RdlViewer { ShowWaitDialog = false };
            await viewer.SetReport(await ReportWithRows(new Row("Chai", 120), new Row("Tofu", 200)));
            await viewer.EnsureRendered();

            Assert.That(viewer.PageCount, Is.EqualTo(1));
            foreach (string text in new[] { "Chai", "120", "Tofu", "200" })
                Assert.That(await viewer.Find(text), Is.Not.Null, text);
        }

        [Test]
        public async Task SetSourceRdl_ReplacesASuppliedReport()
        {
            using var viewer = new RdlViewer { ShowWaitDialog = false };
            await viewer.SetReport(await ReportWithRows(new Row("Chai", 120)));
            await viewer.EnsureRendered();

            await viewer.SetSourceRdl(@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>4in</Width><Body><Height>1in</Height><ReportItems>
    <Textbox Name=""T""><Top>0in</Top><Left>0in</Left><Width>3in</Width><Height>0.25in</Height><Value>From RDL</Value></Textbox>
  </ReportItems></Body></Report>");
            await viewer.EnsureRendered();

            Assert.That(await viewer.Find("From RDL"), Is.Not.Null);
            Assert.That(await viewer.Find("Chai"), Is.Null);
        }

        [Test]
        public async Task Toolstrip_Open_AwaitsThePicker_AndLoadsTheReport()
        {
            string file = Path.Combine(Path.GetTempPath(), "open-" + Guid.NewGuid().ToString("N") + ".rdl");
            await File.WriteAllTextAsync(file, @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>4in</Width><Body><Height>1in</Height><ReportItems>
    <Textbox Name=""T""><Top>0in</Top><Left>0in</Left><Width>3in</Width><Height>0.25in</Height><Value>Opened from the toolstrip</Value></Textbox>
  </ReportItems></Body></Report>");

            using var host = new Form();
            var viewer = new RdlViewer { ShowWaitDialog = false, Dock = DockStyle.Fill };
            var toolstrip = new ViewerToolstrip(viewer) { Dock = DockStyle.Top };
            host.Controls.Add(viewer);
            host.Controls.Add(toolstrip);
            host.Show();
            try
            {
                FileDialogAnswers.EnqueueOpen(file);
                toolstrip.Items.OfType<ToolStripButton>().Single(b => b.Text == "Open").PerformClick();

                for (int i = 0; i < 300 && (viewer.SourceFile == null || viewer.PageCount == 0); i++)
                    await Task.Delay(10);

                Assert.That(viewer.SourceFile?.LocalPath, Is.EqualTo(file));
                Assert.That(await viewer.Find("Opened from the toolstrip"), Is.Not.Null);
            }
            finally
            {
                host.Close();
                File.Delete(file);
            }
        }
    }
}
