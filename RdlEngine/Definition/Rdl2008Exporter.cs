using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;

namespace Majorsilence.Reporting.Rdl
{
    /// <summary>
    /// Prepares a report the designer edited as RDL 2005 for saving into a 2008+ document.
    /// </summary>
    /// <remarks>
    /// The inverse of <see cref="Rdl2008Normalizer"/>. The designer's insert commands only know
    /// the 2005 vocabulary, so a List added to an RDLC (2008/2010/2016 namespace) report is
    /// written as a &lt;List&gt; element, which those schemas do not define -- Visual Studio and
    /// ReportViewer reject the file. A List is exactly a one-cell Tablix, so it is rewritten as
    /// one. A Table maps onto a Tablix whose row hierarchy carries its header, groups, details and
    /// footer. A Matrix maps onto a Tablix with nested group members on each axis.
    /// </remarks>
    public static class Rdl2008Exporter
    {
        private static readonly string[] ModernNamespaces =
        {
            "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition",
            "http://schemas.microsoft.com/sqlserver/reporting/2010/01/reportdefinition",
            "http://schemas.microsoft.com/sqlserver/reporting/2016/01/reportdefinition",
        };

        /// <summary>
        /// Rewrites a 2008+ document into the 2005 shape the designer edits (Tablix to Table,
        /// Matrix or List, rich text to a single Value, and so on), keeping its namespace so that
        /// <see cref="ConvertToTablix"/> restores the original vocabulary on save. A 2005
        /// document is left alone.
        /// </summary>
        /// <returns>True when the document was rewritten.</returns>
        public static bool NormalizeForEditing (XmlDocument doc)
        {
            if (doc == null || !Rdl2008Normalizer.NeedsNormalizing (doc))
                return false;

            // Unsupported report items (Map, Sparkline, ...) stay in the tree untouched so that
            // saving writes them back; replacing them with placeholders is for rendering only.
            Rdl2008Normalizer.Normalize (doc, null, forEditing: true);
            return true;
        }

        /// <summary>True when the document is 2008+ and contains a List that needs rewriting.</summary>
        public static bool NeedsConversion (XmlDocument doc)
        {
            var root = doc?.DocumentElement;
            if (root == null || Array.IndexOf (ModernNamespaces, root.NamespaceURI) < 0)
                return false;

            var lists = new List<XmlElement> ();
            Collect (root, lists);
            return lists.Count > 0 || Textboxes2005 (root).Count > 0 || Styles2005 (root).Count > 0 || NeedsSections (root) || FixQuirks (root, apply: false) > 0 || Charts2005 (root).Count > 0;
        }

        // XML Schema booleans are lower case; 2005 files often hold "True"/"False".
        private static readonly HashSet<string> BooleanElements = new HashSet<string> {
            "AllowBlank", "CanGrow", "CanShrink", "ConsumeContainerWhitespace", "DeferVariableEvaluation",
            "FixedColumnHeaders", "FixedData", "FixedRowHeaders", "Hidden", "HideIfNoRows", "IntegratedSecurity",
            "KeepTogether", "MergeTransactions", "MultiValue", "Nullable", "OmitBorderOnPageBreak",
            "PrintOnFirstPage", "PrintOnLastPage", "RepeatColumnHeaders", "RepeatOnNewPage", "RepeatRowHeaders",
            "Scalar", "Transaction",
        };

        private const string EngineNamespace = "http://www.fyireporting.com/schemas";

        // The engine's own extension elements sit in the default namespace in its 2005 files. Schemas
        // only allow foreign elements in another namespace, so they move to the engine's fyi one,
        // which the engine reads under the same names.
        private static bool IsEngineExtension (string name, string parent)
            => (name == "Rows" && parent == "DataSet")
               || (name == "PageBreakCondition" && (parent == "Grouping" || parent == "Table" || parent == "Matrix" || parent == "List" || parent == "Chart"))
               || (name == "Source" && parent == "CustomReportItem");

        // A report item's or group's document-map label is Label in 2005 and DocumentMapLabel in
        // 2008+. Label elsewhere (a parameter value's, a chart member's) keeps its name.
        private static readonly HashSet<string> DocumentMapLabelOwners = new HashSet<string> {
            "Textbox", "Rectangle", "Image", "Line", "Subreport", "Chart", "CustomReportItem",
            "List", "Table", "Matrix", "Tablix", "Grouping", "Group",
        };

        private const string DesignerNamespace = "http://schemas.microsoft.com/SQLServer/reporting/reportdesigner";

        /// <summary>
        /// Small spelling differences between 2005 and 2008+: NoRows, Action, boolean case,
        /// DataElementStyle values, column settings that moved from Body to Page, and Field's
        /// TypeName (a designer extension in 2008). Counts the fixes, and applies them when asked.
        /// </summary>
        private static int FixQuirks (XmlElement root, bool apply)
        {
            var ns = root.NamespaceURI;
            var count = 0;
            var doc = root.OwnerDocument;
            var all = new List<XmlElement> ();
            void Gather (XmlElement e)
            {
                foreach (XmlNode n in e.ChildNodes) {
                    if (n is XmlElement c) {
                        all.Add (c);
                        Gather (c);
                    }
                }
            }
            Gather (root);

            foreach (var e in all) {
                if (e.NamespaceURI != ns)
                    continue;
                var parentName = (e.ParentNode as XmlElement)?.LocalName;

                if (e.LocalName == "NoRows") {
                    count++;
                    if (apply) {
                        var renamed = El (doc, ns, "NoRowsMessage", e.InnerText);
                        e.ParentNode.ReplaceChild (renamed, e);
                    }
                } else if (e.LocalName == "Action" && parentName != "Actions" && parentName != "ActionInfo") {
                    count++;
                    if (apply) {
                        var info = El (doc, ns, "ActionInfo");
                        var actions = El (doc, ns, "Actions");
                        info.AppendChild (actions);
                        e.ParentNode.ReplaceChild (info, e);
                        actions.AppendChild (e);
                    }
                } else if (BooleanElements.Contains (e.LocalName) && (e.InnerText == "True" || e.InnerText == "False")) {
                    count++;
                    if (apply)
                        e.InnerText = e.InnerText.ToLowerInvariant ();
                } else if (e.LocalName == "DataElementStyle" && (e.InnerText == "AttributeNormal" || e.InnerText == "ElementNormal")) {
                    count++;
                    if (apply)
                        e.InnerText = e.InnerText == "AttributeNormal" ? "Attribute" : "Element";
                } else if (IsEngineExtension (e.LocalName, parentName)) {
                    count++;
                    if (apply) {
                        var moved = doc.CreateElement ("fyi", e.LocalName, EngineNamespace);
                        while (e.FirstChild != null)
                            moved.AppendChild (e.FirstChild);
                        e.ParentNode.ReplaceChild (moved, e);
                    }
                } else if (e.LocalName == "Label" && DocumentMapLabelOwners.Contains (parentName)) {
                    count++;
                    if (apply) {
                        var renamed = doc.CreateElement ("DocumentMapLabel", ns);
                        while (e.FirstChild != null)
                            renamed.AppendChild (e.FirstChild);
                        e.ParentNode.ReplaceChild (renamed, e);
                    }
                } else if (e.LocalName == "TypeName" && parentName == "Field") {
                    count++;
                    if (apply) {
                        var ext = doc.CreateElement ("rd", "TypeName", DesignerNamespace);
                        ext.InnerText = e.InnerText;
                        e.ParentNode.ReplaceChild (ext, e);
                    }
                } else if ((e.LocalName == "Columns" || e.LocalName == "ColumnSpacing") && parentName == "Body") {
                    count++;
                    if (apply) {
                        e.ParentNode.RemoveChild (e);
                        root.AppendChild (e);   // picked up into Page by the layout step
                    }
                } else if (e.LocalName == "Width" && parentName == "Body") {
                    count++;
                    if (apply) {
                        e.ParentNode.RemoveChild (e);
                        if (Child (root, "Width") == null && Child (Child (root, "ReportSections"), "ReportSection") == null)
                            root.AppendChild (e);
                    }
                }
            }

            return count;
        }

        private static List<XmlElement> Charts2005 (XmlElement root)
        {
            var found = new List<XmlElement> ();
            void Walk (XmlElement element)
            {
                foreach (XmlNode node in element.ChildNodes) {
                    if (node is not XmlElement child)
                        continue;
                    if (child.LocalName == "Chart" && child.NamespaceURI == root.NamespaceURI && Rdl2008ChartConverter.Is2005Chart (child)
                        && !Rdl2008ChartConverter.Is2008Chart (child))
                        found.Add (child);
                    Walk (child);
                }
            }
            Walk (root);
            return found;
        }

        private static bool Is2008 (XmlElement root)
            => root.NamespaceURI.EndsWith ("/2008/01/reportdefinition", StringComparison.Ordinal);

        // 2008 moves the page setup into Page; 2010 and later also move Body and Width into
        // ReportSections/ReportSection.
        private static bool NeedsSections (XmlElement root)
        {
            foreach (XmlNode node in root.ChildNodes) {
                if (node is XmlElement e && e.NamespaceURI == root.NamespaceURI && PageElements.Contains (e.LocalName))
                    return true;
            }

            return !Is2008 (root) && Child (root, "Body") != null;
        }

        // 2005 groups border properties by property (BorderColor/BorderStyle/BorderWidth, each with
        // Default/Left/Right/Top/Bottom); 2008 groups them by edge (Border/LeftBorder/..., each with
        // Color/Style/Width). The normalizer transposes one way, this the other.
        private static readonly string[] BorderProperties = { "Color", "Style", "Width" };
        private static readonly string[][] BorderEdgeNames = {
            new[] { "Default", "Border" }, new[] { "Left", "LeftBorder" }, new[] { "Right", "RightBorder" },
            new[] { "Top", "TopBorder" }, new[] { "Bottom", "BottomBorder" },
        };

        private static List<XmlElement> Styles2005 (XmlElement root)
        {
            var found = new List<XmlElement> ();
            void Walk (XmlElement element)
            {
                foreach (XmlNode node in element.ChildNodes) {
                    if (node is not XmlElement child)
                        continue;
                    if (child.LocalName == "Style" && child.NamespaceURI == root.NamespaceURI
                        && (Child (child, "BorderColor") != null || Child (child, "BorderStyle") != null || Child (child, "BorderWidth") != null))
                        found.Add (child);
                    Walk (child);
                }
            }
            Walk (root);
            return found;
        }

        // List, Table, Matrix and Grouping convert their own PageBreakAtStart/PageBreakAtEnd while
        // being rebuilt (BuildTablix, BuildTablixFromTable, BuildTablixFromMatrix, BuildGroup); every
        // other 2005 element (Rectangle, Textbox, Image, Subreport, ...) keeps the pair untouched
        // unless this converts it, so the 2008 schema -- which only knows PageBreak/BreakLocation --
        // rejects the file.
        private static readonly HashSet<string> OwnsPageBreakConversion = new HashSet<string> { "List", "Table", "Matrix", "Grouping" };

        private static void ConvertPageBreaks (XmlElement root)
        {
            var ns = root.NamespaceURI;
            void Walk (XmlElement element)
            {
                foreach (var child in element.ChildNodes.OfType<XmlElement> ().ToList ()) {
                    if (child.NamespaceURI == ns && !OwnsPageBreakConversion.Contains (child.LocalName))
                        ConvertPageBreak (child);
                    Walk (child);
                }
            }
            Walk (root);
        }

        // The 2008 PageBreak for a 2005 element's PageBreakAtStart/PageBreakAtEnd. Import keeps the
        // original element beside the flags when it says more than where the break goes (Disabled,
        // ResetPageNumber, Between); it is the base, with the location taken from the flags, which
        // the designer may have changed. Null when there is no break and nothing kept.
        private static XmlElement MergedPageBreak (XmlDocument doc, string ns, XmlElement kept, bool atStart, bool atEnd)
        {
            string location = atStart && atEnd ? "StartAndEnd" : atStart ? "Start" : atEnd ? "End" : "None";
            if (kept == null) {
                if (location == "None")
                    return null;
                var created = El (doc, ns, "PageBreak");
                created.AppendChild (El (doc, ns, "BreakLocation", location));
                return created;
            }

            var merged = (XmlElement) doc.ImportNode (kept, true);
            var current = Child (merged, "BreakLocation");
            if (location == "End" && string.Equals (current?.InnerText?.Trim (), "Between", StringComparison.Ordinal))
                location = "Between";       // imported as a break at the end
            if (current == null)
                merged.PrependChild (El (doc, ns, "BreakLocation", location));
            else
                current.InnerText = location;
            return merged;
        }

        private static bool IsTrue (string value) => string.Equals (value, "true", StringComparison.OrdinalIgnoreCase);

        private static void ConvertPageBreak (XmlElement element)
        {
            var atStart = Child (element, "PageBreakAtStart");
            var atEnd = Child (element, "PageBreakAtEnd");
            if (atStart == null && atEnd == null)
                return;

            var isStart = atStart != null && IsTrue (atStart.InnerText);
            var isEnd = atEnd != null && IsTrue (atEnd.InnerText);
            if (atStart != null)
                element.RemoveChild (atStart);
            if (atEnd != null)
                element.RemoveChild (atEnd);

            var kept = Child (element, "PageBreak");
            if (kept != null)
                element.RemoveChild (kept);
            var pageBreak = MergedPageBreak (element.OwnerDocument, element.NamespaceURI, kept, isStart, isEnd);
            if (pageBreak != null)
                element.AppendChild (pageBreak);
        }

        private static void ConvertBorders (XmlElement style)
        {
            var doc = style.OwnerDocument;
            var ns = style.NamespaceURI;
            foreach (var property in BorderProperties) {
                var group = Child (style, "Border" + property);
                if (group == null)
                    continue;

                foreach (var pair in BorderEdgeNames) {
                    var value = Child (group, pair[0]);
                    if (value == null)
                        continue;
                    var edge = Child (style, pair[1]);
                    if (edge == null) {
                        edge = El (doc, ns, pair[1]);
                        style.AppendChild (edge);
                    }
                    edge.AppendChild (El (doc, ns, property, value.InnerText));
                }
                style.RemoveChild (group);
            }
        }

        // Page setup that 2008 and later keep in Page rather than directly on Report.
        private static readonly HashSet<string> PageElements = new HashSet<string> {
            "PageHeader", "PageFooter", "PageHeight", "PageWidth", "InteractiveHeight", "InteractiveWidth",
            "LeftMargin", "RightMargin", "TopMargin", "BottomMargin", "Columns", "ColumnSpacing",
        };

        /// <summary>Groups the page setup into Page, and for 2010+ the body into a ReportSection.</summary>
        private static void WrapInReportSection (XmlElement root)
        {
            var doc = root.OwnerDocument;
            var ns = root.NamespaceURI;
            var page = El (doc, ns, "Page");
            var body = new List<XmlElement> ();

            foreach (XmlNode node in new List<XmlNode> (root.ChildNodes.Cast<XmlNode> ())) {
                if (node is not XmlElement e || e.NamespaceURI != ns)
                    continue;
                if (PageElements.Contains (e.LocalName)) {
                    root.RemoveChild (e);
                    page.AppendChild (e);
                } else if (e.LocalName == "Body" || e.LocalName == "Width") {
                    body.Add (e);
                }
            }

            if (Is2008 (root)) {
                if (page.HasChildNodes)
                    root.AppendChild (page);
                return;
            }

            var section = El (doc, ns, "ReportSection");
            foreach (var e in body) {
                root.RemoveChild (e);
                section.AppendChild (e);
            }
            if (page.HasChildNodes)
                section.AppendChild (page);
            var sections = El (doc, ns, "ReportSections");
            sections.AppendChild (section);
            root.AppendChild (sections);
        }

        private static List<XmlElement> Textboxes2005 (XmlElement root)
        {
            var found = new List<XmlElement> ();
            void Walk (XmlElement element)
            {
                foreach (XmlNode node in element.ChildNodes) {
                    if (node is not XmlElement child)
                        continue;
                    if (child.LocalName == "Textbox" && child.NamespaceURI == root.NamespaceURI
                        && Child (child, "Value") != null && Child (child, "Paragraphs") == null)
                        found.Add (child);
                    Walk (child);
                }
            }
            Walk (root);
            return found;
        }

        // Style children that 2008 keeps on the text run / the paragraph; the rest stay on the Textbox.
        private static readonly HashSet<string> RunStyle = new HashSet<string> {
            "FontFamily", "FontSize", "FontStyle", "FontWeight", "Format", "TextDecoration", "Color", "Language",
        };
        private static readonly HashSet<string> ParagraphStyle = new HashSet<string> { "TextAlign", "LineHeight" };

        /// <summary>
        /// 2005's Textbox holds one Value and puts all formatting on its Style. 2008 requires
        /// Paragraphs/Paragraph/TextRuns/TextRun, with font and colour on the run and alignment on
        /// the paragraph. Rdl2008Normalizer reads this form back into a single Value and Style.
        /// </summary>
        private static void ConvertTextbox (XmlElement textbox)
        {
            var doc = textbox.OwnerDocument;
            var ns = textbox.NamespaceURI;
            var value = Child (textbox, "Value");
            var style = Child (textbox, "Style");

            var runStyle = El (doc, ns, "Style");
            var paragraphStyle = El (doc, ns, "Style");
            if (style != null) {
                foreach (XmlNode node in new List<XmlNode> (style.ChildNodes.Cast<XmlNode> ())) {
                    if (node is not XmlElement e)
                        continue;
                    if (RunStyle.Contains (e.LocalName)) {
                        style.RemoveChild (e);
                        runStyle.AppendChild (e);
                    } else if (ParagraphStyle.Contains (e.LocalName)) {
                        style.RemoveChild (e);
                        paragraphStyle.AppendChild (e);
                    }
                }
            }

            var run = El (doc, ns, "TextRun");
            run.AppendChild (El (doc, ns, "Value", value.InnerText));
            run.AppendChild (runStyle);
            var runs = El (doc, ns, "TextRuns");
            runs.AppendChild (run);
            var paragraph = El (doc, ns, "Paragraph");
            paragraph.AppendChild (runs);
            paragraph.AppendChild (paragraphStyle);
            var paragraphs = El (doc, ns, "Paragraphs");
            paragraphs.AppendChild (paragraph);

            textbox.ReplaceChild (paragraphs, value);
            var htmlValue = Child (textbox, "HtmlValue");
            if (htmlValue != null)
                textbox.RemoveChild (htmlValue);
            if (style != null && !style.HasChildNodes)
                textbox.RemoveChild (style);
        }

        /// <summary>
        /// Rewrites every List, Table and Matrix in a 2008+ document as a Tablix, in place. A 2005
        /// document, or one with no namespace, is left alone because all three are valid there.
        /// </summary>
        /// <returns>The number of Lists converted.</returns>
        public static int ConvertToTablix (XmlDocument doc)
        {
            var root = doc?.DocumentElement;
            if (root == null || Array.IndexOf (ModernNamespaces, root.NamespaceURI) < 0)
                return 0;

            // Innermost first: a converted outer List clones its contents, so converting the
            // outer one first would leave the nested List behind in the copy.
            var lists = new List<XmlElement> ();
            Collect (root, lists);
            lists.Reverse ();

            // Textboxes first: converting a region clones its contents, and a clone of an
            // already-converted Textbox is still correct, while the reverse would revisit them.
            foreach (var textbox in Textboxes2005 (root))
                ConvertTextbox (textbox);
            foreach (var style in Styles2005 (root))
                ConvertBorders (style);
            ConvertPageBreaks (root);
            FixQuirks (root, apply: true);
            foreach (var chart in Charts2005 (root)) {
                var converted = Rdl2008ChartConverter.FromEngine (chart);
                if (converted != null)
                    chart.ParentNode.ReplaceChild (converted, chart);
            }

            var count = 0;
            foreach (var list in lists) {
                list.ParentNode.ReplaceChild (
                    list.LocalName == "Table" ? BuildTablixFromTable (list)
                    : list.LocalName == "Matrix" ? BuildTablixFromMatrix (list)
                    : BuildTablix (list), list);
                count++;
            }

            if (NeedsSections (root))
                WrapInReportSection (root);

            return count;
        }

        private static void Collect (XmlElement element, List<XmlElement> found)
        {
            foreach (XmlNode node in element.ChildNodes) {
                if (node is not XmlElement child)
                    continue;

                if ((child.LocalName == "List" || child.LocalName == "Table" || child.LocalName == "Matrix") && child.NamespaceURI == element.NamespaceURI)
                    found.Add (child);

                Collect (child, found);
            }
        }

        private static XmlElement BuildTablix (XmlElement list)
        {
            var doc = list.OwnerDocument;
            var ns = list.NamespaceURI;
            var name = list.GetAttribute ("Name");

            XmlElement Make (string localName, string text = null)
            {
                var e = doc.CreateElement (localName, ns);
                if (text != null)
                    e.InnerText = text;
                return e;
            }

            var tablix = Make ("Tablix");
            if (name.Length > 0)
                tablix.SetAttribute ("Name", name);

            XmlElement reportItems = null;
            XmlElement grouping = null;
            XmlElement sorting = null;
            XmlElement style = null;
            string dataSetName = null;
            string width = "1in";
            string height = "1in";
            var passThrough = new List<XmlElement> ();
            bool listBreakAtStart = false, listBreakAtEnd = false;
            XmlElement listPageBreak = null;

            foreach (XmlNode node in list.ChildNodes) {
                if (node is not XmlElement child)
                    continue;

                switch (child.LocalName) {
                    case "ReportItems": reportItems = child; break;
                    case "Grouping": grouping = child; break;
                    case "Sorting": sorting = child; break;
                    case "Style": style = child; break;
                    case "DataSetName": dataSetName = child.InnerText; break;
                    case "Width": width = child.InnerText; break;
                    case "Height": height = child.InnerText; break;
                    case "PageBreakAtStart": listBreakAtStart = IsTrue (child.InnerText); break;
                    case "PageBreakAtEnd": listBreakAtEnd = IsTrue (child.InnerText); break;
                    case "PageBreak": listPageBreak = child; break;
                    // Position, visibility, bookmarks, ZIndex, ...: same spelling in both versions.
                    default: passThrough.Add (child); break;
                }
            }

            // The list's items live in the single cell, wrapped in a Rectangle: a Tablix cell
            // holds one item, and a Rectangle is what keeps the children's relative positions.
            var rectangle = Make ("Rectangle");
            rectangle.SetAttribute ("Name", (name.Length > 0 ? name : "List") + "_Contents");
            if (reportItems != null)
                rectangle.AppendChild (reportItems.CloneNode (true));
            rectangle.AppendChild (Make ("KeepTogether", "true"));
            if (style != null)
                rectangle.AppendChild (style.CloneNode (true));

            var contents = Make ("CellContents");
            contents.AppendChild (rectangle);
            var cell = Make ("TablixCell");
            cell.AppendChild (contents);
            var cells = Make ("TablixCells");
            cells.AppendChild (cell);
            var row = Make ("TablixRow");
            row.AppendChild (Make ("Height", height));
            row.AppendChild (cells);
            var rows = Make ("TablixRows");
            rows.AppendChild (row);
            var column = Make ("TablixColumn");
            column.AppendChild (Make ("Width", width));
            var columns = Make ("TablixColumns");
            columns.AppendChild (column);
            var body = Make ("TablixBody");
            body.AppendChild (columns);
            body.AppendChild (rows);
            tablix.AppendChild (body);

            // One static column; the rows are where a List repeats.
            var columnMembers = Make ("TablixMembers");
            columnMembers.AppendChild (Make ("TablixMember"));
            var columnHierarchy = Make ("TablixColumnHierarchy");
            columnHierarchy.AppendChild (columnMembers);
            tablix.AppendChild (columnHierarchy);

            var rowMember = Make ("TablixMember");
            // A List with neither a grouping nor a dataset is one static cell; anything else
            // repeats, and a Group with no expressions is Tablix's "Details" (one per record).
            if (grouping != null || !string.IsNullOrEmpty (dataSetName)) {
                rowMember.AppendChild (BuildGroup (doc, ns, grouping, name));
                if (sorting != null)
                    rowMember.AppendChild (BuildSortExpressions (doc, ns, sorting));
            }
            var rowMembers = Make ("TablixMembers");
            rowMembers.AppendChild (rowMember);
            var rowHierarchy = Make ("TablixRowHierarchy");
            rowHierarchy.AppendChild (rowMembers);
            tablix.AppendChild (rowHierarchy);

            if (!string.IsNullOrEmpty (dataSetName))
                tablix.AppendChild (Make ("DataSetName", dataSetName));

            foreach (var child in passThrough)
                tablix.AppendChild (child.CloneNode (true));

            var listBreak = MergedPageBreak (tablix.OwnerDocument, tablix.NamespaceURI, listPageBreak, listBreakAtStart, listBreakAtEnd);
            if (listBreak != null)
                tablix.AppendChild (listBreak);

            tablix.AppendChild (Make ("Height", height));
            tablix.AppendChild (Make ("Width", width));

            return tablix;
        }

        private static XmlElement El (XmlDocument doc, string ns, string name, string text = null)
        {
            var e = doc.CreateElement (name, ns);
            if (text != null)
                e.InnerText = text;
            return e;
        }

        private static XmlElement Child (XmlElement parent, string localName)
        {
            if (parent == null)
                return null;
            foreach (XmlNode node in parent.ChildNodes) {
                if (node is XmlElement e && e.LocalName == localName)
                    return e;
            }
            return null;
        }

        private static List<XmlElement> Kids (XmlElement parent, string localName)
        {
            var result = new List<XmlElement> ();
            if (parent == null)
                return result;
            foreach (XmlNode node in parent.ChildNodes) {
                if (node is XmlElement e && e.LocalName == localName)
                    result.Add (e);
            }
            return result;
        }

        private static XmlElement BuildTablixFromTable (XmlElement table)
        {
            var doc = table.OwnerDocument;
            var ns = table.NamespaceURI;
            var name = table.GetAttribute ("Name");
            var prefix = name.Length > 0 ? name : "Table";

            var tablix = El (doc, ns, "Tablix");
            if (name.Length > 0)
                tablix.SetAttribute ("Name", name);

            var tableColumns = Kids (Child (table, "TableColumns"), "TableColumn");
            var columnWidths = tableColumns.ConvertAll (c => Child (c, "Width")?.InnerText ?? "1in");
            var bodyRows = El (doc, ns, "TablixRows");

            // A 2005 RowSpan covers its columns in the rows below, which have no cell there;
            // 2008 keeps a placeholder for those positions, as it does for a ColSpan's. Spans
            // reach no further than one section's rows.
            var coveredUntil = new List<int> ();    // per column: the first section row not covered
            var sectionRow = 0;
            void StartSection ()
            {
                coveredUntil.Clear ();
                sectionRow = 0;
            }
            bool Covered (int column) => column < coveredUntil.Count && coveredUntil[column] > sectionRow;

            XmlElement BuildRow (XmlElement tableRow)
            {
                var row = El (doc, ns, "TablixRow");
                row.AppendChild (El (doc, ns, "Height", Child (tableRow, "Height")?.InnerText ?? "0.25in"));
                var cells = El (doc, ns, "TablixCells");
                var column = 0;
                foreach (var tableCell in Kids (Child (tableRow, "TableCells"), "TableCell")) {
                    for (; Covered (column); column++)
                        cells.AppendChild (El (doc, ns, "TablixCell"));
                    var contents = El (doc, ns, "CellContents");
                    var itemList = new List<XmlElement> ();
                    var reportItems = Child (tableCell, "ReportItems");
                    if (reportItems != null) {
                        foreach (XmlNode n in reportItems.ChildNodes) {
                            if (n is XmlElement item)
                                itemList.Add (item);
                        }
                    }
                    if (itemList.Count == 1) {
                        contents.AppendChild (itemList[0].CloneNode (true));
                    } else if (itemList.Count > 1) {
                        var rect = El (doc, ns, "Rectangle");
                        rect.SetAttribute ("Name", prefix + "_Cell" + bodyRows.ChildNodes.Count + "_" + cells.ChildNodes.Count);
                        var inner = El (doc, ns, "ReportItems");
                        foreach (var item in itemList)
                            inner.AppendChild (item.CloneNode (true));
                        rect.AppendChild (inner);
                        contents.AppendChild (rect);
                    }

                    var span = 1;
                    var colSpan = Child (tableCell, "ColSpan");
                    if (colSpan != null) {
                        contents.AppendChild (colSpan.CloneNode (true));
                        int.TryParse (colSpan.InnerText, out span);
                    }

                    var rowSpanEl = Child (tableCell, "RowSpan");
                    if (rowSpanEl != null && int.TryParse (rowSpanEl.InnerText, out var rowSpan) && rowSpan > 1) {
                        contents.AppendChild (rowSpanEl.CloneNode (true));
                        for (var c = column; c < column + Math.Max (1, span); c++) {
                            while (coveredUntil.Count <= c)
                                coveredUntil.Add (0);
                            coveredUntil[c] = sectionRow + rowSpan;
                        }
                    }

                    var cell = El (doc, ns, "TablixCell");
                    cell.AppendChild (contents);
                    cells.AppendChild (cell);
                    // 2008 keeps a placeholder for each position a ColSpan covers.
                    for (var i = 1; i < span; i++)
                        cells.AppendChild (El (doc, ns, "TablixCell"));
                    column += Math.Max (1, span);
                }
                for (; column < columnWidths.Count; column++)
                    if (Covered (column))
                        cells.AppendChild (El (doc, ns, "TablixCell"));
                sectionRow++;
                row.AppendChild (cells);
                bodyRows.AppendChild (row);
                return row;
            }

            XmlElement StaticMember (XmlElement tableRow, string keepWithGroup, bool repeat)
            {
                BuildRow (tableRow);
                var member = El (doc, ns, "TablixMember");
                if (keepWithGroup != null)
                    member.AppendChild (El (doc, ns, "KeepWithGroup", keepWithGroup));
                if (repeat)
                    member.AppendChild (El (doc, ns, "RepeatOnNewPage", "true"));
                var visibility = Child (tableRow, "Visibility");
                if (visibility != null)
                    member.AppendChild (visibility.CloneNode (true));
                return member;
            }

            List<XmlElement> Section (XmlElement section, string keepWithGroup)
            {
                var members = new List<XmlElement> ();
                if (section == null)
                    return members;
                var repeat = string.Equals (Child (section, "RepeatOnNewPage")?.InnerText, "true", StringComparison.OrdinalIgnoreCase);
                StartSection ();
				foreach (var tableRow in Kids (Child (section, "TableRows"), "TableRow"))
				{
					var rowKeep = tableRow.GetAttribute ("KeepWithGroup");
					members.Add (StaticMember (tableRow, string.IsNullOrEmpty (rowKeep) ? keepWithGroup : rowKeep,
						repeat || string.Equals (tableRow.GetAttribute ("RepeatOnNewPage"), "true", StringComparison.OrdinalIgnoreCase)));
				}
                return members;
            }

            var details = Child (table, "Details");
            var groups = Kids (Child (table, "TableGroups"), "TableGroup");
            var onlyCell = tableColumns.Count == 1 && groups.Count == 0
                && new[] { "Header", "Details", "Footer" }.Sum (s => Kids (Child (Child (table, s), "TableRows"), "TableRow").Count) == 1;

            List<XmlElement> Level (int index)
            {
                var result = new List<XmlElement> ();
                if (index == groups.Count) {
                    if (details == null)
                        return result;
                    var rowMembers = new List<XmlElement> ();
                    StartSection ();
					foreach (var tableRow in Kids (Child (details, "TableRows"), "TableRow"))
					{
						var rowKeep = tableRow.GetAttribute ("KeepWithGroup");
						rowMembers.Add (StaticMember (tableRow, string.IsNullOrEmpty (rowKeep) ? null : rowKeep,
							string.Equals (tableRow.GetAttribute ("RepeatOnNewPage"), "true", StringComparison.OrdinalIgnoreCase)));
					}
                    var member = El (doc, ns, "TablixMember");
                    var detailsGrouping = Child (details, "Grouping");
                    member.AppendChild (BuildGroup (doc, ns, detailsGrouping, prefix));
                    var sorting = Child (details, "Sorting");
                    if (sorting != null)
                        member.AppendChild (BuildSortExpressions (doc, ns, sorting));
                    // A single row is the group's member itself, with two exceptions, which are members
                    // inside it. One that hides by itself, which keeps its Visibility apart from the
                    // Details' own; but not in a group with expressions, where the row is the group's
                    // only one, so hiding the group hides it. And the table's only cell, which tells the
                    // table from a List: that is one cell too, but as tall as the region, not the row,
                    // and it cannot hide a record. Not a group's cell that holds a data region, which
                    // Details cannot: read back as a List, that is laid out.
                    var visibility = Child (details, "Visibility");
                    var rowVisibility = rowMembers.Count == 1 ? Child (rowMembers[0], "Visibility") : null;
                    var nest = rowMembers.Count > 1 || (detailsGrouping == null ? onlyCell || rowVisibility != null
                        : onlyCell && !Rdl2008Normalizer.HoldsDataRegion (details));
                    if (!nest)
                        visibility ??= rowVisibility;
                    if (visibility != null)
                        member.AppendChild (visibility.CloneNode (true));
                    if (nest) {
                        var nested = El (doc, ns, "TablixMembers");
                        rowMembers.ForEach (m => nested.AppendChild (m));
                        member.AppendChild (nested);
                    }
                    result.Add (member);
                    return result;
                }

                var tableGroup = groups[index];
                var groupMember = El (doc, ns, "TablixMember");
                groupMember.AppendChild (BuildGroup (doc, ns, Child (tableGroup, "Grouping"), prefix + (index + 1)));
                var groupSorting = Child (tableGroup, "Sorting");
                if (groupSorting != null)
                    groupMember.AppendChild (BuildSortExpressions (doc, ns, groupSorting));
                var groupVisibility = Child (tableGroup, "Visibility");
                if (groupVisibility != null)
                    groupMember.AppendChild (groupVisibility.CloneNode (true));
                var members = El (doc, ns, "TablixMembers");
                foreach (var m in Section (Child (tableGroup, "Header"), "After"))
                    members.AppendChild (m);
                foreach (var m in Level (index + 1))
                    members.AppendChild (m);
                foreach (var m in Section (Child (tableGroup, "Footer"), "Before"))
                    members.AppendChild (m);
                groupMember.AppendChild (members);
                result.Add (groupMember);
                return result;
            }

            // Rows are emitted in the order the hierarchy visits them, so build in that order.
            var rowMembersTop = El (doc, ns, "TablixMembers");
            foreach (var m in Section (Child (table, "Header"), "After"))
                rowMembersTop.AppendChild (m);
            foreach (var m in Level (0))
                rowMembersTop.AppendChild (m);
            foreach (var m in Section (Child (table, "Footer"), "Before"))
                rowMembersTop.AppendChild (m);

            var columns = El (doc, ns, "TablixColumns");
            var columnMembers = El (doc, ns, "TablixMembers");
            for (var c = 0; c < columnWidths.Count; c++) {
                var column = El (doc, ns, "TablixColumn");
                column.AppendChild (El (doc, ns, "Width", columnWidths[c]));
                columns.AppendChild (column);
                var columnMember = El (doc, ns, "TablixMember");
                var columnVisibility = Child (tableColumns[c], "Visibility");
                if (columnVisibility != null)
                    columnMember.AppendChild (columnVisibility.CloneNode (true));
                columnMembers.AppendChild (columnMember);
            }

            var body = El (doc, ns, "TablixBody");
            body.AppendChild (columns);
            body.AppendChild (bodyRows);
            tablix.AppendChild (body);

            var columnHierarchy = El (doc, ns, "TablixColumnHierarchy");
            columnHierarchy.AppendChild (columnMembers);
            tablix.AppendChild (columnHierarchy);
            var rowHierarchy = El (doc, ns, "TablixRowHierarchy");
            rowHierarchy.AppendChild (rowMembersTop);
            tablix.AppendChild (rowHierarchy);

            string pageBreakAtStart = null, pageBreakAtEnd = null; XmlElement keptPageBreak = null;
            foreach (XmlNode node in table.ChildNodes) {
                if (node is not XmlElement child)
                    continue;
                switch (child.LocalName) {
                    case "TableColumns":
                    case "Header":
                    case "Details":
                    case "Footer":
                    case "TableGroups":
                    case "FillPage":
                        break;
                    case "PageBreakAtStart": pageBreakAtStart = child.InnerText; break;
                    case "PageBreakAtEnd": pageBreakAtEnd = child.InnerText; break;
                    case "PageBreak": keptPageBreak = child; break;
                    case "NoRows": tablix.AppendChild (El (doc, ns, "NoRowsMessage", child.InnerText)); break;
                    default: tablix.AppendChild (child.CloneNode (true)); break;
                }
            }

            var pageBreak = MergedPageBreak (doc, ns, keptPageBreak, IsTrue (pageBreakAtStart), IsTrue (pageBreakAtEnd));
            if (pageBreak != null)
                tablix.AppendChild (pageBreak);

            return tablix;
        }

        private static XmlElement BuildTablixFromMatrix (XmlElement matrix)
        {
            var doc = matrix.OwnerDocument;
            var ns = matrix.NamespaceURI;
            var name = matrix.GetAttribute ("Name");
            var prefix = name.Length > 0 ? name : "Matrix";

            var tablix = El (doc, ns, "Tablix");
            if (name.Length > 0)
                tablix.SetAttribute ("Name", name);

            XmlElement ItemOf (XmlElement container)
            {
                // The 2005 Matrix positions all hold a ReportItems with a single item.
                var items = Child (container, "ReportItems");
                if (items != null) {
                    foreach (XmlNode n in items.ChildNodes) {
                        if (n is XmlElement item)
                            return item;
                    }
                }
                return null;
            }

            XmlElement Contents (XmlElement container)
            {
                var contents = El (doc, ns, "CellContents");
                var item = ItemOf (container);
                if (item != null)
                    contents.AppendChild (item.CloneNode (true));
                return contents;
            }

            // For each leaf of an axis in document order, the detail row/column whose cell template
            // fills it: detail leaves map to themselves, subtotal leaves reuse the first.
            XmlElement Axis (XmlElement container, string hierarchyName, string groupingName, string dynamicName,
                string staticsName, string staticName, string sizeName, List<int> leafSources)
            {
                var groupings = Kids (Child (container, groupingName + "s"), groupingName);

                XmlElement Members (int index)
                {
                    var members = El (doc, ns, "TablixMembers");
                    if (index >= groupings.Count) {
                        // The innermost level of data: a bare static leaf under the last group.
                        members.AppendChild (El (doc, ns, "TablixMember"));
                        leafSources.Add (0);
                        return members;
                    }

                    var grouping = groupings[index];
                    var size = Child (grouping, sizeName)?.InnerText ?? "0in";

                    XmlElement Header (XmlElement source)
                    {
                        var header = El (doc, ns, "TablixHeader");
                        header.AppendChild (El (doc, ns, "Size", size));
                        header.AppendChild (Contents (source));
                        return header;
                    }

                    var dynamic = Child (grouping, dynamicName);
                    if (dynamic != null) {
                        var member = El (doc, ns, "TablixMember");
                        member.AppendChild (BuildGroup (doc, ns, Child (dynamic, "Grouping"), prefix + "_" + hierarchyName + (index + 1)));
                        var sorting = Child (dynamic, "Sorting");
                        if (sorting != null)
                            member.AppendChild (BuildSortExpressions (doc, ns, sorting));
                        member.AppendChild (Header (dynamic));
                        var visibility = Child (dynamic, "Visibility");
                        if (visibility != null)
                            member.AppendChild (visibility.CloneNode (true));
                        member.AppendChild (Members (index + 1));
                        members.AppendChild (member);

                        // A Subtotal is a headed static leaf after the group, with its own body cells.
                        var subtotal = Child (dynamic, "Subtotal");
                        if (subtotal != null) {
                            var total = El (doc, ns, "TablixMember");
                            total.AppendChild (Header (subtotal));
                            members.AppendChild (total);
                            leafSources.Add (0);
                        }
                        return members;
                    }

                    var detailIndex = 0;
                    foreach (var staticItem in Kids (Child (grouping, staticsName), staticName)) {
                        var member = El (doc, ns, "TablixMember");
                        member.AppendChild (Header (staticItem));
                        if (index + 1 < groupings.Count)
                            member.AppendChild (Members (index + 1));
                        else
                            leafSources.Add (detailIndex);
                        detailIndex++;
                        members.AppendChild (member);
                    }
                    return members;
                }

                var hierarchy = El (doc, ns, hierarchyName);
                hierarchy.AppendChild (Members (0));
                return hierarchy;
            }

            // The Matrix itself is the first column set; each fyi:ColumnSet is a sibling group set,
            // which Tablix writes as further top-level members of the column hierarchy.
            var containers = new List<XmlElement> { matrix };
            containers.AddRange (Kids (matrix, "ColumnSet"));

            var columnSets = new List<(List<int> Sources, List<XmlElement> Columns, List<XmlElement> Rows)> ();
            XmlElement columnHierarchy = null;
            foreach (var container in containers) {
                var sources = new List<int> ();
                var hierarchy = Axis (container, "TablixColumnHierarchy", "ColumnGrouping", "DynamicColumns", "StaticColumns", "StaticColumn", "Height", sources);
                if (columnHierarchy == null) {
                    columnHierarchy = hierarchy;
                } else {
                    var target = Child (columnHierarchy, "TablixMembers");
                    foreach (var member in Kids (Child (hierarchy, "TablixMembers"), "TablixMember"))
                        target.AppendChild (member);
                }
                columnSets.Add ((sources, Kids (Child (container, "MatrixColumns"), "MatrixColumn"), Kids (Child (container, "MatrixRows"), "MatrixRow")));
            }

            // Likewise each fyi:RowSet is a sibling set of row groups, written as further top-level
            // members of the row hierarchy. (The engine never combines row sets with column sets.)
            var rowContainers = new List<XmlElement> { matrix };
            rowContainers.AddRange (Kids (matrix, "RowSet"));
            var rowSets = new List<(List<int> Sources, List<XmlElement> Rows)> ();
            XmlElement rowHierarchy = null;
            foreach (var container in rowContainers) {
                var sources = new List<int> ();
                var hierarchy = Axis (container, "TablixRowHierarchy", "RowGrouping", "DynamicRows", "StaticRows", "StaticRow", "Width", sources);
                if (rowHierarchy == null) {
                    rowHierarchy = hierarchy;
                } else {
                    var target = Child (rowHierarchy, "TablixMembers");
                    foreach (var member in Kids (Child (hierarchy, "TablixMembers"), "TablixMember"))
                        target.AppendChild (member);
                }
                rowSets.Add ((sources, Kids (Child (container, "MatrixRows"), "MatrixRow")));
            }

            var body = El (doc, ns, "TablixBody");
            var columns = El (doc, ns, "TablixColumns");
            foreach (var set in columnSets) {
                foreach (var source in set.Sources) {
                    var matrixColumn = source < set.Columns.Count ? set.Columns[source] : null;
                    var column = El (doc, ns, "TablixColumn");
                    column.AppendChild (El (doc, ns, "Width", Child (matrixColumn, "Width")?.InnerText ?? "1in"));
                    columns.AppendChild (column);
                }
            }
            var rows = El (doc, ns, "TablixRows");
            foreach (var rowSet in rowSets) {
                foreach (var rowSource in rowSet.Sources) {
                    var matrixRow = rowSource < rowSet.Rows.Count ? rowSet.Rows[rowSource] : null;
                    var row = El (doc, ns, "TablixRow");
                    row.AppendChild (El (doc, ns, "Height", Child (matrixRow, "Height")?.InnerText ?? "0.25in"));
                    var cells = El (doc, ns, "TablixCells");
                    foreach (var set in columnSets) {
                        // With row sets there is one column set, and each row set holds its own cells;
                        // otherwise every column set holds the cells for the shared rows.
                        var cellRows = rowSets.Count > 1 ? rowSet.Rows : set.Rows;
                        var setRow = rowSource < cellRows.Count ? cellRows[rowSource] : null;
                        var templateCells = Kids (Child (setRow, "MatrixCells"), "MatrixCell");
                        foreach (var columnSource in set.Sources) {
                            var cell = El (doc, ns, "TablixCell");
                            cell.AppendChild (Contents (columnSource < templateCells.Count ? templateCells[columnSource] : null));
                            cells.AppendChild (cell);
                        }
                    }
                    row.AppendChild (cells);
                    rows.AppendChild (row);
                }
            }
            body.AppendChild (columns);
            body.AppendChild (rows);
            tablix.AppendChild (body);
            tablix.AppendChild (columnHierarchy);
            tablix.AppendChild (rowHierarchy);

            var corner = Child (matrix, "Corner");
            if (corner != null && ItemOf (corner) != null) {
                var columnLevels = 0;
                foreach (var container in containers)
                    columnLevels = Math.Max (columnLevels, Kids (Child (container, "ColumnGroupings"), "ColumnGrouping").Count);
                var rowLevels = 0;
                foreach (var container in rowContainers)
                    rowLevels = Math.Max (rowLevels, Kids (Child (container, "RowGroupings"), "RowGrouping").Count);
                var cornerContents = Contents (corner);
                // One item over the whole header block: span it across the row-header columns and
                // the column-header rows.
                if (rowLevels > 1)
                    cornerContents.AppendChild (El (doc, ns, "ColSpan", rowLevels.ToString ()));
                if (columnLevels > 1)
                    cornerContents.AppendChild (El (doc, ns, "RowSpan", columnLevels.ToString ()));
                var cornerCell = El (doc, ns, "TablixCornerCell");
                cornerCell.AppendChild (cornerContents);
                var cornerRows = El (doc, ns, "TablixCornerRows");
                for (var r = 0; r < Math.Max (columnLevels, 1); r++) {
                    var cornerRow = El (doc, ns, "TablixCornerRow");
                    for (var c = 0; c < Math.Max (rowLevels, 1); c++)
                        cornerRow.AppendChild (r == 0 && c == 0 ? cornerCell : El (doc, ns, "TablixCornerCell"));
                    cornerRows.AppendChild (cornerRow);
                }
                var tablixCorner = El (doc, ns, "TablixCorner");
                tablixCorner.AppendChild (cornerRows);
                tablix.AppendChild (tablixCorner);
            }

            string pageBreakAtStart = null, pageBreakAtEnd = null; XmlElement keptPageBreak = null;
            foreach (XmlNode node in matrix.ChildNodes) {
                if (node is not XmlElement child)
                    continue;
                switch (child.LocalName) {
                    case "Corner":
                    case "ColumnSet":
                    case "RowSet":
                    case "ColumnGroupings":
                    case "RowGroupings":
                    case "MatrixRows":
                    case "MatrixColumns":
                    case "GroupsBeforeRowHeaders":
                    case "CellDataElementName":
                    case "CellDataElementOutput":
                        break;
                    case "PageBreakAtStart": pageBreakAtStart = child.InnerText; break;
                    case "PageBreakAtEnd": pageBreakAtEnd = child.InnerText; break;
                    case "PageBreak": keptPageBreak = child; break;
                    case "NoRows": tablix.AppendChild (El (doc, ns, "NoRowsMessage", child.InnerText)); break;
                    default: tablix.AppendChild (child.CloneNode (true)); break;
                }
            }

            var pageBreak = MergedPageBreak (doc, ns, keptPageBreak, IsTrue (pageBreakAtStart), IsTrue (pageBreakAtEnd));
            if (pageBreak != null)
                tablix.AppendChild (pageBreak);

            return tablix;
        }

        private static XmlElement BuildGroup (XmlDocument doc, string ns, XmlElement grouping, string listName)
        {
            var group = doc.CreateElement ("Group", ns);
            var groupName = grouping?.GetAttribute ("Name");
            if (string.IsNullOrEmpty (groupName))
                groupName = (listName.Length > 0 ? listName : "List") + "_Details_Group";
            group.SetAttribute ("Name", groupName);

            if (grouping == null)
                return group;

            string pageBreakAtStart = null, pageBreakAtEnd = null; XmlElement keptPageBreak = null;
            foreach (XmlNode node in grouping.ChildNodes) {
                if (node is not XmlElement child)
                    continue;

                switch (child.LocalName) {
                    case "PageBreakAtStart": pageBreakAtStart = child.InnerText; break;
                    case "PageBreakAtEnd": pageBreakAtEnd = child.InnerText; break;
                    case "PageBreak": keptPageBreak = child; break;
                    // GroupExpressions, Filters, Parent: unchanged in 2008.
                    default: group.AppendChild (child.CloneNode (true)); break;
                }
            }

            var pageBreak = MergedPageBreak (doc, ns, keptPageBreak, IsTrue (pageBreakAtStart), IsTrue (pageBreakAtEnd));
            if (pageBreak != null)
                group.AppendChild (pageBreak);

            return group;
        }

        /// <summary>2005 Sorting/SortBy becomes 2008 SortExpressions/SortExpression/Value.</summary>
        private static XmlElement BuildSortExpressions (XmlDocument doc, string ns, XmlElement sorting)
        {
            var result = doc.CreateElement ("SortExpressions", ns);
            foreach (XmlNode node in sorting.ChildNodes) {
                if (node is not XmlElement sortBy || sortBy.LocalName != "SortBy")
                    continue;

                var sortExpression = doc.CreateElement ("SortExpression", ns);
                foreach (XmlNode part in sortBy.ChildNodes) {
                    if (part is not XmlElement p)
                        continue;

                    if (p.LocalName == "SortExpression") {
                        var value = doc.CreateElement ("Value", ns);
                        value.InnerText = p.InnerText;
                        sortExpression.AppendChild (value);
                    } else if (p.LocalName == "Direction") {
                        sortExpression.AppendChild (p.CloneNode (true));
                    }
                }
                result.AppendChild (sortExpression);
            }

            return result;
        }
    }
}
