// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using Majorsilence.Reporting.Rdl;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// Asks the report engine whether it can read an expression, by having it parse a copy of the report
    /// with the expression in a text box where the edited item is. The engine's own parser answers, so
    /// what it accepts here it accepts when the report runs.
    /// </summary>
    /// <remarks>
    /// The copy's data sets have no query and its data sources are gone: parsing a report asks the
    /// database for the columns of each query, which must not happen while someone types.
    /// </remarks>
    internal static class ExpressionCheck
    {
        private const string Probe = "zzExpressionCheck";

        /// <summary>What the engine made of an expression.</summary>
        internal enum Result
        {
            /// <summary>There is nothing to check (not an expression), or the engine could not say.</summary>
            Unknown,
            /// <summary>The engine can read it.</summary>
            Valid,
            /// <summary>The engine cannot read it.</summary>
            Invalid,
        }

        /// <summary>
        /// Checks an expression of <paramref name="node"/> (a report item, or part of one, of a data set or
        /// of the report). The copy of the report is made before this returns; the rest runs off the UI thread.
        /// </summary>
        internal static Task<(Result Result, string Message)> CheckAsync(XmlDocument report, XmlNode node, string dataSet, string expression)
        {
            if (report?.DocumentElement == null || !ExpressionPlaceholder.IsExpression(expression) || expression.Trim().Length < 2)
                return Task.FromResult((Result.Unknown, (string)null));

            XmlDocument copy = WithProbe(report, node, dataSet, expression);
            return Task.Run(() => ParseAsync(copy));
        }

        private static async Task<(Result, string)> ParseAsync(XmlDocument report)
        {
            try
            {
                var parser = new RDLParser(report.OuterXml) { SkipDatabaseSchemaValidation = true };
                Report parsed = await parser.Parse().ConfigureAwait(false);
                string start = Probe + " expression";
                bool found = false;
                foreach (object item in parsed.ErrorItems ?? Array.Empty<object>())
                {
                    string error = item?.ToString() ?? "";
                    int at = error.IndexOf(start, StringComparison.Ordinal);
                    if (at < 0)
                        continue;
                    found = true;
                    // "<item> expression '<source>' failed to parse: <reason>"
                    // or "<item> expression: Field ... is not in the dataset..."
                    const string reason = "failed to parse: ";
                    int from = error.LastIndexOf(reason, StringComparison.Ordinal);
                    if (from < 0 && error.StartsWith(start + ": ", StringComparison.Ordinal))
                        from = error.IndexOf(": ", start.Length, StringComparison.Ordinal);
                    return (Result.Invalid, from < 0 ? error.Substring(at) : error.Substring(from + (error.StartsWith(start + ": ", StringComparison.Ordinal) ? 2 : reason.Length)).Trim());
                }
                return (found ? Result.Invalid : Result.Valid, null);
            }
            catch (Exception)
            {
                // the rest of the report cannot be parsed: that says nothing about the expression
                return (Result.Unknown, null);
            }
        }

        private static XmlDocument WithProbe(XmlDocument report, XmlNode node, string dataSet, string expression)
        {
            var copy = (XmlDocument)report.CloneNode(true);
            XmlNode here = Same(copy, report, node);
            XmlElement root = copy.DocumentElement;

            Remove(Child(root, "DataSources"));
            foreach (XmlNode set in Child(root, "DataSets")?.ChildNodes.Cast<XmlNode>().Where(n => n.Name == "DataSet").ToArray() ?? Array.Empty<XmlNode>())
            {
                foreach (string part in new[] { "Query", "Rows", "fyi:Rows", "Filters" })
                {
                    if (here == null || !Within(here, Child(set, part)))
                        Remove(Child(set, part));
                    else
                    {
                        here = set;
                        Remove(Child(set, part));
                    }
                }
                XmlNode shared = set.AppendChild(copy.CreateElement("SharedDataSet"));
                // the name of a reference is looked at without its prefix, and so is this
                shared.AppendChild(copy.CreateElement("SharedDataSetReference")).InnerText = "none";
            }

            XmlElement probe = copy.CreateElement("Textbox");
            probe.SetAttribute("Name", Probe);
            probe.AppendChild(copy.CreateElement("Value")).InnerText = expression;

            // where the expression belongs: in place of the item that has it, so that the groups and the
            // data around it are the ones it will have
            XmlNode item = here;
            while (item != null && item.ParentNode?.Name != "ReportItems")
                item = item.ParentNode is XmlElement ? item.ParentNode : null;
            if (item != null && item == here && !IsDataRegion(item))
            {
                item.ParentNode.ReplaceChild(probe, item);
            }
            else if (!string.IsNullOrEmpty(dataSet))
            {
                XmlElement list = copy.CreateElement("List");
                list.AppendChild(copy.CreateElement("DataSetName")).InnerText = dataSet;
                list.AppendChild(copy.CreateElement("ReportItems")).AppendChild(probe);
                ItemsOf(Child(root, "Body") ?? root.AppendChild(copy.CreateElement("Body"))).AppendChild(list);
            }
            else
            {
                XmlNode section = here;
                while (section != null && section.Name != "PageHeader" && section.Name != "PageFooter" && section.Name != "Body")
                    section = section.ParentNode;
                ItemsOf(section ?? Child(root, "Body") ?? root.AppendChild(copy.CreateElement("Body"))).AppendChild(probe);
            }

            // what would be read from elsewhere, which is not needed to read an expression
            foreach (XmlNode outside in copy.SelectNodes("//*[local-name()='Subreport' or local-name()='CustomReportItem']").Cast<XmlNode>().ToArray())
                Remove(outside);
            return copy;
        }

        private static bool IsDataRegion(XmlNode item) => item.Name is "List" or "Table" or "Matrix" or "Chart" or "Tablix" or "fyi:Grid" or "Grid" or "Rectangle";

        private static XmlNode ItemsOf(XmlNode section) => Child(section, "ReportItems") ?? section.AppendChild(section.OwnerDocument.CreateElement("ReportItems"));

        private static XmlNode Child(XmlNode parent, string name) =>
            parent?.ChildNodes.Cast<XmlNode>().FirstOrDefault(n => n.NodeType == XmlNodeType.Element && n.Name == name);

        private static void Remove(XmlNode node) => node?.ParentNode?.RemoveChild(node);

        private static bool Within(XmlNode node, XmlNode ancestor)
        {
            for (XmlNode n = node; n != null && ancestor != null; n = n.ParentNode)
            {
                if (n == ancestor)
                    return true;
            }
            return false;
        }

        // The node of the copy at the place a node has in the original; null for one that is not in it.
        private static XmlNode Same(XmlDocument copy, XmlDocument original, XmlNode node)
        {
            var path = new Stack<int>();
            XmlNode at = node;
            for (; at != null && at != original; at = at.ParentNode)
            {
                if (at.ParentNode == null)
                    return null;
                int index = 0;
                for (XmlNode before = at.PreviousSibling; before != null; before = before.PreviousSibling)
                    index++;
                path.Push(index);
            }
            if (at == null)
                return null;
            XmlNode found = copy;
            foreach (int index in path)
                found = found.ChildNodes[index];
            return found;
        }
    }
}
