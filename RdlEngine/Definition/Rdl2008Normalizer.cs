using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;

namespace Majorsilence.Reporting.Rdl
{
    /// <summary>
    /// Rewrites an RDL 2008/2016 document into the RDL 2005 shape the definition classes
    /// understand, before any of them see it.
    /// </summary>
    /// <remarks>
    /// The engine's definition tree models RDL 2005: data regions are Table/Matrix/List and a
    /// Textbox holds a single Value. RDL 2008 replaced all three regions with Tablix and gave
    /// Textbox a rich-text model (Paragraphs -> TextRuns), so a 2008 report parsed directly
    /// produces "unknown element" errors and renders empty. Normalising the XmlDocument up front
    /// keeps that knowledge in one place: the ~50 definition classes and every renderer (PDF,
    /// HTML, Excel, image) stay untouched and all gain 2008 support at once.
    ///
    /// Scope is deliberately "tier 1": a Tablix whose column hierarchy is entirely static, which
    /// is an ordinary table and maps onto Table. A dynamic column hierarchy is a pivot and belongs
    /// on Matrix; nested or recursive hierarchies on both axes have no 2005 equivalent at all.
    /// Both are left alone and reported, so they fail loudly rather than rendering wrongly.
    /// </remarks>
    internal static class Rdl2008Normalizer
    {
        private const string Rdl2005Namespace = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";

        // 2010 and 2016 only add elements on top of the 2008 layout for everything handled here,
        // so they normalise identically. RDLC files saved by recent Visual Studio are usually 2016.
        private static readonly string[] ModernNamespaces =
        {
            "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition",
            "http://schemas.microsoft.com/sqlserver/reporting/2010/01/reportdefinition",
            "http://schemas.microsoft.com/sqlserver/reporting/2016/01/reportdefinition",
        };

        /// <summary>
        /// True when the document declares a post-2005 report definition namespace, or uses no
        /// namespace but contains a Tablix (hand-written or tool-stripped files do occur).
        /// </summary>
        internal static bool NeedsNormalizing (XmlDocument doc)
        {
            var report = FindReportElement (doc);
            if (report == null)
                return false;

            foreach (var ns in ModernNamespaces) {
                if (string.Equals (report.NamespaceURI, ns, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return report.NamespaceURI.Length == 0
                && FindFirstDescendant (report, "Tablix") != null;
        }

        /// <summary>
        /// Rewrites the document in place. Safe to call on a 2005 document (it does nothing).
        /// </summary>
        /// <param name="forEditing">
        /// True when the designer is opening the file: unsupported report items and the version-only
        /// elements (ReportID, DataSourceID, ...) stay in the tree so that saving writes them back.
        /// Rendering passes false, which swaps and removes them so the parser sees only what it knows.
        /// </param>
        /// <param name="nativeTablix">
        /// The engine runs table-shaped Tablixes itself (RDLParser.NativeTablix): those are left as
        /// they are, and only the shapes it does not run yet are rewritten.
        /// </param>
        /// <param name="forRuntime">
        /// True for a report being parsed to run, where rich-text run expressions are wrapped so the
        /// plain Value and HtmlValue share one evaluation snapshot. Exports and editing keep the
        /// original run expressions.
        /// </param>
        internal static void Normalize (XmlDocument doc, ReportLog rl, bool forEditing = false, bool nativeTablix = false, bool forRuntime = false)
        {
            var report = FindReportElement (doc);
            if (report == null)
                return;

            UnwrapReportSections (report, rl);
            // The engine reads the 2008 Page, edge borders, ActionInfo and NoRowsMessage itself;
            // the designer edits the 2005 shape, so they are rewritten only for it.
            if (forEditing) {
                UnwrapPage (report);
                NormalizeBorders (report);
            }
            NormalizeTextboxes (report, rl, forEditing, forRuntime);
            if (!forEditing)
                ReplaceUnsupportedItems (report, rl);
            if (forEditing)
                NormalizeActionsAndNoRows (report);
            NormalizeCharts (report, rl);
            NormalizeTablixes (report, rl, nativeTablix && !forEditing);
            if (!forEditing)
                RemoveVersionOnlyElements (report);
        }

        /// <summary>Rewrites each 2008+ chart into the model the engine renders.</summary>
        private static void NormalizeCharts (XmlElement root, ReportLog rl)
        {
            foreach (var chart in FindDescendants (root, "Chart")) {
                if (chart.ParentNode != null && Rdl2008ChartConverter.Is2008Chart (chart))
                    chart.ParentNode.ReplaceChild (Rdl2008ChartConverter.ToEngine (chart, rl), chart);
            }
        }

        /// <summary>
        /// 2008 wraps a report item's action in ActionInfo/Actions/Action and calls the empty-data
        /// message NoRowsMessage; 2005 has Action and NoRows directly on the item.
        /// </summary>
        private static void NormalizeActionsAndNoRows (XmlElement root)
        {
            foreach (var message in FindDescendants (root, "NoRowsMessage")) {
                var renamed = message.OwnerDocument.CreateElement ("NoRows", message.NamespaceURI);
                renamed.InnerText = message.InnerText;
                message.ParentNode.ReplaceChild (renamed, message);
            }

            foreach (var info in FindDescendants (root, "ActionInfo")) {
                var first = FindChild (FindChild (info, "Actions"), "Action");
                if (first == null) {
                    info.ParentNode.RemoveChild (info);
                    continue;
                }
                // 2005 allows one action per item; the first is the one a click follows.
                info.ParentNode.ReplaceChild (first, info);
            }
        }

        /// <summary>
        /// RDL 2016 wraps the body and page setup in ReportSections/ReportSection; 2005 has a
        /// single implicit section hanging off Report.
        /// </summary>
        private static void UnwrapReportSections (XmlElement report, ReportLog rl)
        {
            var sections = FindChild (report, "ReportSections");
            if (sections == null)
                return;

            var sectionList = ChildrenNamed (sections, "ReportSection");

            if (sectionList.Count > 0) {
                foreach (var child in Children (sectionList[0])) {
                    sectionList[0].RemoveChild (child);
                    report.InsertBefore (child, sections);
                }
            }

            // Further sections are separate page sequences with their own body and page setup, which
            // the 2005 model (one body, one header and footer) cannot express. Their bodies are
            // stacked below the first, each in a rectangle that starts a new page; their own page
            // headers, footers and margins are dropped.
            if (sectionList.Count > 1)
                AppendLaterSections (report, sectionList, rl);

            report.RemoveChild (sections);
        }

        private static void AppendLaterSections (XmlElement report, List<XmlElement> sections, ReportLog rl)
        {
            var body = FindChild (report, "Body");
            var items = FindChild (body, "ReportItems");
            var offset = ParseSize (FindChild (body, "Height")?.InnerText ?? string.Empty);
            if (body == null || offset == null) {
                rl?.LogError (4, $"Report has {sections.Count} ReportSections; only the first is rendered " +
                    "(its body height could not be read to place the others).");
                return;
            }
            if (items == null) {
                items = report.OwnerDocument.CreateElement ("ReportItems", report.NamespaceURI);
                body.AppendChild (items);
            }

            var doc = report.OwnerDocument;
            var ns = report.NamespaceURI;
            var unit = offset.Value.Unit;
            var top = offset.Value.Value;
            var dropped = 0;

            for (var i = 1; i < sections.Count; i++) {
                var laterBody = FindChild (sections[i], "Body");
                var height = ParseSize (FindChild (laterBody, "Height")?.InnerText ?? string.Empty);
                if (laterBody == null || height == null || height.Value.Unit != unit) {
                    dropped++;
                    continue;
                }

                var rectangle = doc.CreateElement ("Rectangle", ns);
                rectangle.SetAttribute ("Name", "RdlSection" + (i + 1));
                rectangle.AppendChild (CreateTextElement (doc, ns, "Top", FormatSize (top, unit)));
                rectangle.AppendChild (CreateTextElement (doc, ns, "Left", "0" + unit));
                rectangle.AppendChild (CreateTextElement (doc, ns, "Height", FormatSize (height.Value.Value, unit)));
                rectangle.AppendChild (CreateTextElement (doc, ns, "Width", FindChild (sections[i], "Width")?.InnerText
                    ?? FindChild (report, "Width")?.InnerText ?? "0" + unit));
                rectangle.AppendChild (CreateTextElement (doc, ns, "PageBreakAtStart", "true"));
                var inner = FindChild (laterBody, "ReportItems");
                if (inner != null)
                    rectangle.AppendChild (inner.CloneNode (true));
                items.AppendChild (rectangle);

                top += height.Value.Value;
            }

            FindChild (body, "Height").InnerText = FormatSize (top, unit);
            rl?.LogError (4, $"Report has {sections.Count} ReportSections; the later ones are stacked below the first, " +
                "each starting on a new page, and their own page headers, footers and margins are not used." +
                (dropped > 0 ? $" {dropped} section(s) could not be placed and were skipped." : string.Empty));
        }

        private static XmlElement FindReportElement (XmlDocument doc)
        {
            for (var node = doc.LastChild; node != null; node = node.PreviousSibling) {
                if (node is XmlElement element && element.LocalName == "Report")
                    return element;
            }

            return null;
        }

        #region Page

        /// <summary>
        /// 2008 groups the page setup under a Page element; 2005 hangs it off Report directly.
        /// </summary>
        private static void UnwrapPage (XmlElement report)
        {
            var page = FindChild (report, "Page");
            if (page == null)
                return;

            // The Page element's own Style has no 2005 home and describes the printed page
            // border, which nothing in the 2005 tree consumes -- dropping it loses nothing.
            foreach (var child in Children (page)) {
                if (child.LocalName == "Style")
                    continue;

                page.RemoveChild (child);
                report.InsertBefore (child, page);
            }

            report.RemoveChild (page);
        }

        #endregion

        #region Borders

        // 2008 groups border properties by edge (Border, TopBorder, ...) each holding Color/Style/
        // Width. 2005 groups them the other way round: BorderColor/BorderStyle/BorderWidth, each
        // holding Default/Left/Right/Top/Bottom. Same information, transposed.
        private static readonly Dictionary<string, string> BorderEdges = new Dictionary<string, string> (StringComparer.Ordinal)
        {
            ["Border"] = "Default",
            ["LeftBorder"] = "Left",
            ["RightBorder"] = "Right",
            ["TopBorder"] = "Top",
            ["BottomBorder"] = "Bottom",
        };

        private static void NormalizeBorders (XmlElement root)
        {
            foreach (var style in FindDescendants (root, "Style"))
                NormalizeBorder (style);
        }

        internal static bool HasEdgeBorders (XmlElement style)
        {
            foreach (var child in Children (style))
                if (BorderEdges.ContainsKey (child.LocalName))
                    return true;
            return false;
        }

        internal static void NormalizeBorder (XmlElement style)
        {
            var doc = style.OwnerDocument;
            var ns = style.NamespaceURI;

            foreach (var child in Children (style)) {
                if (!BorderEdges.TryGetValue (child.LocalName, out var edge))
                    continue;

                foreach (var property in Children (child)) {
                    // Color -> BorderColor, Style -> BorderStyle, Width -> BorderWidth.
                    var groupName = "Border" + property.LocalName;
                    if (property.LocalName != "Color" && property.LocalName != "Style" && property.LocalName != "Width")
                        continue;

                    var group = FindChild (style, groupName);
                    if (group == null) {
                        group = doc.CreateElement (groupName, ns);
                        style.AppendChild (group);
                    }

                    var existing = FindChild (group, edge);
                    if (existing != null)
                        group.RemoveChild (existing);

                    var target = doc.CreateElement (edge, ns);
                    target.InnerText = property.InnerText;
                    group.AppendChild (target);
                }

                style.RemoveChild (child);
            }
        }

        #endregion

        #region Textbox rich text

        /// <summary>
        /// Collapses the 2008 Paragraphs/TextRuns tree back to a single Value plus a merged Style.
        /// </summary>
        private static void NormalizeTextboxes (XmlElement root, ReportLog rl, bool forEditing, bool forRuntime)
        {
            foreach (var textbox in FindDescendants (root, "Textbox"))
                NormalizeTextbox (textbox, rl, forEditing, forRuntime);
        }

        private sealed class TextRunInfo
        {
            public string Value;
            public XmlElement Style;
            public bool IsHtml;
            public string StyleKey;
        }

        private sealed class ParagraphInfo
        {
            public List<TextRunInfo> Runs = new List<TextRunInfo> ();
            public XmlElement Style;
            public string StyleKey;
            public string ListStyle = "";
            public int ListLevel = 1;
            public int OrderedNumber;
            public string LeftIndent = "";
            public string HangingIndent = "";
            public string SpaceBefore = "";
            public string SpaceAfter = "";
        }

        private static void NormalizeTextbox (XmlElement textbox, ReportLog rl, bool forEditing, bool forRuntime)
        {
            var paragraphs = FindChild (textbox, "Paragraphs");
            if (paragraphs == null)
                return;

            var boxStyle = FindChild (textbox, "Style");
            var texts = new List<string> ();
            var infos = new List<ParagraphInfo> ();
            var runStyleKeys = new HashSet<string> ();
            var paragraphStyleKeys = new HashSet<string> ();
            XmlElement firstParagraphStyle = null;
            XmlElement firstRunStyle = null;
            var anyParagraphIsExpression = false;
            var totalRuns = 0;
            var htmlRuns = 0;
            var anyListOrIndentOrSpace = false;
            var orderedCounts = new int[32];

            foreach (var paragraph in ChildrenNamed (paragraphs, "Paragraph")) {
                firstParagraphStyle ??= FindChild (paragraph, "Style");

                var runs = FindChild (paragraph, "TextRuns");
                if (runs == null)
                    continue;

                var info = new ParagraphInfo {
                    Style = FindChild (paragraph, "Style"),
                    ListStyle = (FindChild (paragraph, "ListStyle")?.InnerText ?? "").Trim (),
                    LeftIndent = (FindChild (paragraph, "LeftIndent")?.InnerText ?? "").Trim (),
                    HangingIndent = (FindChild (paragraph, "HangingIndent")?.InnerText ?? "").Trim (),
                    SpaceBefore = (FindChild (paragraph, "SpaceBefore")?.InnerText ?? "").Trim (),
                    SpaceAfter = (FindChild (paragraph, "SpaceAfter")?.InnerText ?? "").Trim (),
                };
                int.TryParse ((FindChild (paragraph, "ListLevel")?.InnerText ?? "").Trim (), out int level);
                if (level > 0)
                    info.ListLevel = level;
                info.ListStyle = info.ListStyle.ToLowerInvariant ();
                if (info.ListStyle == "none")
                    info.ListStyle = "";
                info.StyleKey = StyleKey (info.Style);
                paragraphStyleKeys.Add (info.StyleKey);
                if (info.ListStyle.Length > 0 || info.ListLevel > 1 || NonZeroLength (info.LeftIndent) || NonZeroLength (info.HangingIndent) ||
                    NonZeroLength (info.SpaceBefore) || NonZeroLength (info.SpaceAfter))
                    anyListOrIndentOrSpace = true;

                var runValues = new List<string> ();
                var runIsExpression = false;

                foreach (var run in ChildrenNamed (runs, "TextRun")) {
                    firstRunStyle ??= FindChild (run, "Style");
                    int runIndex = totalRuns;
                    totalRuns++;
                    var isHtml = string.Equals (FindChild (run, "MarkupType")?.InnerText?.Trim (), "HTML", StringComparison.OrdinalIgnoreCase);
                    if (isHtml)
                        htmlRuns++;
                    var runInfo = new TextRunInfo {
                        Value = FindChild (run, "Value")?.InnerText ?? string.Empty,
                        Style = FindChild (run, "Style"),
                        IsHtml = isHtml,
                    };
                    if (!forEditing && forRuntime && Expression.IsExpression (runInfo.Value)) {
                        string source = runInfo.Value.TrimStart ();
                        if (source.StartsWith ("=", StringComparison.Ordinal))
                            source = source.Substring (1);
                        runInfo.Value = "=RunOnce(" + runIndex.ToString (CultureInfo.InvariantCulture) + ", (" + source + "))";
                    }
                    runInfo.StyleKey = StyleKey (runInfo.Style);
                    runStyleKeys.Add (runInfo.StyleKey);
                    info.Runs.Add (runInfo);

                    if (Expression.IsExpression (runInfo.Value))
                        runIsExpression = true;
                    runValues.Add (runInfo.Value);
                }

                if (runValues.Count == 0)
                    continue;

                string marker = "";
                int listLevel = Math.Min (Math.Max (info.ListLevel, 1), orderedCounts.Length - 1);
                if (info.ListStyle == "numbered") {
                    orderedCounts[listLevel]++;
                    info.OrderedNumber = orderedCounts[listLevel];
                    marker = info.OrderedNumber + ". ";
                    for (int levelIndex = listLevel + 1; levelIndex < orderedCounts.Length; levelIndex++)
                        orderedCounts[levelIndex] = 0;
                } else if (info.ListStyle == "bulleted") {
                    marker = "• ";
                    for (int levelIndex = listLevel; levelIndex < orderedCounts.Length; levelIndex++)
                        orderedCounts[levelIndex] = 0;
                } else {
                    Array.Clear (orderedCounts, 0, orderedCounts.Length);
                }

                // A 2005 Textbox has one Value, so several runs have to become one string. Plain
                // literals just concatenate; once any run is an expression the whole thing has to
                // become a single expression, with the literals quoted and joined by '&'.
                string paragraphText;
                if (runValues.Count > 1)
                    paragraphText = runIsExpression ? CombineAsExpression (runValues) : string.Concat (runValues);
                else
                    paragraphText = runValues[0];

                if (marker.Length > 0) {
                    if (Expression.IsExpression (paragraphText))
                        paragraphText = "=" + QuoteExpressionLiteral (marker) + " & (" + paragraphText.TrimStart ().Substring (1) + ")";
                    else
                        paragraphText = marker + paragraphText;
                }

                if (Expression.IsExpression (paragraphText))
                    anyParagraphIsExpression = true;
                texts.Add (paragraphText);
                infos.Add (info);
            }

            textbox.RemoveChild (paragraphs);

            var ignoredRunStyles = new SortedSet<string> (StringComparer.Ordinal);
            foreach (var info in infos)
                foreach (var run in info.Runs)
                    if (Expression.IsExpression (StyleProperty (run.Style, "FontStyle")))
                        ignoredRunStyles.Add ("FontStyle");
            if (ignoredRunStyles.Count > 0) {
                string boxName = textbox.GetAttribute ("Name");
                rl?.LogError (4, "Textbox '" + boxName + "': expression-valued TextRun style properties (" +
                    string.Join (", ", ignoredRunStyles) + ") are ignored in rich text.");
            }

            // Mixed runs, lists and paragraph indents go through the engine's html text path. Keep
			// the joined Value above for exports and expressions that read the box. Build the html
			// before the box style is merged with the first run's, so a run that has no FontFamily
			// inherits the box's own family rather than the first run's.
			var doc = textbox.OwnerDocument;
			var valueElement = doc.CreateElement ("Value", textbox.NamespaceURI);

			// A plain "\n".Join of the paragraphs' texts worked only while none of them was an
			// expression: once one is, the parser reads the literal newline before an "="
			// as part of the previous line and the "=" that follows as an equality operator,
			// e.g. '"x"\n=Foo' becomes the single (invalid) comparison '"x" = Foo'. Multiple
			// expression-bearing paragraphs must become one expression, joined by "Chr(10)" so
			// the line break comes from the evaluated data instead of from markup the parser
			// would otherwise choke on.
			valueElement.InnerText = texts.Count > 1 && anyParagraphIsExpression
				? CombineAsExpression (texts, " & Chr(10) & ")
				: string.Join ("\n", texts);
			textbox.AppendChild (valueElement);

            var rich = !forEditing && (anyListOrIndentOrSpace ||
                runStyleKeys.Count > 1 || paragraphStyleKeys.Count > 1 || (htmlRuns > 0 && totalRuns > 1));
			var html = rich ? BuildHtml (infos, boxStyle) : null;

			// Least specific first: the box's own style is the base, the paragraph overrides it
			// (alignment), and the run wins outright (font, colour) -- the order the 2008 renderer
			// resolves them in.
			MergeStyleInto (textbox, firstParagraphStyle);
			MergeStyleInto (textbox, firstRunStyle);

			if (rich) {
				var htmlElement = doc.CreateElement ("HtmlValue", textbox.NamespaceURI);
				htmlElement.InnerText = html;
				textbox.AppendChild (htmlElement);
			}

			if (!forEditing) {
				if (htmlRuns > 0) {
					SetCustomFlag (textbox, "NoHtmlImages", "true");
					if (totalRuns == 1 && htmlRuns == 1)
						SetCustomFlag (textbox, "HtmlMarkupRun", "true");
				}

				// A single HTML run is the engine's Format=html path; mixed runs are ENG-01.
				if (totalRuns == 1 && htmlRuns == 1) {
					var format = doc.CreateElement ("Format", textbox.NamespaceURI);
					format.InnerText = "html";
					var htmlStyle = doc.CreateElement ("Style", textbox.NamespaceURI);
					htmlStyle.AppendChild (format);
					MergeStyleInto (textbox, htmlStyle);
				}
			}
        }

		private static void SetCustomFlag (XmlElement textbox, string name, string value)
		{
			var doc = textbox.OwnerDocument;
			var custom = FindChild (textbox, "Custom");
			if (custom == null) {
				custom = doc.CreateElement ("Custom", textbox.NamespaceURI);
				textbox.AppendChild (custom);
			}
			var flag = FindChild (custom, name);
			if (flag == null) {
				flag = doc.CreateElement (name, textbox.NamespaceURI);
				custom.AppendChild (flag);
			}
			flag.InnerText = value;
		}

        private static string StyleKey (XmlElement style)
        {
            if (style == null || !style.HasChildNodes)
                return "";
            var sb = new StringBuilder ();
            foreach (var p in Children (style))
                sb.Append (p.LocalName).Append ('=').Append (p.InnerText.Trim ()).Append (';');
            return sb.ToString ();
        }

        private static bool NonZeroLength (string value)
        {
            if (string.IsNullOrEmpty (value))
                return false;
            try {
                return new RSize (null, value).Points != 0f;
            } catch {
                return false;
            }
        }

        private static string QuoteExpressionLiteral (string value) =>
            "\"" + value.Replace ("\"", "\"\"") + "\"";

        private static string PointsString (string value)
        {
            if (string.IsNullOrEmpty (value) || Expression.IsExpression (value))
                return "";
            try {
                float points = new RSize (null, value).Points;
                if (points <= 0f)
                    return "";
                return points.ToString ("0.###", CultureInfo.InvariantCulture) + "pt";
            } catch {
                return "";
            }
        }

        private static string StyleProperty (XmlElement style, string name) =>
            FindChild (style, name)?.InnerText?.Trim () ?? "";

        private static string EffectiveProperty (string name, XmlElement boxStyle, XmlElement paragraphStyle, XmlElement runStyle)
        {
            string value = StyleProperty (runStyle, name);
            if (value.Length == 0)
                value = StyleProperty (paragraphStyle, name);
            if (value.Length == 0)
                value = StyleProperty (boxStyle, name);
            return value;
        }

        // A run style expression is ignored (and warned about) for these properties; inherit the
        // paragraph's or box's literal value and otherwise fall back to the MS-RDL default.
        private static string InheritableProperty (string name, XmlElement boxStyle, XmlElement paragraphStyle, XmlElement runStyle)
        {
            string value = StyleProperty (runStyle, name);
            if (value.Length == 0 || Expression.IsExpression (value))
                value = StyleProperty (paragraphStyle, name);
            if (value.Length == 0 || Expression.IsExpression (value))
                value = StyleProperty (boxStyle, name);
            return Expression.IsExpression (value) ? "" : value;
        }

        private static string FontWeightCss (string value)
        {
            return FunctionCssFontWeight.Map (value);
        }

        private static List<HtmlPiece> RunCss (TextRunInfo run, ParagraphInfo paragraph, XmlElement boxStyle)
        {
            var parts = new List<HtmlPiece> ();
            void Separator ()
            {
                if (parts.Count > 0)
                    parts.Add (new HtmlPiece { Text = ";" });
            }
            void AddLiteral (string text)
            {
                if (text.Length == 0)
                    return;
                Separator ();
                parts.Add (new HtmlPiece { Text = text });
            }
            void AddExpressionProperty (string name, string function, string value)
            {
                Separator ();
                parts.Add (new HtmlPiece { Text = name + ":" });
                string source = value.TrimStart ();
                if (source.StartsWith ("=", StringComparison.Ordinal))
                    source = source.Substring (1);
                parts.Add (new HtmlPiece { Expression = true, Text = function + "((" + source + "))" });
            }
            string family = EffectiveProperty ("FontFamily", boxStyle, paragraph.Style, run.Style);
            if (Expression.IsExpression (family))
                AddExpressionProperty ("font-family", "CssFontFamily", family);
            else
                AddLiteral ("font-family:" + (family.Length > 0 ? family : "Arial"));
            string rawSize = EffectiveProperty ("FontSize", boxStyle, paragraph.Style, run.Style);
            if (Expression.IsExpression (rawSize))
                AddExpressionProperty ("font-size", "CssFontSize", rawSize);
            else {
                string size = PointsString (rawSize);
                AddLiteral ("font-size:" + (size.Length > 0 ? size : "10pt"));
            }
            string weight = EffectiveProperty ("FontWeight", boxStyle, paragraph.Style, run.Style);
            if (weight.Length > 0 && Expression.IsExpression (weight)) {
                AddExpressionProperty ("font-weight", "CssFontWeight", weight);
            } else if (weight.Length > 0)
                AddLiteral ("font-weight:" + FontWeightCss (weight));
            else
                AddLiteral ("font-weight:normal");
            string fontStyle = EffectiveProperty ("FontStyle", boxStyle, paragraph.Style, run.Style).ToLowerInvariant ();
            if (fontStyle.Length == 0)
                fontStyle = "normal";
            if (fontStyle == "italic" || fontStyle == "normal")
                AddLiteral ("font-style:" + fontStyle);
            string decoration = EffectiveProperty ("TextDecoration", boxStyle, paragraph.Style, run.Style);
            if (Expression.IsExpression (decoration))
                AddExpressionProperty ("text-decoration", "CssTextDecoration", decoration);
            else {
                decoration = decoration.ToLowerInvariant ();
                switch (decoration) {
                    case "underline": AddLiteral ("text-decoration:underline"); break;
                    case "overline": AddLiteral ("text-decoration:overline"); break;
                    case "linethrough": AddLiteral ("text-decoration:line-through"); break;
                    case "none":
                    case "": AddLiteral ("text-decoration:none"); break;
                }
            }
            string color = EffectiveProperty ("Color", boxStyle, paragraph.Style, run.Style);
            if (Expression.IsExpression (color))
                AddExpressionProperty ("color", "CssColor", color);
            else
                AddLiteral ("color:" + (color.Length > 0 ? color : "black"));
            return parts;
        }

        private static string ParagraphCss (ParagraphInfo paragraph, XmlElement boxStyle)
        {
            var parts = new List<string> ();
            string align = StyleProperty (paragraph.Style, "TextAlign");
            if (align.Length == 0)
                align = StyleProperty (boxStyle, "TextAlign");
            switch (align.ToLowerInvariant ()) {
                case "left": parts.Add ("text-align:left"); break;
                case "center": parts.Add ("text-align:center"); break;
                case "right": parts.Add ("text-align:right"); break;
                case "justified":
                case "justify": parts.Add ("text-align:justify"); break;
            }
            string lineHeight = StyleProperty (paragraph.Style, "LineHeight");
            if (lineHeight.Length == 0)
                lineHeight = StyleProperty (boxStyle, "LineHeight");
            string points = PointsString (lineHeight);
            if (points.Length > 0)
                parts.Add ("line-height:" + points);
            float left = 0f, hanging = 0f, before = 0f, after = 0f;
            try { left = new RSize (null, paragraph.LeftIndent).Points; } catch { }
            try { hanging = new RSize (null, paragraph.HangingIndent).Points; } catch { }
            try { before = new RSize (null, paragraph.SpaceBefore).Points; } catch { }
            try { after = new RSize (null, paragraph.SpaceAfter).Points; } catch { }
            if (left != 0f || paragraph.ListLevel > 1) {
                // RDL 2008 ListLevel indents the paragraph, including ListStyle None; 18pt per level
                // above 1 is added to any LeftIndent the report already gives the paragraph.
                if (paragraph.ListLevel > 1)
                    left += (paragraph.ListLevel - 1) * 18f;
                parts.Add ("margin-left:" + left.ToString ("0.###", CultureInfo.InvariantCulture) + "pt");
            }
            if (hanging != 0f)
                parts.Add ("text-indent:" + hanging.ToString ("0.###", CultureInfo.InvariantCulture) + "pt");
            if (before != 0f)
                parts.Add ("margin-top:" + before.ToString ("0.###", CultureInfo.InvariantCulture) + "pt");
            if (after != 0f)
                parts.Add ("margin-bottom:" + after.ToString ("0.###", CultureInfo.InvariantCulture) + "pt");
            return string.Join (";", parts.ToArray ());
        }

        private sealed class HtmlPiece
        {
            public bool Expression;
            public string Text;
            public string Mode = "m";
        }

        private static void AppendPiece (List<HtmlPiece> pieces, bool expression, string text, string mode = "m")
        {
            if (string.IsNullOrEmpty (text))
                return;
            if (!expression && pieces.Count > 0 && !pieces[pieces.Count - 1].Expression &&
                pieces[pieces.Count - 1].Mode == mode) {
                pieces[pieces.Count - 1].Text += text;
                return;
            }
            pieces.Add (new HtmlPiece { Expression = expression, Text = text, Mode = mode });
        }

        private static void AppendRuns (List<HtmlPiece> pieces, ParagraphInfo paragraph, XmlElement boxStyle)
        {
            foreach (var run in paragraph.Runs) {
                var css = RunCss (run, paragraph, boxStyle);
                if (css.Count > 0) {
                    AppendPiece (pieces, false, "<span style=\"");
                    foreach (var part in css) {
                        if (part.Expression)
                            AppendPiece (pieces, true, part.Text);
                        else
                            AppendPiece (pieces, false, System.Net.WebUtility.HtmlEncode (part.Text));
                    }
                    AppendPiece (pieces, false, "\">");
                }
                if (Expression.IsExpression (run.Value)) {
                    string body = "(" + run.Value.TrimStart ().Substring (1) + ")";
                    string format = EffectiveProperty ("Format", boxStyle, paragraph.Style, run.Style);
                    if (string.Equals (format, "html", StringComparison.OrdinalIgnoreCase))
                        format = "";
                    if (!run.IsHtml && format.Length > 0) {
                        string formatArg = Expression.IsExpression (format)
                            ? "(" + format.TrimStart ().Substring (1) + ")"
                            : QuoteExpressionLiteral (format);
                        string call = "Format(" + body + ", " + formatArg;
                        string language = EffectiveProperty ("Language", boxStyle, paragraph.Style, run.Style);
                        if (Expression.IsExpression (language))
                            call += ", (" + language.TrimStart ().Substring (1) + ")";
                        else if (language.Length > 0)
                            call += ", " + QuoteExpressionLiteral (language);
                        body = call + ")";
                    }
                    AppendPiece (pieces, true, body, run.IsHtml ? "r" : "p");
                } else {
                    AppendPiece (pieces, false, run.Value, run.IsHtml ? "r" : "p");
                }
                if (css.Count > 0)
                    AppendPiece (pieces, false, "</span>");
            }
        }

        private static bool ParagraphHasNoText (ParagraphInfo paragraph)
        {
            foreach (var run in paragraph.Runs)
                if (run.Value.Length > 0)
                    return false;
            return true;
        }

        private static string BuildHtml (List<ParagraphInfo> paragraphs, XmlElement boxStyle)
        {
            var pieces = new List<HtmlPiece> ();
            string openList = null;
            int openLevel = 0;
            foreach (var paragraph in paragraphs) {
                string list = paragraph.ListStyle;
                if (list != openList || (list.Length > 0 && paragraph.ListLevel != openLevel)) {
                    if (openList != null)
                        AppendPiece (pieces, false, openList == "numbered" ? "</ol>" : "</ul>");
                    openList = list.Length > 0 ? list : null;
                    openLevel = paragraph.ListLevel;
                    if (openList == "numbered")
                        AppendPiece (pieces, false, "<ol>");
                    else if (openList == "bulleted")
                        AppendPiece (pieces, false, "<ul>");
                }
                if (openList != null) {
                    string listCss = ParagraphCss (paragraph, boxStyle);
                    string valueAttr = paragraph.ListStyle == "numbered" && paragraph.OrderedNumber > 0
                        ? " value=\"" + paragraph.OrderedNumber + "\"" : "";
                    AppendPiece (pieces, false, listCss.Length > 0 ? "<li" + valueAttr + " style=\"" + listCss + "\">" : "<li" + valueAttr + ">", "b");
                    if (ParagraphHasNoText (paragraph))
                        AppendPiece (pieces, false, "&nbsp;");
                    AppendRuns (pieces, paragraph, boxStyle);
                    AppendPiece (pieces, false, "</li>");
                    continue;
                }
                string css = ParagraphCss (paragraph, boxStyle);
                AppendPiece (pieces, false, css.Length > 0 ? "<div style=\"" + css + "\">" : "<div>", "b");
                if (ParagraphHasNoText (paragraph))
                    AppendPiece (pieces, false, "&nbsp;");
                AppendRuns (pieces, paragraph, boxStyle);
                AppendPiece (pieces, false, "</div>");
            }
            if (openList != null)
                AppendPiece (pieces, false, openList == "numbered" ? "</ol>" : "</ul>");

            if (pieces.Count == 0)
                return string.Empty;
            var sb = new StringBuilder ("=HtmlMarkupSeq(");
            for (int i = 0; i < pieces.Count; i++) {
                if (i > 0)
                    sb.Append (", ");
                sb.Append ('"').Append (pieces[i].Mode).Append ('"').Append (", ");
                if (pieces[i].Expression)
                    sb.Append (pieces[i].Text);
                else
                    sb.Append (QuoteExpressionLiteral (pieces[i].Text));
            }
            sb.Append (')');
            return sb.ToString ();
        }

        /// <summary>
        /// Joins mixed literal/expression runs into one RDL expression, e.g. ["Total: ",
        /// "=Fields!X.Value"] becomes ="Total: " &amp; Fields!X.Value.
        /// </summary>
        private static string CombineAsExpression (List<string> runValues, string separator = " & ")
        {
            var sb = new StringBuilder ("=");

            for (var i = 0; i < runValues.Count; i++) {
                if (i > 0)
                    sb.Append (separator);

				var value = runValues[i];
				if (Expression.IsExpression (value))
                    sb.Append ('(').Append (value.TrimStart ().Substring (1)).Append (')');
                else
                    sb.Append ('"').Append (value.Replace ("\"", "\"\"")).Append ('"');
            }

            return sb.ToString ();
        }

        /// <summary>
        /// Copies style properties into the textbox's own Style, with the incoming ones winning.
        /// </summary>
        private static void MergeStyleInto (XmlElement textbox, XmlElement incoming)
        {
            if (incoming == null || !incoming.HasChildNodes)
                return;

            var target = FindChild (textbox, "Style");
            if (target == null) {
                target = textbox.OwnerDocument.CreateElement ("Style", textbox.NamespaceURI);
                textbox.AppendChild (target);
            }

            foreach (var property in Children (incoming)) {
                var existing = FindChild (target, property.LocalName);
                if (existing != null)
                    target.RemoveChild (existing);

                target.AppendChild (property.CloneNode (true));
            }
        }

        #endregion

        #region Unsupported items

        // Report items added after RDL 2005 that have no counterpart in the engine. Left in place
        // they surface as "unknown element" and, inside a Tablix cell, break the converted table.
        // Gauges and indicators are both GaugePanel; sparklines and data bars are ordinary Charts
        // and render through the chart conversion. A Map the engine draws (MapSupport) stays.
        private static readonly string[] UnsupportedItems = { "Map", "GaugePanel" };

        /// <summary>
        /// Swaps each unsupported item for an empty Rectangle with the same position and size, so
        /// the layout around it holds, and reports them in one warning per kind. A map with a layer
        /// the engine draws is kept, and what it has that is not drawn is named in one warning.
        /// </summary>
        private static void ReplaceUnsupportedItems (XmlElement root, ReportLog rl)
        {
            foreach (var kind in UnsupportedItems) {
                var found = FindDescendants (root, kind);
                var replaced = 0;
                var approximated = 0;
                var mapFeatures = new HashSet<string> ();
                var drawnMaps = 0;
                var drawnWithout = new List<string> ();

                foreach (var item in found) {
                    // Only report items: a Map or Indicator name can also be an unrelated child
                    // element (an Indicator's own properties, a Textbox's nested value).
                    var parent = item.ParentNode as XmlElement;
                    if (parent == null || (parent.LocalName != "ReportItems" && parent.LocalName != "CellContents"))
                        continue;

                    // A gauge panel is approximated with items the engine can draw; see the converter.
                    if (kind == "GaugePanel") {
                        var approximation = Rdl2008GaugeConverter.ToRectangle (item);
                        if (approximation != null) {
                            parent.ReplaceChild (approximation, item);
                            approximated++;
                            continue;
                        }
                    }

                    if (kind == "Map") {
                        var notDrawn = new List<string> ();
                        if (MapSupport.Inspect (item, notDrawn)) {
                            drawnMaps++;
                            foreach (var part in notDrawn) {
                                if (!drawnWithout.Contains (part))
                                    drawnWithout.Add (part);
                            }
                            continue;
                        }
                        mapFeatures.UnionWith (DescribeMap (item));
                    }

                    var doc = item.OwnerDocument;
                    var rectangle = doc.CreateElement ("Rectangle", item.NamespaceURI);
                    var name = item.GetAttribute ("Name");
                    rectangle.SetAttribute ("Name", string.IsNullOrEmpty (name) ? "RdlUnsupported" + System.Threading.Interlocked.Increment(ref _generatedNameCounter) : name);
                    foreach (var keep in new[] { "Top", "Left", "Height", "Width", "ZIndex", "Visibility" }) {
                        var source = FindChild (item, keep);
                        if (source != null)
                            rectangle.AppendChild (source.CloneNode (true));
                    }

                    parent.ReplaceChild (rectangle, item);
                    replaced++;
                }

                if (approximated > 0) {
                    rl?.LogError (4, $"The report contains {approximated} {kind} item(s), which are approximated: " +
                        "indicators as coloured boxes and numbers, gauges as a simplified dial or bar with the scale, ranges and value.");
                }

                if (drawnWithout.Count > 0) {
                    rl?.LogError (4, $"The report contains {drawnMaps} Map item(s) drawn without what the engine " +
                        $"does not support yet: {string.Join (", ", drawnWithout)}.");
                }

                if (replaced > 0) {
                    var detail = mapFeatures.Count > 0 ? $" It has {string.Join (", ", mapFeatures)}." : string.Empty;
                    rl?.LogError (4, $"The report contains {replaced} {kind} item(s), which are not supported " +
                        $"yet; each is replaced by an empty placeholder of the same size.{detail}");
                }
            }
        }

        /// <summary>
        /// Names what a Map report item actually uses (layer kinds, where their geometry comes
        /// from, which appearance rules they carry), so the one warning for all Map items says
        /// what is being dropped instead of just that something was. Best-effort: an element the
        /// schema does not expect, or one <c>FindChild</c> cannot see because of namespace quirks,
        /// is simply left out of the description.
        /// </summary>
        private static IEnumerable<string> DescribeMap (XmlElement map)
        {
            var features = new List<string> ();
            var layers = FindChild (map, "MapLayers");
            if (layers != null) {
                foreach (var layer in Children (layers)) {
                    switch (layer.LocalName) {
                        case "MapTileLayer":
                            features.Add ("a tile layer of online map images");
                            break;
                        case "MapPolygonLayer":
                            features.Add ("a polygon layer" + Source (layer) + Rules (layer, "MapPolygonRules"));
                            break;
                        case "MapPointLayer":
                            features.Add ("a point layer" + Source (layer) + Rules (layer, "MapPointRules"));
                            break;
                        case "MapLineLayer":
                            features.Add ("a line layer" + Source (layer) + Rules (layer, "MapLineRules"));
                            break;
                    }
                }
            }

            if (FindChild (map, "MapColorScale") != null)
                features.Add ("a colour scale");
            if (FindChild (map, "MapDistanceScale") != null)
                features.Add ("a distance scale");

            return features;

            static string Source (XmlElement layer)
            {
                if (FindChild (layer, "MapShapefile") != null)
                    return " bound to a shapefile";
                if (FindChild (layer, "MapSpatialDataSet") != null)
                    return " bound to a dataset's spatial field";
                if (FindChild (layer, "MapSpatialDataRegion") != null)
                    return " bound to an embedded spatial data region";
                return string.Empty;
            }

            static string Rules (XmlElement layer, string rulesElementName)
            {
                var rules = FindChild (layer, rulesElementName);
                if (rules == null)
                    return string.Empty;

                var names = new List<string> ();
                foreach (var rule in Children (rules)) {
                    switch (rule.LocalName) {
                        case "MapColorRangeRule":
                            names.Add ("a colour-range rule");
                            break;
                        case "MapColorPaletteRule":
                            names.Add ("a colour-palette rule");
                            break;
                        case "MapCustomColorRule":
                            names.Add ("custom colours");
                            break;
                        case "MapSizeRule":
                            names.Add ("a size rule");
                            break;
                        case "MapMarkerRule":
                            names.Add ("a marker rule");
                            break;
                    }
                }
                return names.Count > 0 ? " with " + string.Join (" and ", names) : string.Empty;
            }
        }

        #endregion

        #region Tablix

        private static void NormalizeTablixes (XmlElement root, ReportLog rl, bool nativeTablix = false)
        {
            // Converting a Tablix clones its cell contents into the new Table, so a Tablix
            // nested inside another region re-enters the tree as an unconverted clone; repeat
            // until a scan finds nothing new. Refused conversions stay in the tree and are
            // tracked by reference so the loop terminates.
            var refused = new List<XmlElement> ();
            while (true) {
                // Materialised each pass: the loop replaces nodes, which would invalidate a live walk.
                var pending = new List<XmlElement> ();
                foreach (var tablix in FindDescendants (root, "Tablix")) {
                    if (!refused.Contains (tablix))
                        pending.Add (tablix);
                }
                if (pending.Count == 0)
                    return;

                foreach (var tablix in pending) {
                    if (nativeTablix && RunsNatively (tablix) != null) {
                        refused.Add (tablix);   // the engine runs it (Tablix or TablixPivot); a Tablix in its cells is looked at next pass
                        continue;
                    }
                    var table = TryConvertTablix (tablix, rl);
                    if (table != null)
                        tablix.ParentNode.ReplaceChild (table, tablix);
                    else
                        refused.Add (tablix);
                }
            }
        }

        /// <summary>
        /// The Tablix is the shape this rewrites into a Table: the shape the engine's Tablix runs
        /// natively. Decided on a copy, as the rewrite changes what it works on.
        /// </summary>
        internal static bool BecomesTable (XmlElement tablix)
            => NativeKind (tablix) == "Table";

        /// <summary>
        /// What this rewrites the Tablix into -- "Table", "List" or "Matrix" -- or null for a shape
        /// it refuses. The engine runs a Table shape as Tablix, and a Matrix or refused one as
        /// TablixPivot. Decided on a copy, as the rewrite changes what it works on.
        /// </summary>
        internal static string NativeKind (XmlElement tablix)
            => TryConvertTablix ((XmlElement) tablix.CloneNode (true), null)?.LocalName;

        /// <summary>
        /// Which class runs the Tablix natively: "Tablix" for the Table shape, "TablixPivot" for a
        /// pivot or a shape this refuses but whose hierarchies match its body; null when the
        /// normaliser handles it -- a List, or a Tablix too broken to lay out, which it reports.
        /// </summary>
        internal static string RunsNatively (XmlElement tablix)
        {
            switch (NativeKind (tablix)) {
                case "Table": return FlattensGroups (tablix) ? "TablixPivot" : "Tablix";
                case "Matrix": return "TablixPivot";
                case "List": return null;
                default: return HierarchiesMatchBody (tablix) ? "TablixPivot" : null;
            }
        }

        /// <summary>
        /// The Table this makes would lose row groups: they are not one chain, so the flat mapping
        /// puts their rows in the details, once per record. The pivot lays them out instead. So it
        /// does a group of only rows where the Table falls short of it: under labels, which the Table
        /// repeats for each instance inside the one they name; and around a data region, which its rows
        /// do not grow for.
        /// </summary>
        private static bool FlattensGroups (XmlElement tablix)
        {
            var hierarchy = FindChild (tablix, "TablixRowHierarchy");
            var top = FindChild (hierarchy, "TablixMembers");
            if (top == null || !HasExpressionGroup (top))
                return false;
            var rows = ChildrenNamed (FindChild (FindChild (tablix, "TablixBody"), "TablixRows"), "TablixRow");
            var plan = PlanGroupedRows (hierarchy, rows);
            if (plan == null)
                return true;
            while (plan.Inner != null)
                plan = plan.Inner;
            return plan.OnlyRows && (FindFirstDescendant (hierarchy, "TablixHeader") != null || rows.Exists (HoldsDataRegion));
        }

        private static bool HierarchiesMatchBody (XmlElement tablix)
        {
            var body = FindChild (tablix, "TablixBody");
            if (body == null)
                return false;
            int Leaves (string hierarchy)
            {
                var members = FindChild (FindChild (tablix, hierarchy), "TablixMembers");
                var count = 0;
                foreach (var member in ChildrenNamed (members, "TablixMember"))
                    count += LeafCount (member);
                return count;
            }
            var rows = ChildrenNamed (FindChild (body, "TablixRows"), "TablixRow").Count;
            var columns = ChildrenNamed (FindChild (body, "TablixColumns"), "TablixColumn").Count;
            return rows > 0 && columns > 0 && Leaves ("TablixRowHierarchy") == rows && Leaves ("TablixColumnHierarchy") == columns;
        }

        private static XmlElement TryConvertTablix (XmlElement tablix, ReportLog rl)
        {
            var name = tablix.GetAttribute ("Name");
            var body = FindChild (tablix, "TablixBody");
            if (body == null) {
                rl?.LogError (8, $"Tablix '{name}' has no TablixBody and was ignored.");
                return null;
            }

            // A row group's label column is not part of the body; Table has no such thing, so it
            // becomes ordinary leading columns first.
            // (A pivot keeps its row headers; they become Matrix row groupings.)
            if (!HasDynamicMembers (FindChild (tablix, "TablixColumnHierarchy")))
                HoistRowGroupHeaders (tablix);

            // One cell repeated per record or group is a List, not a one-column table.
            var list = TryConvertTablixToList (tablix);
            if (list != null)
                return list;

            // A dynamic column hierarchy pivots on data, which Table cannot express; that shape
            // is 2005's Matrix.
            if (HasDynamicMembers (FindChild (tablix, "TablixColumnHierarchy")))
                return TryConvertTablixToMatrix (tablix, rl);

            var rows = ChildrenNamed (FindChild (body, "TablixRows"), "TablixRow");
            var rowHierarchy = FindChild (tablix, "TablixRowHierarchy");

            // Row groups with expressions become TableGroups; any other shape falls through to
            // the flat header/detail/footer classification.
            var groupedPlan = PlanGroupedRows (rowHierarchy, rows);
            List<RowPlacement> placements = null;
            List<XmlElement> rowMembers = null;
            XmlElement detailsMember = null;
            if (groupedPlan == null) {
                placements = ClassifyRows (rowHierarchy, rows.Count, name, rl, out rowMembers, out detailsMember);
                if (placements == null)
                    return null;
                // The details group's Visibility is the Details' own, also where the group is its one row.
                rowMembers = rowMembers.ConvertAll (m => m == detailsMember ? null : m);
            }

            var doc = tablix.OwnerDocument;
            var ns = tablix.NamespaceURI;
            var table = doc.CreateElement ("Table", ns);

            if (!string.IsNullOrEmpty (name))
                table.SetAttribute ("Name", name);

            // Position, size, style, DataSetName, visibility: identical elements in both
            // versions. What 2008 spells differently is translated below, and what has no
            // Table counterpart is dropped here — copying it through only earns an "unknown
            // element" warning per report and loses it just the same.
            XmlElement sortExpressions = null;
            XmlElement pageBreak = null;
            var repeatHeaderRows = false;
            foreach (var child in Children (tablix)) {
                switch (child.LocalName) {
                    case "TablixBody":
                    case "TablixColumnHierarchy":
                    case "TablixRowHierarchy":
                    case "TablixCorner":
                        continue;
                    // Table does express these, under 2005 names.
                    case "SortExpressions":
                        sortExpressions = child;
                        continue;
                    case "PageBreak":
                        pageBreak = child;
                        continue;
                    case "RepeatRowHeaders":
                        repeatHeaderRows = XmlUtil.Boolean (child.InnerText, rl);
                        continue;
                    // Interactive only: frozen panes and repeated COLUMN headers describe a
                    // scrolling viewport, which paginated output does not have.
                    case "RepeatColumnHeaders":
                    case "FixedColumnHeaders":
                    case "FixedRowHeaders":
                        continue;
                    default:
                        table.AppendChild (child.CloneNode (true));
                        break;
                }
            }

            if (pageBreak != null)
                AppendPageBreak (table, doc, ns, pageBreak);

            table.AppendChild (BuildTableColumns (doc, ns, FindChild (body, "TablixColumns"), FindChild (tablix, "TablixColumnHierarchy")));

            if (groupedPlan != null) {
                AppendGroupedSections (table, doc, ns, rows, groupedPlan, repeatHeaderRows, sortExpressions);
                return table;
            }

            // RepeatRowHeaders is what makes column headings reappear after a page break; a
            // long report without it reads as unlabelled columns from page two onward.
            AppendSection (table, doc, ns, "Header", rows, placements, rowMembers, RowPlacement.Header,
                repeatOnNewPage: repeatHeaderRows);
            // 2008 hangs sorting off the details group or the data region, 2005 off the detail rows
            // it sorts. Untranslated, the detail order is whatever the query happened to return,
            // which is neither what the report asked for nor what SSRS shows.
            var detailSort = FindChild (detailsMember, "SortExpressions") ?? sortExpressions;
			AppendSection (table, doc, ns, "Details", rows, placements, rowMembers, RowPlacement.Detail,
				sorting: detailSort == null ? null : BuildSorting (doc, ns, detailSort));
			var detailsSection = FindChild (table, "Details");
			if (detailsSection != null && detailsMember != null) {
				var detailsGroup = FindChild (detailsMember, "Group");
				var variables = detailsGroup == null ? null : FindChild (detailsGroup, "Variables");
				if (variables != null)
					detailsSection.AppendChild (variables.CloneNode (true));
			}
			AppendDetailsVisibility (FindChild (table, "Details"), detailsMember);
            AppendSection (table, doc, ns, "Footer", rows, placements, rowMembers, RowPlacement.Footer);

            return table;
        }

        /// <summary>
        /// A Tablix that is one body cell, one static column and one row group is how 2008 spells a
        /// List: free-form content repeated once per record (or per group). Returns null for any
        /// other shape so the Table/Matrix mapping handles it. So it does for a group or column that
        /// can be hidden: a List has a Visibility for the whole of it only, and would print what the
        /// report hides. (A Table of one cell is saved with a member inside its group, so it is not
        /// taken for a List: see Rdl2008Exporter.)
        /// </summary>
        private static XmlElement TryConvertTablixToList (XmlElement tablix)
        {
            var body = FindChild (tablix, "TablixBody");
            var bodyRows = ChildrenNamed (FindChild (body, "TablixRows"), "TablixRow");
            if (ChildrenNamed (FindChild (body, "TablixColumns"), "TablixColumn").Count != 1 || bodyRows.Count != 1)
                return null;

            var cells = ChildrenNamed (FindChild (bodyRows[0], "TablixCells"), "TablixCell");
            if (cells.Count != 1)
                return null;

            // Columns must be a single static member: a group there is a pivot.
            var columnMembers = ChildrenNamed (FindChild (FindChild (tablix, "TablixColumnHierarchy"), "TablixMembers"), "TablixMember");
            if (columnMembers.Count > 1 || HasDynamicMembers (FindChild (tablix, "TablixColumnHierarchy")) || columnMembers.Exists (CanBeHidden))
                return null;

            // Rows must be exactly one member, itself the (leaf) group.
            var rowMembers = ChildrenNamed (FindChild (FindChild (tablix, "TablixRowHierarchy"), "TablixMembers"), "TablixMember");
            if (rowMembers.Count != 1)
                return null;
            var rowMember = rowMembers[0];
            var group = FindChild (rowMember, "Group");
            if (group == null || FindChild (rowMember, "TablixMembers") != null || FindChild (rowMember, "TablixHeader") != null
                || CanBeHidden (rowMember))
                return null;

            var doc = tablix.OwnerDocument;
            var ns = tablix.NamespaceURI;
            var list = doc.CreateElement ("List", ns);
            var name = tablix.GetAttribute ("Name");
            if (!string.IsNullOrEmpty (name))
                list.SetAttribute ("Name", name);

            // Position, size, style, DataSetName, visibility carry over unchanged. Tablix-only
            // vocabulary has no List counterpart.
            XmlElement tablixSort = null;
            XmlElement listPageBreak = null;
            foreach (var child in Children (tablix)) {
                switch (child.LocalName) {
                    case "TablixBody":
                    case "TablixColumnHierarchy":
                    case "TablixRowHierarchy":
                    case "TablixCorner":
                    case "RepeatColumnHeaders":
                    case "RepeatRowHeaders":
                    case "FixedColumnHeaders":
                    case "FixedRowHeaders":
                        continue;
                    case "PageBreak":
                        listPageBreak = child;
                        continue;
                    case "SortExpressions":
                        tablixSort = child;
                        continue;
                    default:
                        list.AppendChild (child.CloneNode (true));
                        break;
                }
            }

            // The cell's content. A lone Rectangle is the wrapper a List export adds around its
            // items; unwrapping it keeps a List -> Tablix -> List round trip stable.
            var items = doc.CreateElement ("ReportItems", ns);
            var contents = FindChild (cells[0], "CellContents");
            var contentItems = contents == null ? new List<XmlElement> () : Children (contents);
            contentItems.RemoveAll (c => !IsCellItem (c));
            if (contentItems.Count == 1 && contentItems[0].LocalName == "Rectangle" && IsPlainWrapper (contentItems[0])) {
                var wrapper = contentItems[0];
                var inner = FindChild (wrapper, "ReportItems");
                if (inner != null) {
                    foreach (var item in Children (inner))
                        items.AppendChild (item.CloneNode (true));
                }

                var wrapperStyle = FindChild (wrapper, "Style");
                if (wrapperStyle != null && FindChild (list, "Style") == null)
                    list.AppendChild (wrapperStyle.CloneNode (true));
            } else {
                foreach (var item in contentItems)
                    items.AppendChild (item.CloneNode (true));
            }
            if (items.ChildNodes.Count > 0)
                list.AppendChild (items);

            // Size falls back to the body cell when the Tablix itself carries none.
            if (FindChild (list, "Height") == null) {
                var h = FindChild (bodyRows[0], "Height");
                if (h != null)
                    list.AppendChild (h.CloneNode (true));
            }
            if (FindChild (list, "Width") == null) {
                var w = FindChild (FindChild (FindChild (body, "TablixColumns"), "TablixColumn"), "Width");
                if (w != null)
                    list.AppendChild (w.CloneNode (true));
            }

			// A group with no expressions is Details: List repeats per record without a Grouping.
			if (FindChild (group, "GroupExpressions") != null)
				list.AppendChild (BuildListGrouping (doc, ns, group));
			else {
				var variables = FindChild (group, "Variables");
				if (variables != null)
					list.AppendChild (variables.CloneNode (true));
			}

            var sort = FindChild (rowMember, "SortExpressions") ?? tablixSort;
            if (sort != null)
                list.AppendChild (BuildSorting (doc, ns, sort));

            // The Tablix's own break is the List region's, before or after all of it.
            if (listPageBreak != null)
                AppendPageBreak (list, doc, ns, listPageBreak);

            return list;
        }

        private static bool IsPlainWrapper (XmlElement rectangle)
        {
            foreach (var child in Children (rectangle)) {
                if (child.LocalName != "ReportItems" && child.LocalName != "KeepTogether" && child.LocalName != "Style")
                    return false;
            }

            return true;
        }

        /// <summary>BuildGrouping, with 2008's PageBreak translated to 2005's two flags.</summary>
        private static XmlElement BuildListGrouping (XmlDocument doc, string ns, XmlElement group)
        {
            var grouping = doc.CreateElement ("Grouping", ns);
            var name = group.GetAttribute ("Name");
            if (!string.IsNullOrEmpty (name))
                grouping.SetAttribute ("Name", name);

            foreach (var child in Children (group)) {
                if (child.LocalName != "PageBreak") {
                    grouping.AppendChild (child.CloneNode (true));
                    continue;
                }

                AppendPageBreak (grouping, doc, ns, child);
            }

            return grouping;
        }

        private static XmlElement CreateTextElement (XmlDocument doc, string ns, string name, string text)
        {
            var e = doc.CreateElement (name, ns);
            e.InnerText = text;
            return e;
        }

        /// <summary>
        /// One level of a grouped row hierarchy: the static rows above and below, and either a
        /// nested group or the detail rows.
        /// </summary>
        private sealed class RowLevel
        {
            internal List<int> Header = new List<int> ();
            internal List<int> Footer = new List<int> ();
            internal List<XmlElement> HeaderMembers = new List<XmlElement> ();
            internal XmlElement GroupMember;      // the member carrying a Group with expressions
            internal RowLevel Inner;              // that group's own level
            internal XmlElement DetailsMember;    // a Group without expressions, one per record; or with them, one per instance
            internal bool OnlyRows;               // the rows are all that the members of a group with expressions hold
            internal List<int> Details = new List<int> ();
            internal bool Body;                   // the group or the details has been seen
            internal Dictionary<int, XmlElement> Members = new Dictionary<int, XmlElement> ();   // the member each row came from
        }

        private static bool HasExpressionGroup (XmlElement members)
        {
            foreach (var member in ChildrenNamed (members, "TablixMember")) {
                var group = FindChild (member, "Group");
                if (group != null && FindChild (group, "GroupExpressions") != null)
                    return true;
                var nested = FindChild (member, "TablixMembers");
                if (nested != null && HasExpressionGroup (nested))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Plans a Table with TableGroups from a row hierarchy that is a single chain of groups:
        /// static rows, then one group (itself the same shape, or only rows, printed once per group
        /// instance) or the detail rows, then static rows. A static member with members of its own is a
        /// row-header level around those members (see HoistRowGroupHeaders), and a group that
        /// can never show may follow the body (SSRS renders adjacent groups in turn; a hidden one
        /// renders nothing). Returns null for anything else -- visible sibling groups, say -- so
        /// the caller falls back to the flat mapping rather than guessing.
        /// </summary>
        private static RowLevel PlanGroupedRows (XmlElement hierarchy, List<XmlElement> rows)
        {
            var top = FindChild (hierarchy, "TablixMembers");
            if (top == null || !HasExpressionGroup (top))
                return null;

            var next = 0;
            var level = new RowLevel ();
            return ParseMembers (top, rows, level, ref next) && next == rows.Count && HasExpressions (level.GroupMember ?? level.DetailsMember) ? level : null;
        }

        private static bool HasExpressions (XmlElement member)
            => FindChild (FindChild (member, "Group"), "GroupExpressions") != null;

        private static bool ParseMembers (XmlElement members, List<XmlElement> rows, RowLevel level, ref int next)
        {
            foreach (var member in ChildrenNamed (members, "TablixMember")) {
                var group = FindChild (member, "Group");
                var nested = FindChild (member, "TablixMembers");

                if (group == null) {
                    if (nested != null) {
                        // A row-header level: its label became a leading column, and the members
                        // it wraps belong to this level.
                        if (!ParseMembers (nested, rows, level, ref next))
                            return false;
                        continue;
                    }
                    level.Members[next] = member;
                    (level.Body ? level.Footer : level.Header).Add (next++);
                    if (!level.Body)
                        level.HeaderMembers.Add (member);
                    continue;
                }

                if (level.Body) {
                    // A second group beside the first. Table has no place for it; a hidden one
                    // (Day Sheet and List Invoices keep hidden per-record rows beside their
                    // summary group) renders nothing, so its rows are dropped.
                    if (!IsAlwaysHidden (member))
                        return false;
                    next += LeafCount (member);
                    continue;
                }
                level.Body = true;

                if (FindChild (group, "GroupExpressions") != null) {
                    var inner = new RowLevel ();
                    if (nested == null) {
                        // A group with no members is its one row: a header, if that holds a data region.
                        inner.Body = next < rows.Count && HoldsDataRegion (rows[next]);
                        inner.Members[next] = member;
                        inner.Header.Add (next++);
                    } else if (!ParseMembers (nested, rows, inner, ref next) || (!inner.Body && inner.Header.Count == 0)) {
                        return false;
                    }

                    inner.OnlyRows |= nested != null && !inner.Body;
                    if (inner.Body || (nested != null && SplitHeaderAndFooter (inner)) || inner.Header.Exists (i => i < rows.Count && HoldsDataRegion (rows[i]))) {
                        level.GroupMember = member;
                        level.Inner = inner;
                    } else {
                        // Rows printed once per instance: details with a grouping. (Not those with a
                        // data region, which details cannot hold: they are the group's header.)
                        level.OnlyRows = nested != null;
                        level.DetailsMember = member;
                        level.Details = inner.Header;
                        foreach (var row in inner.Members)
                            level.Members[row.Key] = row.Value;
                    }
                } else {
                    // Details: its own static children are the rows repeated per record.
                    level.DetailsMember = member;
                    if (nested == null) {
                        level.Members[next] = member;
                        level.Details.Add (next++);
                    } else {
                        foreach (var child in ChildrenNamed (nested, "TablixMember")) {
                            if (FindChild (child, "Group") != null || FindChild (child, "TablixMembers") != null)
                                return false;
                            level.Members[next] = child;
                            level.Details.Add (next++);
                        }
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// The rows of a group that holds nothing else are its header and footer where each says which
        /// side of the group's contents it is kept with, as a TableGroup's do when a Table without
        /// details is saved as a Tablix. False, and nothing moved, where any does not.
        /// </summary>
        private static bool SplitHeaderAndFooter (RowLevel level)
        {
            string KeptWith (XmlElement member) => FindChild (member, "KeepWithGroup")?.InnerText?.Trim ();

            var headers = level.HeaderMembers.FindIndex (m => KeptWith (m) != "After");
            if (headers < 0)
                return true;
            if (level.HeaderMembers.FindIndex (headers, m => KeptWith (m) != "Before") >= 0)
                return false;
            var footers = level.Header.Count - headers;
            level.Footer.AddRange (level.Header.GetRange (headers, footers));
            level.Header.RemoveRange (headers, footers);
            level.HeaderMembers.RemoveRange (headers, footers);
            return true;
        }

        internal static bool HoldsDataRegion (XmlElement row)
        {
            foreach (var region in new[] { "Tablix", "Table", "Matrix", "List", "Chart" })
                if (FindFirstDescendant (row, region) != null)
                    return true;
            return false;
        }

        /// <summary>Hidden with no toggle to show it: nothing the member owns ever renders.</summary>
        private static bool IsAlwaysHidden (XmlElement member)
        {
            var visibility = FindChild (member, "Visibility");
            return visibility != null
                && string.Equals (FindChild (visibility, "Hidden")?.InnerText?.Trim (), "true", StringComparison.OrdinalIgnoreCase)
                && FindChild (visibility, "ToggleItem") == null;
        }

        /// <summary>The member has a Visibility that hides it, or may: more than a plain Hidden of false.</summary>
        private static bool CanBeHidden (XmlElement member)
        {
            var visibility = FindChild (member, "Visibility");
            var hidden = FindChild (visibility, "Hidden")?.InnerText?.Trim ();
            return FindChild (visibility, "ToggleItem") != null
                || (!string.IsNullOrEmpty (hidden) && !string.Equals (hidden, "false", StringComparison.OrdinalIgnoreCase));
        }

        private static int LeafCount (XmlElement member)
        {
            var nested = FindChild (member, "TablixMembers");
            if (nested == null)
                return 1;
            var count = 0;
            foreach (var child in ChildrenNamed (nested, "TablixMember"))
                count += LeafCount (child);
            return count;
        }

        private static void AppendGroupedSections (XmlElement table, XmlDocument doc, string ns,
            List<XmlElement> rows, RowLevel top, bool repeatHeaderRows, XmlElement tablixSort)
        {
            XmlElement Section (string sectionName, RowLevel level, List<int> indexes, bool repeat)
            {
                if (indexes.Count == 0)
                    return null;

                var tableRows = doc.CreateElement ("TableRows", ns);
                var allRepeat = indexes.Count > 0;
                foreach (var i in indexes) {
                    level.Members.TryGetValue (i, out var member);
                    if (member == level.DetailsMember)
                        member = null;
                    var rowRepeats = RepeatsOnNewPage (member);
                    allRepeat &= rowRepeats;
                    var tableRow = BuildTableRow (doc, ns, rows[i], rowRepeats, KeepsWithGroupAfter (member));
                    // 2008 hangs a row's visibility (a hidden total) on its member. That of the details
                    // group is the Details' own, also where the group is its one row.
                    var visibility = member != null ? FindChild (member, "Visibility") : null;
                    if (visibility != null && FindChild (tableRow, "Visibility") == null)
                        tableRow.AppendChild (visibility.CloneNode (true));
                    tableRows.AppendChild (tableRow);
                }
                var section = doc.CreateElement (sectionName, ns);
                section.AppendChild (tableRows);
                if (repeat || allRepeat)
                    section.AppendChild (CreateTextElement (doc, ns, "RepeatOnNewPage", "true"));
                return section;
            }



            // Walk to the innermost level, which owns the detail rows.
            var groups = new List<RowLevel> ();
            for (var l = top; l != null; l = l.Inner)
                groups.Add (l);
            var innermost = groups[groups.Count - 1];

            var header = Section ("Header", top, top.Header, repeatHeaderRows);
            if (header != null)
                table.AppendChild (header);

            // A chain ending in a group's header or footer has no details: the table is its groups.
            // The Tablix's own sort is of the records, so not for details that are a group's instances.
            var hasGrouping = HasExpressions (innermost.DetailsMember);
            var detailSort = (innermost.DetailsMember == null ? null : FindChild (innermost.DetailsMember, "SortExpressions"))
                ?? (hasGrouping ? null : tablixSort);
			var details = Section ("Details", innermost, innermost.Details, false);
			if (details != null) {
				var detailsGroup = innermost.DetailsMember == null ? null : FindChild (innermost.DetailsMember, "Group");
				if (hasGrouping)
					details.AppendChild (BuildListGrouping (doc, ns, detailsGroup));
				else if (detailsGroup != null) {
					var variables = FindChild (detailsGroup, "Variables");
					if (variables != null)
						details.AppendChild (variables.CloneNode (true));
				}
                if (detailSort != null)
                    details.AppendChild (BuildSorting (doc, ns, detailSort));
                AppendDetailsVisibility (details, innermost.DetailsMember);
                table.AppendChild (details);
            }

            var footer = Section ("Footer", top, top.Footer, false);
            if (footer != null)
                table.AppendChild (footer);

            var tableGroups = doc.CreateElement ("TableGroups", ns);
            for (var l = top; l.GroupMember != null; l = l.Inner) {
                var tableGroup = doc.CreateElement ("TableGroup", ns);
                tableGroup.AppendChild (BuildListGrouping (doc, ns, FindChild (l.GroupMember, "Group")));

                var sort = FindChild (l.GroupMember, "SortExpressions");
                if (sort != null)
                    tableGroup.AppendChild (BuildSorting (doc, ns, sort));

                var visibility = FindChild (l.GroupMember, "Visibility");
                if (visibility != null)
                    tableGroup.AppendChild (visibility.CloneNode (true));

                // The group's own header and footer rows sit inside it, in the inner level.
                var gh = Section ("Header", l.Inner, l.Inner.Header, false);
                if (gh != null)
                    tableGroup.AppendChild (gh);
                var gf = Section ("Footer", l.Inner, l.Inner.Footer, false);
                if (gf != null)
                    tableGroup.AppendChild (gf);

                tableGroups.AppendChild (tableGroup);
            }
            if (tableGroups.HasChildNodes)
                table.AppendChild (tableGroups);
        }

        /// <summary>
        /// The details group hides a record as a whole, beside what each of its rows hides by itself:
        /// that is the Visibility of a Table's Details.
        /// </summary>
        private static void AppendDetailsVisibility (XmlElement details, XmlElement detailsMember)
        {
            var visibility = FindChild (detailsMember, "Visibility");
            if (visibility != null)
                details?.AppendChild (visibility.CloneNode (true));
        }

        /// <summary>
        /// Row groups in a Tablix keep their labels in a TablixHeader that sits to the left of the
        /// body, outside TablixColumns. A 2005 Table has only body columns, so each header level
        /// becomes a leading column: its contents go in the first row of the member's rows, and the
        /// other rows get a blank cell. (2005 has no row span, so the label is not merged down.)
        /// </summary>
        private static void HoistRowGroupHeaders (XmlElement tablix)
        {
            var body = FindChild (tablix, "TablixBody");
            var rows = ChildrenNamed (FindChild (body, "TablixRows"), "TablixRow");
            var hierarchy = FindChild (tablix, "TablixRowHierarchy");
            var top = FindChild (hierarchy, "TablixMembers");
            if (top == null || rows.Count == 0)
                return;

            var cells = new Dictionary<(int Row, int Column), XmlElement> ();
            var sizes = new Dictionary<int, string> ();
            var headerOwners = new List<XmlElement> ();
            var leaf = 0;
            var levels = 0;

            void Walk (XmlElement members, int column)
            {
                foreach (var member in ChildrenNamed (members, "TablixMember")) {
                    var header = FindChild (member, "TablixHeader");
                    var inner = column;
                    var firstLeaf = leaf;

                    if (header != null) {
                        headerOwners.Add (member);
                        if (!sizes.ContainsKey (column))
                            sizes[column] = FindChild (header, "Size")?.InnerText ?? "0in";
                        levels = Math.Max (levels, column + 1);
                        inner = column + 1;
                    }

                    var nested = FindChild (member, "TablixMembers");
                    if (nested != null)
                        Walk (nested, inner);
                    else
                        leaf++;

                    if (header != null)
                        cells[(firstLeaf, column)] = FindChild (header, "CellContents");
                }
            }

            Walk (top, 0);
            if (levels == 0 || leaf != rows.Count)
                return;     // nothing to hoist, or a layout this pass does not model

            var doc = tablix.OwnerDocument;
            var ns = tablix.NamespaceURI;

            var tablixColumns = FindChild (body, "TablixColumns");
            for (var c = levels - 1; c >= 0; c--) {
                var column = doc.CreateElement ("TablixColumn", ns);
                var width = doc.CreateElement ("Width", ns);
                width.InnerText = sizes.TryGetValue (c, out var size) ? size : "0in";
                column.AppendChild (width);
                tablixColumns.InsertBefore (column, tablixColumns.FirstChild);
            }

            for (var r = 0; r < rows.Count; r++) {
                var tablixCells = FindChild (rows[r], "TablixCells");
                for (var c = levels - 1; c >= 0; c--) {
                    var cell = doc.CreateElement ("TablixCell", ns);
                    var contents = cells.TryGetValue ((r, c), out var source) && source != null
                        ? (XmlElement) source.CloneNode (true)
                        : doc.CreateElement ("CellContents", ns);
                    cell.AppendChild (contents);
                    tablixCells.InsertBefore (cell, tablixCells.FirstChild);
                }
            }

            // The column hierarchy must still describe every body column.
            var columnHierarchy = FindChild (tablix, "TablixColumnHierarchy");
            if (columnHierarchy == null) {
                columnHierarchy = doc.CreateElement ("TablixColumnHierarchy", ns);
                tablix.InsertAfter (columnHierarchy, FindChild (tablix, "TablixBody"));
            }
            var columnMembers = FindChild (columnHierarchy, "TablixMembers");
            if (columnMembers == null) {
                columnMembers = doc.CreateElement ("TablixMembers", ns);
                columnHierarchy.AppendChild (columnMembers);
            }
            for (var c = 0; c < levels; c++)
                columnMembers.InsertBefore (doc.CreateElement ("TablixMember", ns), columnMembers.FirstChild);

            foreach (var owner in headerOwners) {
                var header = FindChild (owner, "TablixHeader");
                if (header != null)
                    owner.RemoveChild (header);
            }
        }

        private enum RowPlacement { Header, Detail, Footer }

        /// <summary>
        /// Walks the row hierarchy and decides, for each Tablix row, whether it belongs in the
        /// table's header, detail or footer section.
        /// </summary>
        /// <remarks>
        /// Leaf members correspond to rows one-for-one, in document order. Anything inside a group
        /// repeats per record and so is detail -- which is what makes a "card" layout work, where
        /// a Details group nests a stack of static rows. Static members outside any group are
        /// header before the detail rows and footer after them. detailsMember is the details group
        /// that holds every detail row, or null where they are not all one group's.
        /// </remarks>
        private static List<RowPlacement> ClassifyRows (XmlElement hierarchy, int rowCount, string tablixName, ReportLog rl,
            out List<XmlElement> members, out XmlElement detailsMember)
        {
            var placements = new List<RowPlacement> ();
            var leafMembers = new List<XmlElement> ();
            var seenDetail = false;
            XmlElement details = null;

            void Walk (XmlElement memberList, bool insideGroup)
            {
                foreach (var member in ChildrenNamed (memberList, "TablixMember")) {
                    var group = FindChild (member, "Group");
                    var nested = FindChild (member, "TablixMembers");
                    var inGroup = insideGroup || group != null;
                    if (group != null && FindChild (group, "GroupExpressions") == null)
                        details ??= member;

                    if (nested != null) {
                        Walk (nested, inGroup);
                        continue;
                    }

                    leafMembers.Add (member);
                    if (inGroup) {
                        placements.Add (RowPlacement.Detail);
                        seenDetail = true;
                    } else {
                        placements.Add (seenDetail ? RowPlacement.Footer : RowPlacement.Header);
                    }
                }
            }

            var top = FindChild (hierarchy, "TablixMembers");
            if (top != null)
                Walk (top, false);

            if (placements.Count != rowCount) {
                // A mismatch means a shape this pass does not model (adjacent groups, recursive
                // members). Guessing would silently reorder the report, so refuse.
                rl?.LogError (8, $"Tablix '{tablixName}' has {rowCount} row(s) but {placements.Count} " +
                    "row hierarchy leaf member(s); its layout is not supported yet and it was ignored.");
                members = null;
                detailsMember = null;
                return null;
            }

            members = leafMembers;
            detailsMember = details != null && LeafCount (details) == placements.FindAll (p => p == RowPlacement.Detail).Count
                ? details : null;
            return placements;
        }

        private static bool HasDynamicMembers (XmlElement hierarchy)
        {
            var members = FindChild (hierarchy, "TablixMembers");
            if (members == null)
                return false;

            foreach (var member in ChildrenNamed (members, "TablixMember")) {
                if (FindChild (member, "Group") != null)
                    return true;

                if (HasDynamicMembers (member))
                    return true;
            }

            return false;
        }

        private static XmlElement BuildTableColumns (XmlDocument doc, string ns, XmlElement tablixColumns,
            XmlElement columnHierarchy = null)
        {
            var columns = doc.CreateElement ("TableColumns", ns);
            // 2008 hangs a column's Visibility on its hierarchy member, 2005 on the column.
            var members = ChildrenNamed (FindChild (columnHierarchy, "TablixMembers"), "TablixMember");
            var index = 0;

            foreach (var tablixColumn in ChildrenNamed (tablixColumns, "TablixColumn")) {
                var column = doc.CreateElement ("TableColumn", ns);

                foreach (var child in Children (tablixColumn))
                    column.AppendChild (child.CloneNode (true));

                var visibility = index < members.Count ? FindChild (members[index], "Visibility") : null;
                if (visibility != null && FindChild (column, "Visibility") == null)
                    column.AppendChild (visibility.CloneNode (true));
                index++;

                columns.AppendChild (column);
            }

            return columns;
        }

        private static void AppendSection (XmlElement table, XmlDocument doc, string ns, string sectionName,
            List<XmlElement> rows, List<RowPlacement> placements, List<XmlElement> members, RowPlacement wanted,
            bool repeatOnNewPage = false, XmlElement sorting = null)
        {
            var tableRows = doc.CreateElement ("TableRows", ns);
            var any = false;
            var allRepeat = wanted == RowPlacement.Header;

            for (var i = 0; i < rows.Count; i++) {
                if (placements[i] != wanted)
                    continue;

                var member = i < members?.Count ? members[i] : null;
                var rowRepeats = RepeatsOnNewPage (member);
                allRepeat &= rowRepeats;
                var tableRow = BuildTableRow (doc, ns, rows[i], rowRepeats, KeepsWithGroupAfter (member));
                // 2008 hangs a static row's visibility (e.g. an optional label/value row hidden
                // when its parameter is empty) on its TablixRowHierarchy member, not on the
                // TablixRow itself -- that element isn't part of the 2008 schema (issue #543).
                var visibility = member != null ? FindChild (member, "Visibility") : null;
                if (visibility != null && FindChild (tableRow, "Visibility") == null)
                    tableRow.AppendChild (visibility.CloneNode (true));
                tableRows.AppendChild (tableRow);
                any = true;
            }

            if (!any)
                return;

            var section = doc.CreateElement (sectionName, ns);
            section.AppendChild (tableRows);
            if (repeatOnNewPage || allRepeat) {
                var repeat = doc.CreateElement ("RepeatOnNewPage", ns);
                repeat.InnerText = "true";
                section.AppendChild (repeat);
            }
            if (sorting != null)
                section.AppendChild (sorting);
            table.AppendChild (section);
        }

        /// <summary>
        /// 2008's PageBreak/BreakLocation to the 2005 pair of booleans. "StartAndEnd" sets
        /// both; "None" sets neither, and is worth honouring rather than assuming the element's
        /// presence means a break was wanted.
        /// </summary>
        private static void AppendPageBreak (XmlElement table, XmlDocument doc, string ns, XmlElement pageBreak)
        {
            var location = FindChild (pageBreak, "BreakLocation")?.InnerText?.Trim();
            var atStart = string.Equals (location, "Start", StringComparison.OrdinalIgnoreCase)
                || string.Equals (location, "StartAndEnd", StringComparison.OrdinalIgnoreCase);
            var between = string.Equals (location, "Between", StringComparison.OrdinalIgnoreCase);
            var atEnd = string.Equals (location, "End", StringComparison.OrdinalIgnoreCase)
                || string.Equals (location, "StartAndEnd", StringComparison.OrdinalIgnoreCase)
                || between;     // between a group's instances: after each, the engine leaving out the last

            if (atStart) {
                var start = doc.CreateElement ("PageBreakAtStart", ns);
                start.InnerText = "true";
                table.AppendChild (start);
            }
            if (atEnd) {
                var end = doc.CreateElement ("PageBreakAtEnd", ns);
                end.InnerText = "true";
                table.AppendChild (end);
            }

            // The flags are the location alone. Where the break says more -- Disabled,
            // ResetPageNumber, or Between -- the element goes along too: the engine reads it, and
            // the exporter writes it back with its location taken from the flags.
            if (between || Children (pageBreak).Exists (c => c.LocalName != "BreakLocation"))
                table.AppendChild (pageBreak.CloneNode (true));
        }

		private static bool RepeatsOnNewPage (XmlElement member)
            => string.Equals (FindChild (member, "RepeatOnNewPage")?.InnerText?.Trim (), "true", StringComparison.OrdinalIgnoreCase);

        private static bool KeepsWithGroupAfter (XmlElement member)
            => string.Equals (FindChild (member, "KeepWithGroup")?.InnerText?.Trim (), "After", StringComparison.Ordinal);

        private static XmlElement BuildTableRow (XmlDocument doc, string ns, XmlElement tablixRow, bool repeatOnNewPage = false, bool keepWithGroupAfter = false)
        {
            var row = doc.CreateElement ("TableRow", ns);
            if (repeatOnNewPage)
                row.SetAttribute ("RepeatOnNewPage", "true");
            if (keepWithGroupAfter)
                row.SetAttribute ("KeepWithGroup", "After");
            var cells = doc.CreateElement ("TableCells", ns);

            foreach (var tablixCell in ChildrenNamed (FindChild (tablixRow, "TablixCells"), "TablixCell")) {
                var contents = FindChild (tablixCell, "CellContents");

                // A TablixCell with no CellContents at all is the placeholder for a position
                // already covered by an earlier cell's ColSpan. 2008 keeps those to make the grid
                // rectangular; 2005 omits them, and emitting one here would overrun the column
                // count. An empty-but-present CellContents is a genuinely blank cell, handled below.
                if (contents == null)
                    continue;

                var cell = doc.CreateElement ("TableCell", ns);
                var items = doc.CreateElement ("ReportItems", ns);

                foreach (var child in Children (contents)) {
                    // CellContents carries ColSpan alongside the item; 2005 puts it on the cell.
                    if (child.LocalName == "ColSpan" || child.LocalName == "RowSpan") {
                        cell.AppendChild (child.CloneNode (true));
                        continue;
                    }
                    if (!IsCellItem (child))
                        continue;

                    items.AppendChild (child.CloneNode (true));
                }

                // A 2005 TableCell must hold exactly one report item. 2008 allows an empty cell
                // (spanned-over or just blank) and, in principle, several items; a Rectangle is
                // the 2005 way to say "one item that contains these".
                if (items.ChildNodes.Count == 0)
                    items.AppendChild (BuildEmptyTextbox (doc, ns));
                else if (items.ChildNodes.Count > 1)
                    items = WrapInRectangle (doc, ns, items);

                cell.AppendChild (items);
                cells.AppendChild (cell);
            }

            row.AppendChild (cells);

            var height = FindChild (tablixRow, "Height");
            if (height != null)
                row.AppendChild (height.CloneNode (true));

            var visibility = FindChild (tablixRow, "Visibility");
            if (visibility != null)
                row.AppendChild (visibility.CloneNode (true));

            return row;
        }

        private static int _generatedNameCounter;

        /// <summary>Placeholder for a cell 2008 left empty but 2005 requires an item in.</summary>
        private static XmlElement BuildEmptyTextbox (XmlDocument doc, string ns)
        {
            var textbox = doc.CreateElement ("Textbox", ns);
            textbox.SetAttribute ("Name", "RdlNormalizedEmpty" + System.Threading.Interlocked.Increment(ref _generatedNameCounter));

            var value = doc.CreateElement ("Value", ns);
            value.InnerText = string.Empty;
            textbox.AppendChild (value);

            return textbox;
        }

        private static XmlElement WrapInRectangle (XmlDocument doc, string ns, XmlElement items)
        {
            var rectangle = doc.CreateElement ("Rectangle", ns);
            rectangle.SetAttribute ("Name", "RdlNormalizedGroup" + System.Threading.Interlocked.Increment(ref _generatedNameCounter));
            rectangle.AppendChild (items);

            var wrapper = doc.CreateElement ("ReportItems", ns);
            wrapper.AppendChild (rectangle);

            return wrapper;
        }

        #endregion

        #region Matrix

        /// <summary>
        /// One level of a Tablix hierarchy read for Matrix conversion: either a single grouped
        /// member (a dynamic level) or a run of leaf static members (the innermost level).
        /// </summary>
        private sealed class AxisLevel
        {
            internal XmlElement Dynamic;
            internal List<XmlElement> Statics;
            internal XmlElement Subtotal;   // a headed static leaf beside the group: its total
        }

        /// <summary>
        /// Converts a Tablix with a dynamic column hierarchy into a 2005 Matrix. The Matrix model
        /// only expresses "regular" pivots -- uniform grouping levels with at most one static leaf
        /// level per axis -- so ragged hierarchies (subtotal siblings, adjacent groups, stacked
        /// static headers) are refused loudly rather than converted approximately.
        /// </summary>
        private static XmlElement TryConvertTablixToMatrix (XmlElement tablix, ReportLog rl)
        {
            var name = tablix.GetAttribute ("Name");
            var body = FindChild (tablix, "TablixBody");
            var columnHierarchy = FindChild (tablix, "TablixColumnHierarchy");

            // Sibling column groups (Year columns beside Region columns, say) become column sets
            // laid out side by side; anything else is a single set.
            var topColumns = ChildrenNamed (FindChild (columnHierarchy, "TablixMembers"), "TablixMember");
            var siblingGroups = topColumns.Count > 1 && topColumns.TrueForAll (m => FindChild (m, "Group") != null);
            var memberSets = new List<List<XmlElement>> ();
            if (siblingGroups)
                topColumns.ForEach (m => memberSets.Add (new List<XmlElement> { m }));
            else
                memberSets.Add (topColumns);

            var sets = new List<(List<AxisLevel> Levels, (int Total, int Start, int Count) Range)> ();
            var leavesBefore = 0;
            foreach (var members in memberSets) {
                var levels = ReadAxisLevelsOf (members, "column", name, rl);
                if (levels == null)
                    return null;
                TrimBareLeafLevel (levels);
                var range = LeafRangeOf (members);
                sets.Add ((levels, (range.Total, leavesBefore + range.Start, range.Count)));
                leavesBefore += range.Total;
            }

            // Sibling row groups likewise become row sets stacked one below the other. The engine
            // cannot cross sibling row groups with sibling column groups, so that is refused.
            var topRows = ChildrenNamed (FindChild (FindChild (tablix, "TablixRowHierarchy"), "TablixMembers"), "TablixMember");
            var siblingRowGroups = topRows.Count > 1 && topRows.TrueForAll (m => FindChild (m, "Group") != null);
            if (siblingRowGroups && sets.Count > 1) {
                rl?.LogError (8, $"Tablix '{name}' has sibling groups on both its row and column hierarchies; " +
                    "this pivot layout is not supported yet and the region was ignored.");
                return null;
            }
            var rowMemberSets = new List<List<XmlElement>> ();
            if (siblingRowGroups)
                topRows.ForEach (m => rowMemberSets.Add (new List<XmlElement> { m }));
            else
                rowMemberSets.Add (topRows);

            var rowSets = new List<(List<AxisLevel> Levels, (int Total, int Start, int Count) Range)> ();
            var rowLeavesBefore = 0;
            foreach (var members in rowMemberSets) {
                var levels = ReadAxisLevelsOf (members, "row", name, rl);
                if (levels == null)
                    return null;
                TrimBareLeafLevel (levels);
                var range = LeafRangeOf (members);
                rowSets.Add ((levels, (range.Total, rowLeavesBefore + range.Start, range.Count)));
                rowLeavesBefore += range.Total;
            }

            var allBodyColumns = ChildrenNamed (FindChild (body, "TablixColumns"), "TablixColumn");
            var allBodyRows = ChildrenNamed (FindChild (body, "TablixRows"), "TablixRow");

            // Subtotals add body rows and columns beyond the detail ones; the Matrix repeats its one
            // cell template, so only the detail range is kept.
            var columnsMatch = allBodyColumns.Count == leavesBefore;
            foreach (var set in sets)
                columnsMatch &= set.Range.Count == LeafCount (set.Levels);
            var rowsMatch = allBodyRows.Count == rowLeavesBefore;
            foreach (var set in rowSets)
                rowsMatch &= set.Range.Count == LeafCount (set.Levels);
            if (!columnsMatch || !rowsMatch) {
                rl?.LogError (8, $"Tablix '{name}' has a {allBodyRows.Count}x{allBodyColumns.Count} body but its " +
                    $"hierarchies describe {rowLeavesBefore}x{leavesBefore} leaf cell(s); " +
                    "this pivot layout is not supported yet and the region was ignored.");
                return null;
            }

            // Matrix cells cannot span, and a placeholder for a spanned-over position would shift
            // every later cell in its row.
            foreach (var rowSet in rowSets) {
                foreach (var bodyRow in allBodyRows.GetRange (rowSet.Range.Start, rowSet.Range.Count)) {
                    var rowCells = ChildrenNamed (FindChild (bodyRow, "TablixCells"), "TablixCell");
                    foreach (var set in sets) {
                        foreach (var cell in rowCells.GetRange (set.Range.Start, set.Range.Count)) {
                            if (FindChild (cell, "CellContents") == null) {
                                rl?.LogError (8, $"Tablix '{name}' has merged (spanned) cells in its pivot body; " +
                                    "this layout is not supported yet and the region was ignored.");
                                return null;
                            }
                        }
                    }
                }
            }

            // The Matrix repeats the detail cell for its totals, so a total's own formatting is carried
            // by InScope() expressions on that one cell.
            if (sets.Count == 1 && rowSets.Count == 1) {
                PreserveSubtotalFormatting (tablix.OwnerDocument, tablix.NamespaceURI, allBodyRows, allBodyColumns,
                    ChildrenNamed (FindChild (FindChild (tablix, "TablixRowHierarchy"), "TablixMembers"), "TablixMember"),
                    topColumns, rowSets[0].Levels, sets[0].Levels);
            }

            var doc = tablix.OwnerDocument;
            var ns = tablix.NamespaceURI;
            var matrix = doc.CreateElement ("Matrix", ns);

            if (!string.IsNullOrEmpty (name))
                matrix.SetAttribute ("Name", name);

            // A 2005 Matrix always repeats its row headers on the pages across; a Tablix only when asked.
            var repeatRowHeaders = doc.CreateElement ("RepeatRowHeaders", ns);
            repeatRowHeaders.InnerText = FindChild (tablix, "RepeatRowHeaders")?.InnerText ?? "false";
            matrix.AppendChild (repeatRowHeaders);

            foreach (var child in Children (tablix)) {
                switch (child.LocalName) {
                    case "TablixBody":
                    case "TablixColumnHierarchy":
                    case "TablixRowHierarchy":
                    case "TablixCorner":
                    // Pagination hints with no Matrix counterpart; dropping them silently beats a
                    // per-report "unknown element" warning for each.
                    case "RepeatColumnHeaders":
                    case "RepeatRowHeaders":
                    case "FixedColumnHeaders":
                    case "FixedRowHeaders":
                        continue;
                    default:
                        matrix.AppendChild (child.CloneNode (true));
                        break;
                }
            }

            // The corner is sized across the deepest set of column headers.
            var deepest = sets[0].Levels;
            foreach (var set in sets) {
                if (set.Levels.Count > deepest.Count)
                    deepest = set.Levels;
            }
            var deepestRows = rowSets[0].Levels;
            foreach (var set in rowSets) {
                if (set.Levels.Count > deepestRows.Count)
                    deepestRows = set.Levels;
            }
            var corner = BuildCorner (doc, ns, FindChild (tablix, "TablixCorner"), deepestRows, deepest, rl, name);
            if (corner != null)
                matrix.AppendChild (corner);

            List<XmlElement> RowsOf ((int Total, int Start, int Count) range) => allBodyRows.GetRange (range.Start, range.Count);

            matrix.AppendChild (BuildGroupings (doc, ns, sets[0].Levels, isColumnAxis: true));
            matrix.AppendChild (BuildGroupings (doc, ns, rowSets[0].Levels, isColumnAxis: false));
            matrix.AppendChild (BuildMatrixRows (doc, ns, RowsOf (rowSets[0].Range), sets[0].Range));
            matrix.AppendChild (BuildMatrixColumns (doc, ns, allBodyColumns, sets[0].Range));

            // Later column sets travel as fyi:ColumnSet; the engine builds each and lays them beside the first.
            for (var i = 1; i < sets.Count; i++) {
                var columnSet = doc.CreateElement ("fyi", "ColumnSet", EngineNamespace);
                columnSet.AppendChild (BuildGroupings (doc, ns, sets[i].Levels, isColumnAxis: true));
                columnSet.AppendChild (BuildMatrixRows (doc, ns, RowsOf (rowSets[0].Range), sets[i].Range));
                columnSet.AppendChild (BuildMatrixColumns (doc, ns, allBodyColumns, sets[i].Range));
                matrix.AppendChild (columnSet);
            }

            // Later row sets travel as fyi:RowSet and are stacked below the first.
            for (var i = 1; i < rowSets.Count; i++) {
                var rowSet = doc.CreateElement ("fyi", "RowSet", EngineNamespace);
                rowSet.AppendChild (BuildGroupings (doc, ns, rowSets[i].Levels, isColumnAxis: false));
                rowSet.AppendChild (BuildMatrixRows (doc, ns, RowsOf (rowSets[i].Range), sets[0].Range));
                matrix.AppendChild (rowSet);
            }

            return matrix;
        }

        private const string EngineNamespace = "http://www.fyireporting.com/schemas";

        private static XmlElement BuildMatrixRows (XmlDocument doc, string ns, List<XmlElement> bodyRows, (int Total, int Start, int Count) range)
        {
            var matrixRows = doc.CreateElement ("MatrixRows", ns);
            foreach (var bodyRow in bodyRows) {
                var matrixRow = doc.CreateElement ("MatrixRow", ns);

                var height = FindChild (bodyRow, "Height");
                if (height != null)
                    matrixRow.AppendChild (height.CloneNode (true));

                var matrixCells = doc.CreateElement ("MatrixCells", ns);
                var rowCells = ChildrenNamed (FindChild (bodyRow, "TablixCells"), "TablixCell");
                foreach (var cell in rowCells.GetRange (range.Start, range.Count)) {
                    var matrixCell = doc.CreateElement ("MatrixCell", ns);
                    matrixCell.AppendChild (BuildSingleItem (doc, ns, FindChild (cell, "CellContents")));
                    matrixCells.AppendChild (matrixCell);
                }

                matrixRow.AppendChild (matrixCells);
                matrixRows.AppendChild (matrixRow);
            }
            return matrixRows;
        }

        private static XmlElement BuildMatrixColumns (XmlDocument doc, string ns, List<XmlElement> bodyColumns, (int Total, int Start, int Count) range)
        {
            var matrixColumns = doc.CreateElement ("MatrixColumns", ns);
            foreach (var bodyColumn in bodyColumns.GetRange (range.Start, range.Count)) {
                var matrixColumn = doc.CreateElement ("MatrixColumn", ns);

                var width = FindChild (bodyColumn, "Width");
                if (width != null)
                    matrixColumn.AppendChild (width.CloneNode (true));

                matrixColumns.AppendChild (matrixColumn);
            }
            return matrixColumns;
        }

        /// <summary>
        /// Reads a Tablix hierarchy as a list of uniform levels, or refuses (null) when the tree
        /// is ragged. Each level is either exactly one grouped member, or -- only at the innermost
        /// level -- a run of leaf static members.
        /// </summary>
        private static List<AxisLevel> ReadAxisLevels (XmlElement hierarchy, string axis, string tablixName, ReportLog rl)
        {
            var top = FindChild (hierarchy, "TablixMembers");
            return ReadAxisLevelsOf (top == null ? new List<XmlElement> () : ChildrenNamed (top, "TablixMember"), axis, tablixName, rl);
        }

        private static List<AxisLevel> ReadAxisLevelsOf (List<XmlElement> members, string axis, string tablixName, ReportLog rl)
        {
            var levels = new List<AxisLevel> ();

            while (members.Count > 0) {
                var allLeafStatic = true;
                foreach (var member in members) {
                    if (FindChild (member, "Group") != null || FindChild (member, "TablixMembers") != null) {
                        allLeafStatic = false;
                        break;
                    }
                }

                if (allLeafStatic) {
                    levels.Add (new AxisLevel { Statics = members });
                    return levels;
                }

                // One group plus one headed static leaf is a subtotal, which 2005 expresses as the
                // group's Subtotal element.
                var groups = members.FindAll (m => FindChild (m, "Group") != null);
                var statics = members.FindAll (m => FindChild (m, "Group") == null);
                if (members.Count == 2 && groups.Count == 1 && statics[0].SelectSingleNode ("*[local-name()='TablixMembers']") == null
                    && FindChild (statics[0], "TablixHeader") != null) {
                    levels.Add (new AxisLevel { Dynamic = groups[0], Subtotal = statics[0] });
                    var groupNested = FindChild (groups[0], "TablixMembers");
                    members = groupNested == null ? new List<XmlElement> () : ChildrenNamed (groupNested, "TablixMember");
                    continue;
                }

                if (members.Count != 1) {
                    // Grouped siblings are adjacent pivots, which have no uniform-level Matrix
                    // equivalent; converting without them would silently drop rows or columns.
                    rl?.LogError (8, $"Tablix '{tablixName}' mixes grouped and static members on its {axis} " +
                        "hierarchy (adjacent groups or stacked headers); this pivot layout is not supported yet " +
                        "and the region was ignored.");
                    return null;
                }

                var only = members[0];
                if (FindChild (only, "Group") == null) {
                    // A labelled static member with members inside it is a one-member static level
                    // above the rest (a heading over the pivot); 2005 spells it StaticColumns/StaticRows.
                    if (FindChild (only, "TablixHeader") != null && FindChild (only, "TablixMembers") != null) {
                        levels.Add (new AxisLevel { Statics = new List<XmlElement> { only } });
                        members = ChildrenNamed (FindChild (only, "TablixMembers"), "TablixMember");
                        continue;
                    }

                    rl?.LogError (8, $"Tablix '{tablixName}' has an unlabelled static member holding others on its {axis} " +
                        "hierarchy; this pivot layout is not supported yet and the region was ignored.");
                    return null;
                }

                levels.Add (new AxisLevel { Dynamic = only });

                var nested = FindChild (only, "TablixMembers");
                members = nested == null ? new List<XmlElement> () : ChildrenNamed (nested, "TablixMember");
            }

            return levels;
        }

        /// <summary>
        /// A single headerless static leaf under a group is just the 2008 way of writing "one body
        /// cell"; the level carries nothing a Matrix needs to model.
        /// </summary>
        private static void TrimBareLeafLevel (List<AxisLevel> levels)
        {
            if (levels.Count < 2)
                return;

            var last = levels[levels.Count - 1];
            if (last.Statics != null && last.Statics.Count == 1 && FindChild (last.Statics[0], "TablixHeader") == null)
                levels.RemoveAt (levels.Count - 1);
        }

        /// <summary>
        /// Leaves of a hierarchy in document order, and the contiguous run of them that holds detail
        /// cells -- the path through the groups, as opposed to subtotal leaves beside it.
        /// </summary>
        private static (int Total, int Start, int Count) LeafRange (XmlElement hierarchy)
        {
            var top = FindChild (hierarchy, "TablixMembers");
            return top == null ? (1, 0, 1) : LeafRangeOf (ChildrenNamed (top, "TablixMember"));
        }

        /// <summary>
        /// What each body leaf of a hierarchy is, in order: 0 for a detail leaf, or L for the subtotal of
        /// the group at level L (1 = outermost) -- a static leaf sitting beside a group.
        /// </summary>
        private static List<int> LeafKinds (List<XmlElement> members, int depth)
        {
            var kinds = new List<int> ();
            var hasGroup = members.Exists (m => FindChild (m, "Group") != null);
            foreach (var member in members) {
                var isGroup = FindChild (member, "Group") != null;
                var nested = FindChild (member, "TablixMembers");
                if (nested != null)
                    kinds.AddRange (LeafKinds (ChildrenNamed (nested, "TablixMember"), isGroup ? depth + 1 : depth));
                else
                    kinds.Add (hasGroup && !isGroup ? depth + 1 : 0);
            }
            return kinds;
        }

        // Values assumed for a style property a cell does not set, so that a total which sets it and a
        // detail cell which does not can still be told apart. A property not listed is left alone.
        private static readonly Dictionary<string, string> StyleDefaults = new Dictionary<string, string> (StringComparer.Ordinal)
        {
            ["FontWeight"] = "Normal", ["FontStyle"] = "Normal", ["TextDecoration"] = "None",
            ["BackgroundColor"] = "Transparent", ["Color"] = "Black", ["FontSize"] = "10pt", ["TextAlign"] = "General",
        };

        private static void PreserveSubtotalFormatting (XmlDocument doc, string ns, List<XmlElement> bodyRows,
            List<XmlElement> bodyColumns, List<XmlElement> rowMembers, List<XmlElement> columnMembers,
            List<AxisLevel> rowLevels, List<AxisLevel> columnLevels)
        {
            var rowKinds = LeafKinds (rowMembers, 0);
            var columnKinds = LeafKinds (columnMembers, 0);
            if (rowKinds.Count != bodyRows.Count || columnKinds.Count != bodyColumns.Count)
                return;
            if (rowKinds.FindAll (k => k == 0).Count != 1 || columnKinds.FindAll (k => k == 0).Count != 1)
                return;     // several detail cells: the totals cannot be told from them by InScope alone

            string[] GroupNames (List<AxisLevel> levels)
            {
                var names = new List<string> ();
                foreach (var level in levels) {
                    if (level.Dynamic != null)
                        names.Add (FindChild (level.Dynamic, "Group").GetAttribute ("Name"));
                }
                return names.ToArray ();
            }
            var rowGroups = GroupNames (rowLevels);
            var columnGroups = GroupNames (columnLevels);
            if (rowKinds.Exists (k => k > rowGroups.Length) || columnKinds.Exists (k => k > columnGroups.Length))
                return;
            if (Array.Exists (rowGroups, string.IsNullOrEmpty) || Array.Exists (columnGroups, string.IsNullOrEmpty))
                return;     // InScope names a group, so each needs a name

            XmlElement BoxAt (int row, int column)
            {
                var cell = ChildrenNamed (FindChild (bodyRows[row], "TablixCells"), "TablixCell")[column];
                var contents = FindChild (cell, "CellContents");
                return contents == null ? null : ChildrenNamed (contents, "Textbox").Find (_ => true);
            }

            Dictionary<string, string> StyleOf (XmlElement box)
            {
                var map = new Dictionary<string, string> (StringComparer.Ordinal);
                foreach (var property in Children (FindChild (box, "Style"))) {
                    if (property.ChildNodes.Count == 1 && property.FirstChild is XmlText)
                        map[property.LocalName] = property.InnerText;
                }
                return map;
            }

            // The condition that is true exactly for cells of this kind on one axis.
            string Condition (int kind, string[] groups)
            {
                if (groups.Length == 0)
                    return "True";
                if (kind == 0)
                    return $"InScope(\"{groups[groups.Length - 1]}\")";
                var parts = new List<string> ();
                if (kind > 1)
                    parts.Add ($"InScope(\"{groups[kind - 2]}\")");
                parts.Add ($"Not InScope(\"{groups[kind - 1]}\")");
                return string.Join (" And ", parts);
            }

            string Value (string text)
                => Expression.IsExpression (text) ? "(" + text.TrimStart ().Substring (1) + ")" : "\"" + text.Replace ("\"", "\"\"") + "\"";

            var detailBox = BoxAt (rowKinds.IndexOf (0), columnKinds.IndexOf (0));
            if (detailBox == null)
                return;
            var detail = StyleOf (detailBox);

            var variants = new List<(string Condition, Dictionary<string, string> Style)> ();
            for (var r = 0; r < bodyRows.Count; r++) {
                for (var c = 0; c < bodyColumns.Count; c++) {
                    if (rowKinds[r] == 0 && columnKinds[c] == 0)
                        continue;
                    var box = BoxAt (r, c);
                    if (box == null)
                        continue;
                    variants.Add (($"({Condition (rowKinds[r], rowGroups)}) And ({Condition (columnKinds[c], columnGroups)})", StyleOf (box)));
                }
            }
            if (variants.Count == 0)
                return;

            var properties = new List<string> (detail.Keys);
            foreach (var variant in variants) {
                foreach (var key in variant.Style.Keys) {
                    if (!properties.Contains (key))
                        properties.Add (key);
                }
            }

            foreach (var property in properties) {
                string ValueIn (Dictionary<string, string> style)
                    => style.TryGetValue (property, out var v) ? v : (StyleDefaults.TryGetValue (property, out var d) ? d : null);

                var detailValue = ValueIn (detail);
                var chosen = new List<(string Condition, string Value)> ();
                var differs = false;
                var unknown = false;
                foreach (var variant in variants) {
                    var value = ValueIn (variant.Style);
                    if (value == null || detailValue == null) {
                        unknown = detailValue == null || value == null;
                        if (unknown)
                            break;
                    }
                    if (value != detailValue)
                        differs = true;
                    chosen.Add ((variant.Condition, value));
                }
                if (unknown || !differs)
                    continue;

                var expression = Value (detailValue);
                for (var i = chosen.Count - 1; i >= 0; i--)
                    expression = $"Iif({chosen[i].Condition}, {Value (chosen[i].Value)}, {expression})";

                var style = FindChild (detailBox, "Style");
                if (style == null) {
                    style = doc.CreateElement ("Style", ns);
                    detailBox.AppendChild (style);
                }
                var element = FindChild (style, property);
                if (element == null) {
                    element = doc.CreateElement (property, ns);
                    style.AppendChild (element);
                }
                element.InnerText = "=" + expression;
            }
        }

        private static (int Total, int Start, int Count) LeafRangeOf (List<XmlElement> topMembers)
        {
            return RangeOf (topMembers);

            (int Total, int Start, int Count) RangeOf (List<XmlElement> members)
            {
                var hasGroup = members.Exists (m => FindChild (m, "Group") != null);
                var total = 0;
                var start = 0;
                var count = 0;

                foreach (var member in members) {
                    var nested = FindChild (member, "TablixMembers");
                    var (t, s, c) = nested == null ? (1, 0, 1) : RangeOf (ChildrenNamed (nested, "TablixMember"));

                    if (!hasGroup) {
                        if (nested != null && members.Count == 1) {
                            // A heading over the rest: the detail cells are the ones inside it.
                            start = s;
                            count = c;
                        } else {
                            // The innermost run of static members: every one is a detail leaf.
                            count += c;
                        }
                    } else if (FindChild (member, "Group") != null) {
                        start = total + s;
                        count = c;
                    }
                    total += t;
                }

                return (total, start, count);
            }
        }

        private static int LeafCount (List<AxisLevel> levels)
        {
            if (levels.Count == 0)
                return 1;

            var last = levels[levels.Count - 1];
            return last.Statics?.Count ?? 1;
        }

        /// <summary>Builds ColumnGroupings or RowGroupings from the levels of one axis.</summary>
        private static XmlElement BuildGroupings (XmlDocument doc, string ns, List<AxisLevel> levels, bool isColumnAxis)
        {
            var groupings = doc.CreateElement (isColumnAxis ? "ColumnGroupings" : "RowGroupings", ns);

            // Matrix requires at least one grouping per axis; a Tablix axis with no members at all
            // (or nothing left after trimming) means a single unlabelled band.
            if (levels.Count == 0)
                levels = new List<AxisLevel> { new AxisLevel { Statics = new List<XmlElement> () } };

            foreach (var level in levels) {
                var grouping = doc.CreateElement (isColumnAxis ? "ColumnGrouping" : "RowGrouping", ns);
                var sizeName = isColumnAxis ? "Height" : "Width";

                if (level.Dynamic != null) {
                    grouping.AppendChild (BuildSize (doc, ns, sizeName, HeaderSize (level.Dynamic)));

                    var dynamic = doc.CreateElement (isColumnAxis ? "DynamicColumns" : "DynamicRows", ns);
                    dynamic.AppendChild (BuildGrouping (doc, ns, FindChild (level.Dynamic, "Group")));

                    var sortExpressions = FindChild (level.Dynamic, "SortExpressions");
                    if (sortExpressions != null)
                        dynamic.AppendChild (BuildSorting (doc, ns, sortExpressions));

                    var visibility = FindChild (level.Dynamic, "Visibility");
                    if (visibility != null)
                        dynamic.AppendChild (visibility.CloneNode (true));

                    dynamic.AppendChild (BuildSingleItem (doc, ns, HeaderContents (level.Dynamic)));
                    if (level.Subtotal != null) {
                        var subtotal = doc.CreateElement ("Subtotal", ns);
                        subtotal.AppendChild (BuildSingleItem (doc, ns, HeaderContents (level.Subtotal)));
                        dynamic.AppendChild (subtotal);
                    }
                    grouping.AppendChild (dynamic);
                } else {
                    var size = "0in";
                    foreach (var member in level.Statics) {
                        var s = HeaderSize (member);
                        if (s != null) {
                            size = s;
                            break;
                        }
                    }
                    grouping.AppendChild (BuildSize (doc, ns, sizeName, size));

                    var statics = doc.CreateElement (isColumnAxis ? "StaticColumns" : "StaticRows", ns);
                    if (level.Statics.Count == 0) {
                        statics.AppendChild (BuildStaticMember (doc, ns, isColumnAxis, null));
                    } else {
                        foreach (var member in level.Statics)
                            statics.AppendChild (BuildStaticMember (doc, ns, isColumnAxis, HeaderContents (member)));
                    }
                    grouping.AppendChild (statics);
                }

                groupings.AppendChild (grouping);
            }

            return groupings;
        }

        private static XmlElement BuildStaticMember (XmlDocument doc, string ns, bool isColumnAxis, XmlElement contents)
        {
            var member = doc.CreateElement (isColumnAxis ? "StaticColumn" : "StaticRow", ns);
            member.AppendChild (BuildSingleItem (doc, ns, contents));
            return member;
        }

        private static XmlElement BuildSize (XmlDocument doc, string ns, string name, string value)
        {
            var size = doc.CreateElement (name, ns);
            size.InnerText = value ?? "0in";
            return size;
        }

        private static string HeaderSize (XmlElement member)
            => FindChild (FindChild (member, "TablixHeader"), "Size")?.InnerText;

        private static XmlElement HeaderContents (XmlElement member)
            => FindChild (FindChild (member, "TablixHeader"), "CellContents");

        /// <summary>Tablix's Group carries its name as an attribute, exactly like 2005's Grouping.</summary>
        private static XmlElement BuildGrouping (XmlDocument doc, string ns, XmlElement group)
        {
            var grouping = doc.CreateElement ("Grouping", ns);

            var name = group.GetAttribute ("Name");
            if (!string.IsNullOrEmpty (name))
                grouping.SetAttribute ("Name", name);

            foreach (var child in Children (group))
                grouping.AppendChild (child.CloneNode (true));

            return grouping;
        }

        /// <summary>2008 SortExpressions/SortExpression{Value,Direction} to 2005 Sorting/SortBy.</summary>
        private static XmlElement BuildSorting (XmlDocument doc, string ns, XmlElement sortExpressions)
        {
            var sorting = doc.CreateElement ("Sorting", ns);

            foreach (var sortExpression in ChildrenNamed (sortExpressions, "SortExpression")) {
                var sortBy = doc.CreateElement ("SortBy", ns);

                var expression = doc.CreateElement ("SortExpression", ns);
                expression.InnerText = FindChild (sortExpression, "Value")?.InnerText ?? string.Empty;
                sortBy.AppendChild (expression);

                var direction = FindChild (sortExpression, "Direction");
                if (direction != null)
                    sortBy.AppendChild (direction.CloneNode (true));

                sorting.AppendChild (sortBy);
            }

            return sorting;
        }

        /// <summary>
        /// ReportItems holding exactly one item, from CellContents that may hold none or several.
        /// The Matrix positions (DynamicColumns, StaticRow, MatrixCell, Corner) all require it.
        /// </summary>
        private static XmlElement BuildSingleItem (XmlDocument doc, string ns, XmlElement contents)
        {
            var items = doc.CreateElement ("ReportItems", ns);

            if (contents != null) {
                foreach (var child in Children (contents)) {
                    if (!IsCellItem (child))
                        continue;

                    items.AppendChild (child.CloneNode (true));
                }
            }

            if (items.ChildNodes.Count == 0)
                items.AppendChild (BuildEmptyTextbox (doc, ns));
            else if (items.ChildNodes.Count > 1)
                items = WrapInRectangle (doc, ns, items);

            return items;
        }

        /// <summary>
        /// The Tablix corner is a grid of cells over the row-header columns; 2005's Corner holds a
        /// single item. One cell maps directly; several are laid out inside a Rectangle, at offsets
        /// taken from the row-level widths and column-level heights when the units allow it.
        /// </summary>
        private static XmlElement BuildCorner (XmlDocument doc, string ns, XmlElement tablixCorner,
            List<AxisLevel> rowLevels, List<AxisLevel> columnLevels, ReportLog rl, string tablixName)
        {
            if (tablixCorner == null)
                return null;

            var items = new List<XmlElement> ();
            var cornerRows = ChildrenNamed (FindChild (tablixCorner, "TablixCornerRows"), "TablixCornerRow");

            for (var rowIndex = 0; rowIndex < cornerRows.Count; rowIndex++) {
                var cells = ChildrenNamed (cornerRows[rowIndex], "TablixCornerCell");
                for (var cellIndex = 0; cellIndex < cells.Count; cellIndex++) {
                    var contents = FindChild (cells[cellIndex], "CellContents");
                    if (contents == null)
                        continue;   // spanned-over placeholder

                    var colSpan = SpanOf (contents, "ColSpan");
                    var rowSpan = SpanOf (contents, "RowSpan");
                    // A lone item covering the whole header block is simply the Corner's content;
                    // 2005 sizes it to the corner itself.
                    var coversCorner = cellIndex == 0 && rowIndex == 0
                        && colSpan >= Math.Max (rowLevels.Count, 1) && rowSpan >= Math.Max (columnLevels.Count, 1);

                    foreach (var child in Children (contents)) {
                        if (!IsCellItem (child))
                            continue;

                        var item = (XmlElement)child.CloneNode (true);
                        if (!coversCorner)
                            PositionCornerItem (doc, ns, item, cellIndex, rowIndex, colSpan, rowSpan, rowLevels, columnLevels);
                        items.Add (item);
                    }
                }
            }

            if (items.Count == 0)
                return null;

            var corner = doc.CreateElement ("Corner", ns);
            if (items.Count == 1) {
                var single = doc.CreateElement ("ReportItems", ns);
                single.AppendChild (items[0]);
                corner.AppendChild (single);
            } else {
                var grouped = doc.CreateElement ("ReportItems", ns);
                foreach (var item in items)
                    grouped.AppendChild (item);
                corner.AppendChild (WrapInRectangle (doc, ns, grouped));
            }

            return corner;
        }

        /// <summary>
        /// Sets Top/Left/Width/Height on a corner item from the sizes of the levels before it.
        /// Sizes in mixed units are left unset; the layout degrades but nothing is lost.
        /// </summary>
        private static int SpanOf (XmlElement contents, string name)
            => int.TryParse (FindChild (contents, name)?.InnerText, out var span) && span > 1 ? span : 1;

        private static void PositionCornerItem (XmlDocument doc, string ns, XmlElement item,
            int cellIndex, int rowIndex, int colSpan, int rowSpan, List<AxisLevel> rowLevels, List<AxisLevel> columnLevels)
        {
            string LevelSize (List<AxisLevel> levels, int index)
            {
                if (index >= levels.Count)
                    return null;

                var level = levels[index];
                if (level.Dynamic != null)
                    return HeaderSize (level.Dynamic) ?? "0in";

                foreach (var member in level.Statics) {
                    var s = HeaderSize (member);
                    if (s != null)
                        return s;
                }
                return "0in";
            }

            void Set (string elementName, string value)
            {
                if (value == null || FindChild (item, elementName) != null)
                    return;

                var element = doc.CreateElement (elementName, ns);
                element.InnerText = value;
                item.AppendChild (element);
            }

            string Sum (Func<int, string> sizeAt, int count, int first = 0)
            {
                double total = 0;
                string unit = null;
                for (var i = first; i < first + count; i++) {
                    var size = sizeAt (i);
                    if (size == null)
                        return null;

                    var parsed = ParseSize (size);
                    if (parsed == null || (unit != null && unit != parsed.Value.Unit))
                        return null;

                    unit = parsed.Value.Unit;
                    total += parsed.Value.Value;
                }
                return unit == null ? "0in" : FormatSize (total, unit);
            }

            Set ("Left", cellIndex == 0 ? "0in" : Sum (i => LevelSize (rowLevels, i), cellIndex));
            Set ("Top", rowIndex == 0 ? "0in" : Sum (i => LevelSize (columnLevels, i), rowIndex));
            Set ("Width", colSpan > 1 ? Sum (i => LevelSize (rowLevels, i), colSpan, cellIndex) : LevelSize (rowLevels, cellIndex));
            Set ("Height", rowSpan > 1 ? Sum (i => LevelSize (columnLevels, i), rowSpan, rowIndex) : LevelSize (columnLevels, rowIndex));
        }

        /// <summary>A percentage of a size, in the size's own unit (25 of "4in" is "1in"), or null if either is unreadable.</summary>
        internal static string ScalePercent (string size, string percent)
        {
            if (string.IsNullOrWhiteSpace (size) || !double.TryParse (percent?.Trim ().TrimEnd ('%'), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var p))
                return null;

            var parsed = ParseSize (size);
            return parsed == null ? null : FormatSize (parsed.Value.Value * p / 100.0, parsed.Value.Unit);
        }

        private static (double Value, string Unit)? ParseSize (string size)
        {
            var match = System.Text.RegularExpressions.Regex.Match (size.Trim (),
                @"^([\d.]+)\s*([a-zA-Z]+)$");
            if (!match.Success)
                return null;

            if (!double.TryParse (match.Groups[1].Value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var value))
                return null;

            return (value, match.Groups[2].Value.ToLowerInvariant ());
        }

        private static string FormatSize (double value, string unit)
            => value.ToString ("0.#####", System.Globalization.CultureInfo.InvariantCulture) + unit;

        #endregion

        #region Cleanup

        // Bookkeeping the designer writes that has no 2005 counterpart. Left in place they are
        // harmless but noisy: every one becomes an "unknown element" entry in the report log.
        private static readonly HashSet<string> VersionOnlyElements = new HashSet<string> (StringComparer.Ordinal)
        {
            "ReportID",
            "ReportUnitType",
            "ReportParametersLayout",
            "DataSourceID",
            "DataSetInfo",
            "AutoRefresh",
            "KeepTogether",
            "GridLayoutDefinition",
        };

        /// <summary>
        /// A CellContents child that is the cell's report item: not its ColSpan or RowSpan, nor
        /// Report Designer metadata such as rd:Selected (the cell selected when it was saved),
        /// which would otherwise count as a second item and wrap the cell in a Rectangle.
        /// </summary>
        private static bool IsCellItem (XmlElement child)
            => child.LocalName != "ColSpan" && child.LocalName != "RowSpan"
                && !string.Equals (child.NamespaceURI, ReportDesignerNamespace, StringComparison.OrdinalIgnoreCase);

        private const string ReportDesignerNamespace =
            "http://schemas.microsoft.com/SQLServer/reporting/reportdesigner";

        private static void RemoveVersionOnlyElements (XmlElement report)
        {
            foreach (var name in VersionOnlyElements) {
                foreach (var element in FindDescendants (report, name)) {
                    if (name == "KeepTogether" && KeepsKeepTogether (element))
                        continue;
                    element.ParentNode?.RemoveChild (element);
                }
            }

            // Designer-namespace (rd:) elements are authoring metadata with no runtime meaning.
            // Inside most containers they are merely noisy; inside ReportItems the parser treats
            // them as dropped report items, which downstream consumers rightly refuse to render.
            var designerElements = new List<XmlElement> ();
            CollectDesignerElements (report, designerElements);
            foreach (var element in designerElements)
                element.ParentNode?.RemoveChild (element);
        }

        // KeepTogether on a Rectangle or a data region (Table, Tablix, List, Matrix) is a
        // property the parser reads and the engine acts on (ENG-21b, ENG-29). On a Textbox, a
        // TablixMember, a Subreport and the rest it has no counterpart in the shape the parser
        // reads: remove it so it does not become an "unknown element" warning.
        private static bool KeepsKeepTogether (XmlElement element)
        {
            var parent = element.ParentNode as XmlElement;
            if (parent == null)
                return false;
            switch (parent.LocalName) {
                case "Rectangle":
                case "Table":
                case "Tablix":
                case "List":
                case "Matrix":
                    return true;
                default:
                    return false;
            }
        }

        private static void CollectDesignerElements (XmlElement parent, List<XmlElement> found)
        {
            foreach (XmlNode node in parent.ChildNodes) {
                if (node is not XmlElement element)
                    continue;
                if (string.Equals (element.NamespaceURI, ReportDesignerNamespace, StringComparison.OrdinalIgnoreCase)) {
                    // rd:TypeName is the one designer element the engine consumes: it types
                    // dataset fields. Stripping it degrades every field to String, breaking
                    // arithmetic and formatting downstream.
                    if (!string.Equals (element.LocalName, "TypeName", StringComparison.Ordinal))
                        found.Add (element);
                } else {
                    CollectDesignerElements (element, found);
                }
            }
        }

        #endregion

        #region XML helpers

        private static XmlElement FindChild (XmlElement parent, string localName)
        {
            if (parent == null)
                return null;

            foreach (XmlNode node in parent.ChildNodes) {
                if (node is XmlElement element && element.LocalName == localName)
                    return element;
            }

            return null;
        }

        private static List<XmlElement> Children (XmlElement parent)
        {
            var result = new List<XmlElement> ();
            if (parent == null)
                return result;

            foreach (XmlNode node in parent.ChildNodes) {
                if (node is XmlElement element)
                    result.Add (element);
            }

            return result;
        }

        private static List<XmlElement> ChildrenNamed (XmlElement parent, string localName)
        {
            var result = new List<XmlElement> ();
            if (parent == null)
                return result;

            foreach (XmlNode node in parent.ChildNodes) {
                if (node is XmlElement element && element.LocalName == localName)
                    result.Add (element);
            }

            return result;
        }

        private static XmlElement FindFirstDescendant (XmlElement root, string localName)
        {
            foreach (XmlNode node in root.ChildNodes) {
                if (node is not XmlElement element)
                    continue;

                if (element.LocalName == localName)
                    return element;

                var found = FindFirstDescendant (element, localName);
                if (found != null)
                    return found;
            }

            return null;
        }

        /// <summary>
        /// Depth-first list of matching descendants, materialised so callers can replace or remove
        /// the nodes they get back without disturbing the walk.
        /// </summary>
        private static List<XmlElement> FindDescendants (XmlElement root, string localName)
        {
            var result = new List<XmlElement> ();
            Collect (root);
            return result;

            void Collect (XmlElement element)
            {
                foreach (XmlNode node in element.ChildNodes) {
                    if (node is not XmlElement child)
                        continue;

                    if (child.LocalName == localName)
                        result.Add (child);

                    Collect (child);
                }
            }
        }

        #endregion
    }
}
