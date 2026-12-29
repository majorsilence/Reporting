// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// What the design surface draws in place of an expression, which is seldom readable in a box the
    /// size of the value it gives. For drawing only: the report keeps, and every editor shows, the
    /// expression itself.
    /// </summary>
    /// <remarks>
    /// <para>A value is an expression when its first character is "=", as it is for the engine; any other
    /// value is a literal and is drawn as it is. Case and white space (after the "=") do not matter, names
    /// are shown as they were typed, and the reference has to be the whole of the expression:</para>
    /// <list type="table">
    /// <item><term><c>=Fields!Name.Value</c>, <c>=Fields!Name</c>, <c>={Name}</c></term><description><c>[Name]</c></description></item>
    /// <item><term><c>=Sum(Fields!Name.Value)</c></term><description><c>[Sum(Name)]</c>, for each function of
    /// <see cref="Aggregates"/> of one field and nothing else: a scope or a calculation is more than the placeholder could say</description></item>
    /// <item><term><c>=Parameters!Name.Value</c>, <c>=Parameters!Name</c>, <c>={?Name}</c></term><description><c>[@Name]</c></description></item>
    /// <item><term><c>=Globals!Name</c>, <c>={@Name}</c></term><description><c>[&amp;Name]</c></description></item>
    /// <item><term>anything else</term><description><see cref="Complex"/></description></item>
    /// </list>
    /// </remarks>
    internal static class ExpressionPlaceholder
    {
        /// <summary>Stands for an expression that is more than one simple reference.</summary>
        internal const string Complex = "\u00ABExpr\u00BB";

        /// <summary>The aggregate functions of one field, spelt as they are shown.</summary>
        internal static readonly IReadOnlyList<string> Aggregates = new[]
        {
            "Sum", "Avg", "Count", "CountDistinct", "Min", "Max", "First", "Last", "Next", "Previous",
            "StDev", "StDevP", "Var", "VarP", "Aggregate",
        };

        // A name as the engine's lexer reads one, and a field by either of the two ways to write it.
        private const string Name = @"[\p{L}_][\p{L}\p{Nd}_]*";
        private const string Field = @"(?:Fields\s*!\s*(?<field>" + Name + @")(?:\s*\.\s*Value)?|\{\s*(?<field>" + Name + @")\s*\})";

        private static readonly Regex s_simple = new Regex(
            @"\A\s*=\s*(?:"
            + Field
            + @"|(?<aggregate>" + string.Join("|", Aggregates) + @")\s*\(\s*" + Field + @"\s*\)"
            + @"|Parameters\s*!\s*(?<parameter>" + Name + @")(?:\s*\.\s*Value)?|\{\s*\?\s*(?<parameter>" + Name + @")\s*\}"
            + @"|Globals\s*!\s*(?<global>" + Name + @")|\{\s*@\s*(?<global>" + Name + @")\s*\}"
            + @")\s*\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);

        /// <summary>
        /// Whether a value of the report is an expression rather than a literal. As in the engine, there
        /// may be white space before the "=".
        /// </summary>
        internal static bool IsExpression(string value) => value != null && value.TrimStart().StartsWith('=');

        /// <summary>What is drawn for a value: its placeholder when it is an expression, the value itself when it is a literal.</summary>
        internal static string For(string value)
        {
            if (!IsExpression(value))
                return value;

            Match match = s_simple.Match(value);
            if (!match.Success)
                return Complex;
            if (match.Groups["parameter"].Success)
                return "[@" + match.Groups["parameter"].Value + "]";
            if (match.Groups["global"].Success)
                return "[&" + match.Groups["global"].Value + "]";

            string field = match.Groups["field"].Value;
            return match.Groups["aggregate"].Success
                ? "[" + Spelling(match.Groups["aggregate"].Value) + "(" + field + ")]"
                : "[" + field + "]";
        }

        // The function's usual spelling, however it was typed.
        private static string Spelling(string function)
        {
            foreach (string name in Aggregates)
            {
                if (string.Equals(name, function, StringComparison.OrdinalIgnoreCase))
                    return name;
            }
            return function;
        }
    }
}
