// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System.Linq;

namespace Majorsilence.Reporting.RdlViewer.Tests
{
    /// <summary>Small reports for the tests, without a database.</summary>
    internal static class TestReports
    {
        /// <summary>
        /// A report of so many pages, each saying "page n" (and "Page" once more on the first), with a
        /// document map entry each when asked for.
        /// </summary>
        internal static string Pages(int count, bool labels = false, string parameters = "", string extra = "")
        {
            string items = string.Concat(Enumerable.Range(1, count).Select(n => $@"
    <Rectangle Name=""R{n}""><Top>{(n - 1) * 60}pt</Top><Left>0pt</Left><Width>380pt</Width><Height>50pt</Height>
      {(n > 1 ? "<PageBreakAtStart>true</PageBreakAtStart>" : "")}
      <ReportItems>
        <Textbox Name=""T{n}""><Top>4pt</Top><Left>4pt</Left><Width>300pt</Width><Height>16pt</Height>
          <Value>page {n}</Value>{(labels ? $"<Label>Section {n}</Label>" : "")}</Textbox>
      </ReportItems>
    </Rectangle>"));
            return $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>400pt</Width>{parameters}
  <Body><Height>{count * 60}pt</Height><ReportItems>{items}{extra}
  </ReportItems></Body>
  <PageHeight>300pt</PageHeight><PageWidth>500pt</PageWidth>
</Report>";
        }

        /// <summary>A parameter the user is asked for.</summary>
        internal static string Parameter(string name, string type = "String", string prompt = null, string value = null, bool nullable = false) =>
            $@"<ReportParameter Name=""{name}""><DataType>{type}</DataType>{(nullable ? "<Nullable>true</Nullable>" : "")}<Prompt>{prompt ?? name}</Prompt>{
                (value == null ? "" : $"<DefaultValue><Values><Value>{value}</Value></Values></DefaultValue>")}</ReportParameter>";

        internal static string Parameters(params string[] parameters) => "<ReportParameters>" + string.Concat(parameters) + "</ReportParameters>";

        /// <summary>RDL no viewer can read.</summary>
        internal const string Broken = "<Report xmlns=\"http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition\"><Body>";
    }
}
