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
            culture = culture ?? CultureInfo.CurrentCulture;
            return double.Parse(RemoveFormatting(value, culture.NumberFormat), NumberStyles.Any, culture);
        }

        internal static decimal ParseDecimal(string value, CultureInfo culture)
        {
            culture = culture ?? CultureInfo.CurrentCulture;
            return decimal.Parse(RemoveFormatting(value, culture.NumberFormat), NumberStyles.Any, culture);
        }

        internal static int ParseInt32(string value, CultureInfo culture)
        {
            culture = culture ?? CultureInfo.CurrentCulture;
            return Convert.ToInt32(ParseDecimal(value, culture));
        }
    }
}
