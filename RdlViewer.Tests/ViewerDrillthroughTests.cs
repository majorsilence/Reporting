// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System.IO;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlViewer.Tests
{
    // A click on an item with a Drillthrough action opens the report it names, in the same folder,
    // with the parameters it passes. The host hears of it first and can open the report itself.
    [TestFixture]
    public class ViewerDrillthroughTests
    {
        private string _dir;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        [SetUp]
        public void CreateFolder() =>
            _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "drill-" + System.Guid.NewGuid().ToString("N"))).FullName;

        [TearDown]
        public void DeleteFolder() => Directory.Delete(_dir, true);

        private static string Rdl(string parameters, string textbox) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>400pt</Width>{parameters}
  <Body><Height>300pt</Height><ReportItems>
    <Textbox Name=""Line""><Top>10pt</Top><Left>10pt</Left><Height>250pt</Height><Width>380pt</Width>{textbox}</Textbox>
  </ReportItems></Body>
  <PageHeight>800pt</PageHeight><PageWidth>500pt</PageWidth>
</Report>";

        private async Task<string> WriteReports(string reportName)
        {
            string summary = Path.Combine(_dir, "summary.rdl");
            await File.WriteAllTextAsync(summary, Rdl("",
                $@"<Value>Summary</Value><Action><Drillthrough><ReportName>{reportName}</ReportName><Parameters><Parameter Name=""Who""><Value>=""Tom &amp; Jo""</Value></Parameter></Parameters></Drillthrough></Action>"));
            string detail = Path.Combine(_dir, "sub", "detail.rdl");
            Directory.CreateDirectory(Path.GetDirectoryName(detail));
            await File.WriteAllTextAsync(detail, Rdl(
                @"<ReportParameters><ReportParameter Name=""Who""><DataType>String</DataType><Prompt>Who</Prompt></ReportParameter></ReportParameters>",
                @"<Value>=""Orders of "" &amp; Parameters!Who.Value</Value>"));
            return summary;
        }

        private async Task<RdlViewer> OpenSummary(string reportName)
        {
            string summary = await WriteReports(reportName);
            var viewer = new RdlViewer { ShowWaitDialog = false };
            await viewer.SetSourceFile(new System.Uri(summary));
            await viewer.EnsureRendered();
            return viewer;
        }

        [TestCase("sub/detail")]
        [TestCase("/sub/detail")]
        public async Task TheLink_OpensTheReportWithItsParameters(string reportName)
        {
            using var viewer = await OpenSummary(reportName);
            PageItem item = await viewer.Find("Summary");
            Assert.That(item.DrillthroughLink, Is.EqualTo(reportName + ".rdl?Who=Tom%20%26%20Jo"));

            await viewer.OpenDrillthrough(item.DrillthroughLink);
            await viewer.EnsureRendered();

            Assert.That(await viewer.Find("Orders of Tom & Jo"), Is.Not.Null);
        }

        [Test]
        public async Task AHostThatHasTheReports_IsAskedForTheOne()
        {
            using var viewer = await OpenSummary("sub/detail");
            string asked = null;
            viewer.ShowDrillthrough = (name, parameters) => { asked = name + " " + parameters["who"]; return Task.CompletedTask; };

            await viewer.OpenDrillthrough("sub/detail.rdl?Who=Tom%20%26%20Jo");

            Assert.That(asked, Is.EqualTo("sub/detail Tom & Jo"));
            Assert.That(await viewer.Find("Summary"), Is.Not.Null);
        }

        [Test]
        public async Task AMissingReport_LeavesTheOneShown()
        {
            using var viewer = await OpenSummary("nothere");
            Assert.ThrowsAsync<FileNotFoundException>(() => viewer.OpenDrillthrough("nothere.rdl?Who=x"));
            Assert.That(await viewer.Find("Summary"), Is.Not.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AClick_TellsTheHost_AndOpensTheReportUnlessItCancels(bool cancel)
        {
            string summary = WriteReports("sub/detail").GetAwaiter().GetResult();
            using var host = new ViewerHost();
            host.Viewer.ShowWaitDialog = false;
            string link = null;
            host.Viewer.Hyperlink += (_, e) => { link = e.Hyperlink; e.Cancel = cancel; };
            host.Run(host.Viewer.SetSourceFile(new System.Uri(summary)));
            host.Paint();

            Control pages = host.Viewer.Controls.Cast<Control>().Single(c => c is PageDrawing);
            host.Click(pages, new System.Drawing.Point(pages.Width / 2, 150));
            host.Paint();

            Assert.That(link, Is.EqualTo("sub/detail.rdl?Who=Tom%20%26%20Jo"));
            if (!cancel)
                host.Until(() => host.Viewer.SourceFile.LocalPath.EndsWith("detail.rdl"));
            Assert.That(Path.GetFileName(host.Viewer.SourceFile.LocalPath), Is.EqualTo(cancel ? "summary.rdl" : "detail.rdl"));
        }
    }
}
