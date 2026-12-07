// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Data;
using System.Reflection;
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
            // The caller supplies the data, so the parse does not connect: an empty connection
            // string would otherwise leave a warning on the report.
            var report = await new RDLParser(Rdl) { SkipDatabaseSchemaValidation = true }.Parse();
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

        private const string ParamRdl = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>400pt</Width>
  <Body><Height>20pt</Height><ReportItems>
    <Textbox Name=""T""><Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>14pt</Height>
      <Value>=Parameters!P.Value</Value></Textbox>
  </ReportItems></Body>
  <ReportParameters>
    <ReportParameter Name=""P""><DataType>String</DataType><Prompt>P</Prompt>
      <DefaultValue><Values><Value>A</Value></Values></DefaultValue></ReportParameter>
  </ReportParameters>
  <PageHeight>300pt</PageHeight><PageWidth>500pt</PageWidth>
</Report>";

        private static T Field<T>(object o, string name) =>
            (T)o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o);

        private static int SubreportHandlers(Report r)
        {
            var d = (Delegate)typeof(Report).GetField("SubreportDataRetrieval", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(r);
            return d?.GetInvocationList().Length ?? 0;
        }

        private static void LogError(Report r, int severity, string msg)
        {
            var rl = typeof(Report).GetField("rl", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(r);
            rl.GetType().GetMethod("LogError", BindingFlags.NonPublic | BindingFlags.Instance, null,
                new[] { typeof(int), typeof(string) }, null).Invoke(rl, new object[] { severity, msg });
        }

        [Test]
        public async Task ASevereError_OnAGivenReport_ShowsTheErrorReport()
        {
            var report = await ParsedWithData("Lily");
            LogError(report, 8, "severe");
            using var viewer = NewViewer();

            await viewer.SetReport(report);
            await viewer.EnsureRendered();

            Assert.That(Field<bool>(viewer, "_loadFailed"), Is.True);
            Assert.That(Field<object>(viewer, "_errorMsgs"), Is.Not.Null);
            Assert.That(await viewer.Find("Lily"), Is.Null, "the given report is rejected, as parsed RDL would be");
            Assert.That(await viewer.Find("severe"), Is.Not.Null, "the error report lists the given report's error");
        }

        [Test]
        public async Task AWarningFromAnEarlierReport_IsNotKept()
        {
            var first = await ParsedWithData("Lily");
            LogError(first, 2, "warn");
            using var viewer = NewViewer();
            await viewer.SetReport(first);
            await viewer.EnsureRendered();
            Assert.That(Field<object>(viewer, "_errorMsgs"), Is.Not.Null);

            await viewer.SetReport(await ParsedWithData("Daisy"));
            await viewer.EnsureRendered();

            Assert.That(Field<object>(viewer, "_errorMsgs"), Is.Null);
        }

        [Test]
        public async Task ReplacingTheReport_StopsForwardingItsSubreportRequests()
        {
            var first = await ParsedWithData("Lily");
            using var viewer = NewViewer();
            await viewer.SetReport(first);
            await viewer.EnsureRendered();
            Assert.That(SubreportHandlers(first), Is.EqualTo(1));

            await viewer.SetReport(await ParsedWithData("Daisy"));
            await viewer.EnsureRendered();

            Assert.That(SubreportHandlers(first), Is.EqualTo(0));
        }

        [Test]
        public async Task SettingRdl_StopsForwardingTheGivenReportsSubreportRequests()
        {
            var report = await ParsedWithData("Lily");
            using var viewer = NewViewer();
            await viewer.SetReport(report);
            await viewer.EnsureRendered();

            await viewer.SetSourceRdl(Rdl);

            Assert.That(SubreportHandlers(report), Is.EqualTo(0));
        }

        [Test]
        public async Task DisposingTheViewer_StopsForwardingSubreportRequests()
        {
            var report = await ParsedWithData("Lily");
            var viewer = NewViewer();
            await viewer.SetReport(report);
            await viewer.EnsureRendered();

            viewer.Dispose();

            Assert.That(SubreportHandlers(report), Is.EqualTo(0));
        }

        [Test]
        public async Task ParameterControls_StartFromTheValueTheCallerSet()
        {
            var report = await new RDLParser(ParamRdl).Parse();
            foreach (UserReportParameter rp in report.UserReportParameters)
                if (rp.Name == "P")
                    await rp.SetValueAsync("B");
            using var viewer = NewViewer();

            await viewer.SetReport(report);
            await viewer.EnsureRendered();

            Assert.That(ParameterText(viewer), Is.EqualTo("B"));
        }

        private static string ParameterText(RdlViewer viewer)
        {
            var panel = Field<object>(viewer, "_ParameterPanel");
            var controls = (System.Collections.IEnumerable)panel.GetType().GetProperty("Controls").GetValue(panel);
            string text = null;
            foreach (var c in controls)
                if (c.GetType().Name == "TextBox")
                    text = (string)c.GetType().GetProperty("Text").GetValue(c);
            return text;
        }

        private static readonly string MultiParamRdl = ParamRdl.Replace(
            @"<DataType>String</DataType>",
            @"<DataType>String</DataType><MultiValue>true</MultiValue>").Replace(
            @"<Values><Value>A</Value></Values>",
            @"<Values><Value>A</Value><Value>B</Value></Values>");

        [Test]
        public async Task AMultivalueParameterControl_ShowsEveryDefaultValue()
        {
            var report = await new RDLParser(MultiParamRdl).Parse();
            using var viewer = NewViewer();

            await viewer.SetReport(report);
            await viewer.EnsureRendered();

            Assert.That(ParameterText(viewer), Is.EqualTo("A, B"));
        }

        [Test]
        public async Task AMultivalueParameterControl_ShowsEveryValueTheCallerSet()
        {
            var report = await new RDLParser(MultiParamRdl).Parse();
            foreach (UserReportParameter rp in report.UserReportParameters)
                if (rp.Name == "P")
                    await rp.SetValuesAsync(new System.Collections.ArrayList { "C", "D" });
            using var viewer = NewViewer();

            await viewer.SetReport(report);
            await viewer.EnsureRendered();

            Assert.That(ParameterText(viewer), Is.EqualTo("C, D"));
        }

        [Test]
        public void ANullReport_IsRefused()
        {
            using var viewer = NewViewer();
            Assert.ThrowsAsync<System.ArgumentNullException>(() => viewer.SetReport(null));
        }
    }
}
