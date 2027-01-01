using System;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
    /// <summary>
    /// Converts text to numbers the way Visual Basic does for arithmetic: currency symbols,
    /// group separators, surrounding spaces and accounting parentheses are accepted, using
    /// the report's culture (ENG-06b).
    /// </summary>
    internal static class NumericText
    {
        private static readonly AsyncLocal<bool> ResolvingLanguage = new AsyncLocal<bool>();

        internal static async Task<CultureInfo> GetCulture(Report rpt, Row row)
        {
            if (rpt?.ReportDefinition != null && !ResolvingLanguage.Value)
            {
                ResolvingLanguage.Value = true;
                try
                {
                    string language = await rpt.ReportDefinition.EvalLanguage(rpt, row).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(language))
                    {
                        try
                        {
                            return CultureInfo.GetCultureInfo(language);
                        }
                        catch (CultureNotFoundException)
                        {
                        }
                    }
                }
                finally
                {
                    ResolvingLanguage.Value = false;
                }
            }
            return CultureInfo.CurrentCulture;
        }

        internal static string RemoveFormatting(string value, NumberFormatInfo nfi)
        {
            if (value == null)
                return null;
            value = value.Trim();
            if (value.Length == 0)
                return value;

            bool negative = false;
            bool currency = !string.IsNullOrEmpty(nfi.CurrencySymbol)
                && value.IndexOf(nfi.CurrencySymbol, StringComparison.Ordinal) >= 0;
            if (currency)
            {
                value = value.Replace(nfi.CurrencySymbol, "");
                if (!string.IsNullOrEmpty(nfi.CurrencyGroupSeparator)
                    && nfi.CurrencyGroupSeparator != nfi.CurrencyDecimalSeparator)
                    value = value.Replace(nfi.CurrencyGroupSeparator, "");
                if (!string.IsNullOrEmpty(nfi.CurrencyDecimalSeparator)
                    && nfi.CurrencyDecimalSeparator != nfi.NumberDecimalSeparator)
                    value = value.Replace(nfi.CurrencyDecimalSeparator, nfi.NumberDecimalSeparator);
            }
            else if (!string.IsNullOrEmpty(nfi.NumberGroupSeparator)
                && nfi.NumberGroupSeparator != nfi.NumberDecimalSeparator)
                value = value.Replace(nfi.NumberGroupSeparator, "");

            value = value.Trim();
            if (value.IndexOf('(') >= 0 || value.IndexOf(')') >= 0)
            {
                if (value.Length >= 2 && value[0] == '(' && value[value.Length - 1] == ')')
                {
                    string inner = value.Substring(1, value.Length - 2);
                    if (inner.IndexOf('(') < 0 && inner.IndexOf(')') < 0)
                    {
                        negative = true;
                        value = inner.Trim();
                    }
                }
            }

            if (negative)
            {
                if (value.StartsWith("+", StringComparison.Ordinal))
                    value = "-" + value.Substring(1);
                else if (!value.StartsWith("-", StringComparison.Ordinal))
                    value = "-" + value;
            }
            return value;
        }

        internal static string RemoveFormatting(string value, CultureInfo culture)
        {
            culture = culture ?? CultureInfo.CurrentCulture;
            return RemoveFormatting(value, culture.NumberFormat);
        }

        internal static double ParseDouble(string value, CultureInfo culture)
        {
            if (TryParseInvariant(value, out double invariant))
                return invariant;
            culture = culture ?? CultureInfo.CurrentCulture;
            return double.Parse(RemoveFormatting(value, culture.NumberFormat), NumberStyles.Any, culture);
        }

        internal static decimal ParseDecimal(string value, CultureInfo culture)
        {
            if (TryParseInvariant(value, out decimal invariant))
                return invariant;
            culture = culture ?? CultureInfo.CurrentCulture;
            return decimal.Parse(RemoveFormatting(value, culture.NumberFormat), NumberStyles.Any, culture);
        }

        // Text that reads as an invariant number is taken that way, as earlier releases did, so
        // machine-formatted data is not altered by the host or report culture. Culture-aware
        // parsing is the fallback for text the invariant culture cannot read.
        private static bool TryParseInvariant(string value, out double result)
        {
            result = 0;
            if (string.IsNullOrWhiteSpace(value))
                return false;
            string text = value.Trim();
            if (!InvariantGroupingIsValid(text))
                return false;
            return double.TryParse(text, NumberStyles.Any, NumberFormatInfo.InvariantInfo, out result);
        }

        private static bool TryParseInvariant(string value, out decimal result)
        {
            result = 0;
            if (string.IsNullOrWhiteSpace(value))
                return false;
            string text = value.Trim();
            if (!InvariantGroupingIsValid(text))
                return false;
            return decimal.TryParse(text, NumberStyles.Any, NumberFormatInfo.InvariantInfo, out result);
        }

        // A comma can only be an invariant group separator when the integer part is groups of
        // three digits after a leading group of one to three. Without that check "1,50" would
        // parse as 150 under the invariant culture instead of falling back to fr-FR and 1.5.
        private static bool InvariantGroupingIsValid(string text)
        {
            int comma = text.IndexOf(',');
            if (comma < 0)
                return true;
            int stop = text.IndexOfAny(new[] { '.', 'e', 'E' });
            if (stop >= 0 && comma > stop)
                return false;
            string head = stop >= 0 ? text.Substring(0, stop) : text;
            int start = 0;
            while (start < head.Length && !char.IsAsciiDigit(head[start]))
                start++;
            if (start == head.Length)
                return false;
            string[] groups = head.Substring(start).Split(',');
            if (groups.Length < 2)
                return false;
            for (int i = 0; i < groups.Length; i++)
            {
                string group = groups[i];
                if (group.Length == 0 || (i == 0 && group.Length > 3) || (i > 0 && group.Length != 3))
                    return false;
                foreach (char c in group)
                    if (!char.IsAsciiDigit(c))
                        return false;
            }
            return true;
        }

        internal static int ParseInt32(string value, CultureInfo culture)
        {
            culture = culture ?? CultureInfo.CurrentCulture;
            return Convert.ToInt32(ParseDecimal(value, culture));
        }
    }
}
