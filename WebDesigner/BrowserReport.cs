using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Majorsilence.Reporting.Data;

namespace Majorsilence.Reporting.WebDesigner;

/// <summary>
/// A report as the viewer in a browser gets it: without queries and data sources. Each data set asks the server for its
/// rows by name instead, giving it the values of the report parameters its query uses.
/// </summary>
internal static class BrowserReport
{
    // Parameters!Region.Value, Parameters("Region").Value, Parameters.Item("Region").Value
    private static readonly Regex UsedParameter = new("""\bParameters\s*(?:!\s*(\w+)|(?:\.\s*Item\s*)?\(\s*"([^"]+)"\s*\))""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <exception cref="XmlException">It is not a report.</exception>
    internal static XDocument Parse(string rdl)
    {
        XDocument document = XDocument.Parse(rdl);
        return document.Root?.Name.LocalName == "Report" ? document : throw new XmlException("The root element is not <Report>.");
    }

    /// <summary>The report for the browser, and the names of the subreports in it.</summary>
    internal static (string Rdl, List<string> Subreports) ForBrowser(string rdl, string name)
    {
        XDocument document = Parse(rdl);
        XElement report = document.Root!;
        XNamespace ns = report.Name.Namespace;
        document.DescendantNodes().OfType<XComment>().Remove();      // they can have an old query in them

        const string source = "Server";
        var sources = Sources(document);
        var parameters = Children(report, "ReportParameters").SelectMany(p => p.Elements())
            .Select(p => (string?)p.Attribute("Name")).OfType<string>().ToList();

        foreach (XElement dataSet in Children(report, "DataSets").SelectMany(d => d.Elements()))
        {
            if (Children(dataSet, "Query").FirstOrDefault() is not { } query)
                continue;
            sources.TryGetValue(SourceOf(query), out XElement? itsSource);
            var used = Used(query.Value + " " + itsSource?.Value, parameters).Select(p =>
                new XElement(ns + "QueryParameter", new XAttribute("Name", "@" + p), new XElement(ns + "Value", $"=Parameters!{p}.Value"))).ToList();
            query.ReplaceWith(new XElement(ns + "Query",
                new XElement(ns + "DataSourceName", source),
                new XElement(ns + "CommandText", (string?)dataSet.Attribute("Name") ?? ""),
                used.Count > 0 ? new XElement(ns + "QueryParameters", used) : null));
        }

        // What a designer keeps for itself can repeat the query, wherever it is.
        document.Descendants().Where(e => e.Name.LocalName is "DesignerState" or "DataSourceID").Remove();
        Children(report, "DataSources").Remove();
        report.Add(new XElement(ns + "DataSources", new XElement(ns + "DataSource", new XAttribute("Name", source),
            new XElement(ns + "ConnectionProperties",
                new XElement(ns + "DataProvider", "Remote"),
                new XElement(ns + "ConnectString", RemoteConnection.ReportPrefix + name)))));

        var subreports = document.Descendants().Where(e => e.Name.LocalName == "Subreport")
            .SelectMany(e => Children(e, "ReportName")).Select(e => e.Value.Trim()).Where(n => n.Length > 0).Distinct().ToList();
        return (document.ToString(SaveOptions.DisableFormatting), subreports);
    }

    /// <summary>The report's code when it can run in a browser: one that uses assemblies of the server cannot.</summary>
    internal static string? CodeOf(string rdl)
    {
        XElement report = Parse(rdl).Root!;
        return Children(report, "CodeModules").Any(m => m.HasElements) ? null
            : Children(report, "Code").Select(c => c.Value).FirstOrDefault(c => c.Trim().Length > 0);
    }

    /// <summary>
    /// What the server needs of a report to run its queries: all but what it looks like. Connections it only names, as
    /// those made in the browser's designer do, are the server's own here.
    /// </summary>
    internal static string ForQueries(string rdl, ReportQueryOptions? connections)
    {
        XDocument document = Parse(rdl);
        foreach (XElement source in Sources(document).Values)
        {
            if (NamedConnection(source) is not { } name || connections?.Connections.GetValueOrDefault(name) is not { } connection)
                continue;
            XElement properties = Children(source, "ConnectionProperties").First();
            Children(properties, "DataProvider").First().Value = connection.DataProvider;
            Children(properties, "ConnectString").First().Value = connection.ConnectionString;
        }
        document.Descendants().Where(e => e.Name.LocalName == "ReportItems" && e.Parent!.Name.LocalName is "Body" or "PageHeader" or "PageFooter").Remove();
        return document.ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>The name of the connection a data set uses, when the report has no more than a name.</summary>
    internal static string? ConnectionOf(string rdl, string dataSet)
    {
        XDocument document = Parse(rdl);
        XElement? query = Children(document.Root!, "DataSets").SelectMany(d => d.Elements())
            .Where(d => (string?)d.Attribute("Name") == dataSet).SelectMany(d => Children(d, "Query")).FirstOrDefault();
        return query != null && Sources(document).TryGetValue(SourceOf(query), out XElement? source) ? NamedConnection(source) : null;
    }

    private static string? NamedConnection(XElement source)
    {
        XElement? properties = Children(source, "ConnectionProperties").FirstOrDefault();
        if (properties == null || Children(properties, "DataProvider").FirstOrDefault()?.Value.Trim() != "Remote")
            return null;
        using var connection = new RemoteConnection(Children(properties, "ConnectString").FirstOrDefault()?.Value.Trim() ?? "", (_, _) => throw new NotSupportedException());
        try { return connection.Name; }
        catch (ArgumentException) { return null; }
    }

    private static Dictionary<string, XElement> Sources(XDocument document) => Children(document.Root!, "DataSources").SelectMany(s => s.Elements())
        .GroupBy(s => (string?)s.Attribute("Name") ?? "").ToDictionary(g => g.Key, g => g.First());

    private static string SourceOf(XElement query) => Children(query, "DataSourceName").FirstOrDefault()?.Value ?? "";

    // Only those a query uses: the values to choose for a parameter can come from a query themselves, which must not wait for them.
    private static IEnumerable<string> Used(string expressions, List<string> parameters)
    {
        if (Regex.IsMatch(expressions, @"\bCode\s*\."))
            return parameters;          // which ones the report's code reads is not known
        var used = UsedParameter.Matches(expressions).Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return parameters.Where(used.Contains);
    }

    private static IEnumerable<XElement> Children(XElement parent, string name) => parent.Elements().Where(e => e.Name.LocalName == name);
}
