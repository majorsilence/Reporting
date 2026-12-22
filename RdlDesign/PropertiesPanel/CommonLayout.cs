// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System.Collections.Generic;
using Majorsilence.Reporting.RdlDesign.Commands;
using Majorsilence.Reporting.RdlDesign.Icons;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>How a field of the Common view edits its property.</summary>
    internal enum CommonFieldKind
    {
        /// <summary>
        /// Chosen from the property: a switch for a true/false one, a drop-down list for one whose
        /// converter allows only its own values, otherwise a text box (with a list of suggestions when
        /// the converter has some, and "fx" while the value is an expression).
        /// </summary>
        Auto,
        /// <summary>The item's value: a text box across the panel, in the code font, with "fx" always.</summary>
        Value,
        /// <summary>Two text boxes side by side with a caption in each (X and Y, W and H).</summary>
        Pair,
        /// <summary>A colour: a swatch, the colour's name or code, and the list of named colours.</summary>
        Color,
        /// <summary>The text size beside Bold, Italic and Underline.</summary>
        SizeAndStyle,
        /// <summary>A row of buttons that each set the property to one value (the alignments).</summary>
        Choice,
        /// <summary>A summary of the property with a button that opens its dialog (the border, the visibility).</summary>
        Dialog,
        /// <summary>A button across the panel that runs an action of the panel (open the item's Properties dialog).</summary>
        Action,
    }

    /// <summary>One row of the Common view.</summary>
    internal sealed class CommonField
    {
        /// <summary>How the row edits.</summary>
        internal CommonFieldKind Kind { get; init; }

        /// <summary>
        /// The label's key in the shell's strings ("Panel.Label.Position"); null to label the row with
        /// the property's own display name, as the grid does.
        /// </summary>
        internal string LabelKey { get; init; }

        /// <summary>The properties the row edits, by path from the wrapper (see <see cref="PropertyPath"/>).</summary>
        internal string[] Paths { get; init; }

        /// <summary>For <see cref="CommonFieldKind.Pair"/>, the caption keys of the two boxes.</summary>
        internal string[] Captions { get; init; }

        /// <summary>For <see cref="CommonFieldKind.Choice"/>, the value each button sets.</summary>
        internal string[] Values { get; init; }

        /// <summary>For <see cref="CommonFieldKind.Choice"/>, each button's icon key; its tooltip key is "Panel.Choice." + the value.</summary>
        internal string[] Icons { get; init; }

        /// <summary>For <see cref="CommonFieldKind.Action"/>, what the button does (see <see cref="CommonLayout.ActionPropertiesDialog"/>).</summary>
        internal string Action { get; init; }

        /// <summary>The key the row is known by: its first path, or its action.</summary>
        internal string Key => Paths != null && Paths.Length > 0 ? Paths[0] : Action;
    }

    /// <summary>A collapsible group of rows of the Common view.</summary>
    internal sealed class CommonSection
    {
        internal CommonSection(string key, params CommonField[] fields)
        {
            Key = key;
            Fields = fields;
        }

        /// <summary>The caption's key in the shell's strings, which is also what its collapsed state is kept by.</summary>
        internal string Key { get; }

        internal IReadOnlyList<CommonField> Fields { get; }
    }

    /// <summary>
    /// What the Common view shows for each kind of selection: its most used properties, grouped into
    /// sections. Every path names a property the selection's wrapper already has (the same one the
    /// All view lists); a path the wrapper does not have for the current selection is left out, so a
    /// text box in a table cell shows no position or size, as the grid shows none.
    /// </summary>
    internal static class CommonLayout
    {
        /// <summary>The action that opens the selection's full Properties dialog, as the design surface's context menu does.</summary>
        internal const string ActionPropertiesDialog = "PropertiesDialog";

        // ── Fields ───────────────────────────────────────────────────────────────

        private static CommonField Auto(string path, string labelKey = null) =>
            new CommonField { Kind = CommonFieldKind.Auto, Paths = new[] { path }, LabelKey = labelKey };

        private static CommonField Value(string path, string labelKey = null) =>
            new CommonField { Kind = CommonFieldKind.Value, Paths = new[] { path }, LabelKey = labelKey };

        private static CommonField Pair(string labelKey, string first, string firstCaption, string second, string secondCaption) =>
            new CommonField
            {
                Kind = CommonFieldKind.Pair,
                LabelKey = labelKey,
                Paths = new[] { first, second },
                Captions = new[] { firstCaption, secondCaption },
            };

        private static CommonField Color(string path, string labelKey) =>
            new CommonField { Kind = CommonFieldKind.Color, Paths = new[] { path }, LabelKey = labelKey };

        private static CommonField Dialog(string path, string labelKey) =>
            new CommonField { Kind = CommonFieldKind.Dialog, Paths = new[] { path }, LabelKey = labelKey };

        private static readonly CommonField Position =
            Pair("Panel.Label.Position", "Location.Left", "Panel.Caption.X", "Location.Top", "Panel.Caption.Y");

        private static readonly CommonField Size =
            Pair("Panel.Label.Size", "Size.Width", "Panel.Caption.W", "Size.Height", "Panel.Caption.H");

        // ── Sections ─────────────────────────────────────────────────────────────

        /// <summary>The caption keys of the sections.</summary>
        internal const string SectionValue = "Panel.Section.Value";
        internal const string SectionLayout = "Panel.Section.Layout";
        internal const string SectionText = "Panel.Section.Text";
        internal const string SectionFillBorder = "Panel.Section.FillBorder";
        internal const string SectionVisibility = "Panel.Section.Visibility";
        internal const string SectionData = "Panel.Section.Data";
        internal const string SectionPage = "Panel.Section.Page";
        internal const string SectionReport = "Panel.Section.Report";

        private static CommonSection Layout(params CommonField[] more)
        {
            var fields = new List<CommonField> { Position, Size };
            fields.AddRange(more);
            return new CommonSection(SectionLayout, fields.ToArray());
        }

        // The text style: of a text box, and of a data region (which its cells inherit).
        private static CommonSection Text() => new CommonSection(SectionText,
            Auto("Appearance.FontFamily", "Panel.Label.Font"),
            new CommonField { Kind = CommonFieldKind.SizeAndStyle, LabelKey = "Panel.Label.FontSize", Paths = new[] { "Appearance.FontSize", "Appearance.FontWeight", "Appearance.FontStyle", "Appearance.TextDecoration" } },
            Color("Appearance.Color", "Panel.Label.Color"),
            new CommonField
            {
                Kind = CommonFieldKind.Choice,
                LabelKey = "Panel.Label.Align",
                Paths = new[] { "Appearance.TextAlign" },
                Values = new[] { "Left", "Center", "Right" },
                Icons = new[] { DesignerCommandIds.FormatTextAlignLeft, DesignerCommandIds.FormatTextAlignCenter, DesignerCommandIds.FormatTextAlignRight },
            },
            new CommonField
            {
                Kind = CommonFieldKind.Choice,
                LabelKey = "Panel.Label.VerticalAlign",
                Paths = new[] { "Appearance.VerticalAlign" },
                Values = new[] { "Top", "Middle", "Bottom" },
                Icons = new[] { DesignerIcons.PanelVerticalAlignTop, DesignerIcons.PanelVerticalAlignMiddle, DesignerIcons.PanelVerticalAlignBottom },
            },
            Auto("Appearance.Format", "Panel.Label.Format"));

        private static CommonSection FillAndBorder() => new CommonSection(SectionFillBorder,
            Color("Background.Color", "Panel.Label.Fill"),
            Dialog("Border", "Panel.Label.Border"));

        private static CommonSection Visibility() => new CommonSection(SectionVisibility,
            Dialog("Visibility", "Panel.Label.Visibility"));

        // The data set of a data region, and where its grouping and sorting are set: the item's
        // Properties dialog, which has those tabs for a table and a list.
        private static CommonSection Data(bool groupingInDialog, params CommonField[] more)
        {
            var fields = new List<CommonField> { Auto("DataSetName", "Panel.Label.DataSet") };
            fields.AddRange(more);
            if (groupingInDialog)
                fields.Add(new CommonField { Kind = CommonFieldKind.Action, Action = ActionPropertiesDialog, LabelKey = "Panel.Action.GroupingSorting" });
            return new CommonSection(SectionData, fields.ToArray());
        }

        // ── By selection ─────────────────────────────────────────────────────────

        /// <summary>
        /// The sections for a selection's wrapper; null for one the Common view has no layout for
        /// (a line, a matrix, a custom report item, a grid), which the panel shows in All instead.
        /// </summary>
        /// <param name="wrapper">What the property grid would be given for the selection.</param>
        /// <param name="selectedCount">How many report items are selected (0 for the report).</param>
        internal static IReadOnlyList<CommonSection> For(object wrapper, int selectedCount)
        {
            switch (wrapper)
            {
                case PropertyReport _:
                    return new[]
                    {
                        new CommonSection(SectionPage,
                            Pair("Panel.Label.PageSize", "PageWidth", "Panel.Caption.W", "PageHeight", "Panel.Caption.H"),
                            Pair("Panel.Label.Margins", "Margins.Left", "Panel.Caption.Left", "Margins.Right", "Panel.Caption.Right"),
                            Pair(null, "Margins.Top", "Panel.Caption.Top", "Margins.Bottom", "Panel.Caption.Bottom")),
                        new CommonSection(SectionReport,
                            Auto("Author"),
                            Auto("Description"),
                            Auto("Width"),
                            Auto("BodyHeight")),
                    };
                case PropertyTextbox _:
                    return new[]
                    {
                        new CommonSection(SectionValue, Value("Value")),
                        Layout(Auto("CanGrow"), Auto("CanShrink")),
                        Text(),
                        FillAndBorder(),
                        Visibility(),
                    };
                case PropertyImage _:
                    return new[]
                    {
                        new CommonSection(SectionValue, Auto("Image.Source"), Value("Image.Value", "Panel.Label.Value"), Auto("Image.Sizing")),
                        Layout(),
                        FillAndBorder(),
                        Visibility(),
                    };
                case PropertySubreport _:
                    return new[]
                    {
                        new CommonSection(SectionValue, Auto("ReportName")),
                        Layout(),
                        FillAndBorder(),
                        Visibility(),
                    };
                case PropertyRectangle _:
                    return new[] { Layout(), FillAndBorder(), Visibility() };
                case PropertyTable _:
                case PropertyList _:
                    return new[] { Data(groupingInDialog: true), Layout(), Text(), FillAndBorder(), Visibility() };
                case PropertyChart _:
                    return new[] { Data(groupingInDialog: false, Auto("Type"), Auto("Palette")), Layout(), FillAndBorder(), Visibility() };
                case PropertyReportItem _ when selectedCount > 1:
                    // items of different types: what every report item has
                    return new[] { Layout(), FillAndBorder(), Visibility() };
                default:
                    return null;
            }
        }
    }
}
