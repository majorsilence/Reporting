using System;
using System.Globalization;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// A null in a field declared as a number is double.NaN (see FunctionField), so that arithmetic on it has no
	/// value either and prints nothing. Text takes such a number as VB takes Nothing: as "".
	/// </summary>
	internal static class EmptyNumber
	{
		internal static bool Is(object o)
		{
			return o is double d && double.IsNaN(d);
		}

		/// <summary>The text of a value.</summary>
		internal static string Text(object o)
		{
			return Is(o) || ReferenceEquals(o, Expression.NestedErrorValue) ? "" : Convert.ToString(o);
		}

		/// <summary>The text of an expression's value.</summary>
		internal static async Task<string> Text(IExpr e, Report rpt, Row row)
		{
			string s = await e.EvaluateString(rpt, row).ConfigureAwait(false);
			// the value tells an empty number from a text that reads the same
			if (s == NumberFormatInfo.CurrentInfo.NaNSymbol && Is(await e.Evaluate(rpt, row).ConfigureAwait(false)))
				return "";
			return s;
		}
	}
}
