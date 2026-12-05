// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System.Data;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlViewer.Tests
{
    // SetReport: the viewer shows a report the caller parsed and gave data itself, built once
    // from it, rather than parsing its own copy and loading it without the data first.
    [TestFixture]
    public class ViewerSetReportTests
    {
        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private const string Rdl = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>400pt</Width>
  <Body><Height>100pt</Height><ReportItems>
    <List Name=""Rows""><DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>300pt</Width><Height>14pt</Height>
      <ReportItems>
        <Textbox Name=""Name""><Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>14pt</Height>
          <Value>=Fields!ContactName.Value</Value></Textbox>
      </ReportItems>
    </List>
  </ReportItems></Body>
  <DataSources>
    <DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString></ConnectString></ConnectionProperties></DataSource>
  </DataSources>
  <DataSets>
    <DataSet Name=""Data"">
      <Query><DataSourceName>DS1</DataSourceName><CommandText>SELECT ContactName FROM Customers</CommandText></Query>
      <Fields><Field Name=""ContactName""><DataField>ContactName</DataField><TypeName>String</TypeName></Field></Fields>
    </DataSet>
  </DataSets>
  <PageHeight>300pt</PageHeight><PageWidth>500pt</PageWidth>
</Report>";

        private static async Task<Report> ParsedWithData(params string[] names)
        {
            var report = await new RDLParser(Rdl).Parse();
            var table = new DataTable();
            table.Columns.Add("ContactName", typeof(string));
            foreach (var name in names)
                table.Rows.Add(name);
            await report.DataSets["Data"].SetData(table);
            return report;
        }

        private static RdlViewer NewViewer() => new RdlViewer { ShowWaitDialog = false, Width = 800, Height = 400 };

        [Test]
        public async Task AReportGivenWithItsData_IsShown_AsGiven()
        {
            var report = await ParsedWithData("Lily", "Daisy");
            using var viewer = NewViewer();

            await viewer.SetReport(report);
            await viewer.EnsureRendered();

            Assert.That(await viewer.Report(), Is.SameAs(report), "the viewer runs the caller's report, not a copy");
            Assert.That(viewer.PageCount, Is.EqualTo(1));
            Assert.That(await viewer.Find("Lily"), Is.Not.Null);
            Assert.That(await viewer.Find("Daisy"), Is.Not.Null);
        }

        [Test]
        public async Task Rebuild_KeepsTheData()
        {
            using var viewer = NewViewer();
            await viewer.SetReport(await ParsedWithData("Lily"));
            await viewer.EnsureRendered();

            await viewer.Rebuild();

            Assert.That(await viewer.Find("Lily"), Is.Not.Null);
        }

        [Test]
        public async Task SettingRdl_ReplacesTheGivenReport()
        {
            var report = await ParsedWithData("Lily");
            using var viewer = NewViewer();
            await viewer.SetReport(report);
            await viewer.EnsureRendered();

            await viewer.SetSourceRdl(Rdl);
            await viewer.EnsureRendered();

            Assert.That(await viewer.Report(), Is.Not.SameAs(report));
            Assert.That(await viewer.Find("Lily"), Is.Null, "the RDL's own report has no data pushed to it");
        }

        [Test]
        public void ANullReport_IsRefused()
        {
            using var viewer = NewViewer();
            Assert.ThrowsAsync<System.ArgumentNullException>(() => viewer.SetReport(null));
        }
    }
}
