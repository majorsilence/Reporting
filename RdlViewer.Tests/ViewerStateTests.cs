// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RdlViewer.Shell;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlViewer.Tests
{
    // What the viewer shows where the pages go when there are none: that nothing is open, that the report
    // wants parameters, that it failed, that it is running, that it was stopped.
    [TestFixture]
    public class ViewerStateTests
    {
        private ViewerHost _host;
        private RdlViewer Viewer => _host.Viewer;

        [OneTimeSetUp]
        public void Init()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            SlowData.Register();
        }

        [SetUp]
        public void Open() => _host = new ViewerHost();

        [TearDown]
        public void Close() => _host.Dispose();

        private string[] Buttons => Viewer.StatePanel.Buttons.Select(b => b.Text).ToArray();

        private void Press(string text) => _host.Click(Viewer.StatePanel.Buttons.Single(b => b.Text == text));

        [Test]
        public void WithNoReport_ItSaysSo_AndOffersToOpenOne()
        {
            Assert.That(Viewer.State, Is.EqualTo(ViewerState.Empty));
            Assert.That(Viewer.StatePanel.Visible, Is.True);
            Assert.That(Viewer.StatePanel.Title, Is.EqualTo("No report open"));
            Assert.That(Buttons, Is.EqualTo(new[] { "Open report" }));
            Assert.That(Viewer.PageCount, Is.Zero);

            string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".rdl");
            File.WriteAllText(file, TestReports.Pages(2));
            HeadlessRenderer.OpenFileResponse = _ => new[] { file };
            try
            {
                Press("Open report");
                _host.Until(() => Viewer.PageCount == 2);

                Assert.That(Viewer.State, Is.EqualTo(ViewerState.Report));
                Assert.That(Viewer.StatePanel.Visible, Is.False);
                Assert.That(Viewer.SourceFile.LocalPath, Is.EqualTo(new Uri(file).LocalPath));
            }
            finally
            {
                HeadlessRenderer.OpenFileResponse = null;
                File.Delete(file);
            }
        }

        [Test]
        public void WithoutAToolbar_TheEmptyViewer_OffersNothingItCannotDo()
        {
            using var bare = new ViewerHost(toolbar: false);

            Assert.That(bare.Viewer.State, Is.EqualTo(ViewerState.Empty));
            Assert.That(bare.Viewer.StatePanel.Buttons, Is.Empty);
        }

        [Test]
        public void ARdlThatCannotBeRead_IsShownAsAnError_WithWhy_AndDetailsToCopy()
        {
            _host.Open(TestReports.Broken);

            Assert.That(Viewer.State, Is.EqualTo(ViewerState.Error));
            Assert.That(Viewer.StatePanel.Visible, Is.True);
            Assert.That(Viewer.StatePanel.Message, Does.Contain("Unexpected end of file"));
            Assert.That(Viewer.StatePanel.Message, Does.Not.Contain("   at "), "the stack trace is for Copy details");
            Assert.That(Buttons, Is.EqualTo(new[] { "Try again", "Copy details" }));

            Press("Copy details");
            Assert.That(Clipboard.GetText(), Does.Contain("Unexpected end of file"));
        }

        [Test]
        public void AReportWhoseDataCannotBeRead_SaysWhy_NotTheWarningsBeforeIt()
        {
            string fields = string.Concat(Enumerable.Range(1, 6).Select(i =>
                $"<Field Name=\"F{i}\"><DataField>F{i}</DataField><rd:TypeName xmlns:rd=\"urn:rd\">Some.Unknown.Type</rd:TypeName></Field>"));
            string rdl = TestReports.Pages(1, parameters: "<DataSources><DataSource Name=\"DS\"><ConnectionProperties>"
                + "<DataProvider>Json</DataProvider><ConnectString>file=no-such-file.json</ConnectString></ConnectionProperties></DataSource></DataSources>"
                + "<DataSets><DataSet Name=\"Data\"><Query><DataSourceName>DS</DataSourceName><CommandText>columns=F1</CommandText></Query>"
                + $"<Fields>{fields}</Fields></DataSet></DataSets>",
                extra: "<Textbox Name=\"First\"><Value>=First(Fields!F1.Value, \"Data\")</Value></Textbox>");

            _host.Open(rdl);

            Assert.That(Viewer.State, Is.EqualTo(ViewerState.Error));
            Assert.That(Viewer.Messages, Has.Some.Contains("Some.Unknown.Type"), "there are warnings, more than fit");
            Assert.That(Viewer.StatePanel.Message, Does.Contain("no-such-file.json"));
            Assert.That(Viewer.StatePanel.Message, Does.Not.Contain("Some.Unknown.Type"));
            Assert.That(Viewer.StatePanel.Message, Does.Not.Contain("   at "));
        }

        [Test]
        public void AFileThatIsNotThere_ThrowsToTheCaller_AndIsShown_AndTryAgainFindsItOnceItIs()
        {
            string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".rdl");

            Assert.That(() => _host.Run(Viewer.SetSourceFile(new Uri(file))), Throws.InstanceOf<IOException>());
            Assert.That(Viewer.State, Is.EqualTo(ViewerState.Error));
            _host.Paint();

            File.WriteAllText(file, TestReports.Pages(1));
            try
            {
                Press("Try again");
                _host.Until(() => Viewer.PageCount == 1);
                Assert.That(Viewer.State, Is.EqualTo(ViewerState.Report));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Test]
        public void AnErrorThenAGoodReport_LeavesNoTraceOfTheError()
        {
            _host.Open(TestReports.Broken);
            _host.Open(TestReports.Pages(1));

            Assert.That(Viewer.State, Is.EqualTo(ViewerState.Report));
            Assert.That(Viewer.Messages, Is.Empty);
            Assert.That(Viewer.StatePanel.Visible, Is.False);
        }

        // ── Parameters ───────────────────────────────────────────────────────────

        private static string NeedsRegion => TestReports.Pages(2, parameters: TestReports.Parameters(
            TestReports.Parameter("Year", "Integer", value: "2026"), TestReports.Parameter("Region", prompt: "Which region")));

        private ScrollableControl ParameterPanel => _host.Control<ScrollableControl>("_ParameterPanel");

        private List<Control> Fields() => ParameterPanel.Controls.OfType<TextBox>().Cast<Control>().ToList();

        private string[] FieldErrors() => ParameterPanel.Controls.OfType<Label>()
            .Where(l => l.Visible && l.ForeColor.ToArgb() == ErrorColor()).Select(l => l.Text).ToArray();

        private int ErrorColor()
        {
            using (ChromePalette.Enter(Viewer))
                return ChromeColors.Error.ToArgb();
        }

        private ChromeButton RunButton => _host.Control<ChromeButton>("_RunButton");

        [Test]
        public void AParameterWithoutAValue_IsAskedForBeforeTheReportRuns()
        {
            _host.Open(NeedsRegion);

            Assert.That(Viewer.State, Is.EqualTo(ViewerState.ParametersRequired));
            Assert.That(Viewer.PageCount, Is.Zero, "not run");
            Assert.That(Fields().Select(f => f.Text), Is.EqualTo(new[] { "2026", "" }), "the default is there to be changed");

            _host.Click(RunButton);
            _host.Until(() => FieldErrors().Length > 0);
            Assert.That(FieldErrors().Single(), Does.Contain("Which region"), "said under the field, not in a dialog");
            Assert.That(Viewer.State, Is.EqualTo(ViewerState.ParametersRequired));

            Fields()[1].Text = "East";
            _host.Click(RunButton);
            _host.Until(() => Viewer.PageCount == 2);
            Assert.That(Viewer.State, Is.EqualTo(ViewerState.Report));
            Assert.That(FieldErrors(), Is.Empty);
            Assert.That(RunButton.Visible, Is.True, "in the bar over the pages now");
        }

        [Test]
        public void AValueThatIsNotOfTheParametersType_IsSaidUnderIt_AndTheReportIsNotRun()
        {
            _host.Open(TestReports.Pages(2, parameters: TestReports.Parameters(TestReports.Parameter("Year", "Integer", value: "2026"))));
            Assert.That(Viewer.State, Is.EqualTo(ViewerState.Report), "every value is known: it runs");

            Fields()[0].Text = "soon";
            bool ran = true;
            Task run = Viewer.RunWithParameters().ContinueWith(t => ran = t.Result, TaskScheduler.FromCurrentSynchronizationContext());
            _host.Run(run);

            Assert.That(ran, Is.False);
            Assert.That(FieldErrors().Single(), Does.Contain("soon"));
        }

        [Test]
        public void AParameterTheHostGave_IsNotAskedFor()
        {
            Viewer.SetReportParametersAmpersandSeparated("Region=East");
            _host.Open(NeedsRegion);

            Assert.That(Viewer.State, Is.EqualTo(ViewerState.Report));
            Assert.That(Viewer.PageCount, Is.EqualTo(2));
        }

        [Test]
        public void WithTheParametersHidden_NothingIsAsked_AsBefore()
        {
            Viewer.ShowParameterPanel = false;
            _host.Open(NeedsRegion);

            Assert.That(Viewer.State, Is.EqualTo(ViewerState.Report));
        }

        [Test]
        public void SavingAReportThatWaitsForParameters_RunsItAsItIs()
        {
            _host.Open(NeedsRegion);
            string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pdf");
            try
            {
                _host.Run(Viewer.SaveAs(file, OutputPresentationType.PDF));
                Assert.That(new FileInfo(file).Length, Is.GreaterThan(0));
            }
            finally
            {
                File.Delete(file);
            }
        }

        // ── Running ──────────────────────────────────────────────────────────────

        [Test]
        public void ARunThatTakesAWhile_ShowsProgress_AndHidesItWhenDone()
        {
            Task load;
            using (SlowData.Hold())
            {
                load = Viewer.SetSourceRdl(SlowData.Rdl());
                _host.Until(() => Viewer.State == ViewerState.Running);

                Assert.That(Viewer.StatePanel.Visible, Is.True);
                Assert.That(Viewer.StatePanel.Title, Is.EqualTo("Running report"));
                Assert.That(Buttons, Is.EqualTo(new[] { "Cancel" }));
                _host.Until(() => Viewer.StatePanel.Message.Contains("data", StringComparison.OrdinalIgnoreCase));
                Assert.That(_host.Item("Viewer.Print").Enabled, Is.False, "nothing to print yet");
            }
            _host.Run(load);

            Assert.That(Viewer.State, Is.EqualTo(ViewerState.Report));
            Assert.That(Viewer.StatePanel.Visible, Is.False);
            Assert.That(Viewer.PageCount, Is.EqualTo(1));
        }

        [Test]
        public void Cancel_GivesTheViewerBackAtOnce_AndTheAbandonedRunChangesNothingLater()
        {
            IDisposable held = SlowData.Hold();
            try
            {
                Task load = Viewer.SetSourceRdl(SlowData.Rdl());
                _host.Until(() => Viewer.State == ViewerState.Running && SlowData.Queries > 0);

                Press("Cancel");
                _host.Run(load);        // while its query is still going on

                Assert.That(Viewer.State, Is.EqualTo(ViewerState.Stopped));
                Assert.That(Viewer.PageCount, Is.Zero);
                Assert.That(Buttons, Is.EqualTo(new[] { "Run again" }));

                // another report can be shown meanwhile
                _host.Open(TestReports.Pages(3));
                Assert.That(Viewer.PageCount, Is.EqualTo(3));
            }
            finally
            {
                held.Dispose();
            }

            _host.Until(() => true);
            System.Threading.Thread.Sleep(200);     // time for the abandoned run to finish
            _host.Paint();
            Assert.That(Viewer.PageCount, Is.EqualTo(3), "the abandoned run's page must not replace the report shown");
            Assert.That(Viewer.State, Is.EqualTo(ViewerState.Report));
        }

        [Test]
        public void AfterCancel_RunAgain_RunsTheReport()
        {
            using (SlowData.Hold())
            {
                Task load = Viewer.SetSourceRdl(SlowData.Rdl());
                _host.Until(() => Viewer.State == ViewerState.Running);
                Press("Cancel");
                _host.Run(load);
                _host.Paint();
                _host.Paint();
                Assert.That(Viewer.State, Is.EqualTo(ViewerState.Stopped), "painting does not start it again");
            }

            Press("Run again");
            _host.Until(() => Viewer.PageCount == 1);
            Assert.That(Viewer.State, Is.EqualTo(ViewerState.Report));
        }

        [Test]
        public void CancellingARerun_ThenRunningAgain_WaitsForTheReportToBeFree()
        {
            string rdl = SlowData.Rdl(TestReports.Parameters(TestReports.Parameter("Year", "Integer", value: "2026")));
            _host.Open(rdl);
            Assert.That(Viewer.PageCount, Is.EqualTo(1));

            Task again;
            using (SlowData.Hold())
            {
                Task rebuild = Viewer.Rebuild();
                _host.Until(() => Viewer.State == ViewerState.Running);
                Press("Cancel");
                _host.Run(rebuild);
                Assert.That(Viewer.State, Is.EqualTo(ViewerState.Stopped));

                again = Viewer.RunWithParameters();
            }
            _host.Run(again);
            Assert.That(Viewer.State, Is.EqualTo(ViewerState.Report));
            Assert.That(Viewer.PageCount, Is.EqualTo(1));
        }

        [Test]
        public void CancellingTheRunASaveWaitsFor_SaysSoToTheCaller_AndWritesNoFile()
        {
            string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pdf");
            using (SlowData.Hold())
            {
                Viewer.SourceRdlNoLoad = SlowData.Rdl();
                Task save = Viewer.SaveAs(file, OutputPresentationType.PDF);
                _host.Until(() => Viewer.State == ViewerState.Running);
                Press("Cancel");

                Assert.That(() => _host.Run(save), Throws.InstanceOf<OperationCanceledException>());
            }
            Assert.That(File.Exists(file), Is.False);
        }

        [Test]
        public void ClosingTheWindowDuringARun_IsSafe()
        {
            using (SlowData.Hold())
            {
                using var other = new ViewerHost();
                Task load = other.Viewer.SetSourceRdl(SlowData.Rdl());
                other.Until(() => other.Viewer.State == ViewerState.Running);
                other.Viewer.Dispose();
                other.Run(load);
            }
        }

        [Test]
        public void ShowWaitDialog_StillShowsTheDialog_InPlaceOfTheProgress()
        {
            Assert.That(Viewer.ShowWaitDialog, Is.False, "the default: progress in the viewer");
            Viewer.ShowWaitDialog = true;

            Task load;
            using (SlowData.Hold())
            {
                load = Viewer.SetSourceRdl(SlowData.Rdl());
                _host.Until(WaitDialogShown);
                System.Threading.Thread.Sleep(250);     // longer than the progress waits
                _host.Until(() => true);
                Assert.That(Viewer.State, Is.Not.EqualTo(ViewerState.Running));
            }
            _host.Run(load);

            Assert.That(WaitDialogShown(), Is.False);
            Assert.That(Viewer.PageCount, Is.EqualTo(1));
        }

        private static bool WaitDialogShown() => Application.OpenForms.Cast<Form>().Any(f => f.GetType().Name == "WaitForm" && f.Visible);

        [Test]
        public void ShowProgressOff_ShowsNeither()
        {
            Viewer.ShowProgress = false;
            Task load;
            using (SlowData.Hold())
            {
                load = Viewer.SetSourceRdl(SlowData.Rdl());
                int queries = SlowData.Queries;
                System.Threading.Thread.Sleep(300);
                _host.Until(() => SlowData.Queries >= queries);
                Assert.That(Viewer.State, Is.Not.EqualTo(ViewerState.Running));
                Assert.That(WaitDialogShown(), Is.False);
            }
            _host.Run(load);
            Assert.That(Viewer.PageCount, Is.EqualTo(1));
        }
    }
}
