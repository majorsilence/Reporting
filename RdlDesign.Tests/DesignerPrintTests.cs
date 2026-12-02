// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Majorsilence.Forms;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlDesign.Tests
{
    // The designer's Print button shows Majorsilence.Forms' print dialog and prints the report as it is
    // being edited. The dialog is driven through its controls, printing to a PDF file so no printer is
    // needed.
    [TestFixture]
    public class DesignerPrintTests
    {
        private static string Report(string text) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>4in</Width>
  <PageWidth>8.5in</PageWidth>
  <PageHeight>11in</PageHeight>
  <Body>
    <Height>1in</Height>
    <ReportItems>
      <Textbox Name=""Greeting""><Top>0in</Top><Left>0in</Left><Width>3in</Width><Height>0.25in</Height><Value>{text}</Value></Textbox>
    </ReportItems>
  </Body>
</Report>";

        private static IEnumerable<Control> AllControls(Form form) => form.Controls.Cast<Control>().SelectMany(Self);

        private static IEnumerable<Control> Self(Control c) =>
            new[] { c }.Concat(c.Controls.Cast<Control>().SelectMany(Self));

        private static async Task<PrintDialog> OpenPrintDialog()
        {
            for (int i = 0; i < 200; i++)
            {
                PrintDialog dlg = Application.OpenForms.OfType<PrintDialog>().FirstOrDefault(f => f.Visible);
                if (dlg != null)
                    return dlg;
                await Task.Delay(10);
            }
            throw new AssertionException("the print dialog was not shown");
        }

        private static T Find<T>(Form dlg, string text = null) where T : Control =>
            AllControls(dlg).OfType<T>().First(c => text == null || c.Text == text);

        private static int PdfPageCount(string file) =>
            Regex.Matches(Encoding.Latin1.GetString(File.ReadAllBytes(file)), @"/Type\s*/Page\b(?!s)").Count;

        [Test]
        public async Task Print_ShowsThePrintDialog_AndPrintsTheReport()
        {
            string file = Path.Combine(Path.GetTempPath(), "designer-print-" + Guid.NewGuid().ToString("N") + ".pdf");
            try
            {
                using var designer = new RdlUserControl();
                designer.SourceRdl = Report("Printed from the designer");

                Task<bool> printing = designer.PrintWithDialog();
                PrintDialog dlg = await OpenPrintDialog();

                Find<CheckBox>(dlg, "Print to file (PDF)").Checked = true;
                AllControls(dlg).OfType<TextBox>().First(t => t.Enabled).Text = file;
                Find<Button>(dlg, "Print").PerformClick();

                Assert.That(await printing, Is.True, "printed");
                Assert.That(File.Exists(file), Is.True, "the job was written to the chosen file");
                Assert.That(PdfPageCount(file), Is.EqualTo(1));
            }
            finally
            {
                if (File.Exists(file))
                    File.Delete(file);
            }
        }

        [Test]
        public async Task Print_Cancelled_PrintsNothing()
        {
            using var designer = new RdlUserControl();
            designer.SourceRdl = Report("Not printed");

            Task<bool> printing = designer.PrintWithDialog();
            PrintDialog dlg = await OpenPrintDialog();
            Find<Button>(dlg, "Cancel").PerformClick();

            Assert.That(await printing, Is.False);
        }
    }
}
