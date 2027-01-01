using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
    /// <summary>
    /// Converts a value to text the way Visual Basic's CStr does: a DateTime with no time
    /// shows the date alone, one with a time shows date and time, and a time alone shows the
    /// time, formatted in the report's culture (ENG-07).
    /// </summary>
    internal static class ValueText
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

        internal static string ToString(object value, CultureInfo culture)
        {
			if (value == null || value is DBNull || EmptyNumber.Is(value)
				|| ReferenceEquals(value, Expression.NestedErrorValue))
				return string.Empty;
            if (value is DateTime date)
            {
                culture = culture ?? CultureInfo.CurrentCulture;
                if (date.Year == 1 && date.Month == 1 && date.Day == 1 && date.TimeOfDay != TimeSpan.Zero)
                    return date.ToString("T", culture);
                if (date.TimeOfDay == TimeSpan.Zero)
                    return date.ToString("d", culture);
                return date.ToString("G", culture);
            }
            return Convert.ToString(value, culture ?? CultureInfo.CurrentCulture);
        }

        internal static async Task<string> ToString(object value, Report rpt, Row row)
        {
            return ToString(value, await GetCulture(rpt, row).ConfigureAwait(false));
        }
    }
}
