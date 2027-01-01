using System;
using System.Collections;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// An expression whose value may be of another type than it says. A field without a TypeName says String,
	/// whatever its data is, and so does what hands its value on: First, Max, IIf, Lookup, a variable.
	/// </summary>
	internal interface IUntypedValue
	{
		bool IsUntyped { get; }
	}

	/// <summary>
	/// The + of VB where the report does not say what one of its operands is: the values decide, for each row.
	/// Two numbers are added and Nothing adds nothing; anything else is joined as text, as it is where the
	/// types are declared, so a number and a text are joined too (VB converts the text to a number, or fails).
	/// </summary>
	[Serializable]
	internal class FunctionPlusUntyped : FunctionBinary, IExpr, IUntypedValue
	{
		public FunctionPlusUntyped(IExpr lhs, IExpr rhs) : base(lhs, rhs)
		{
		}

		/// <summary>Whether the type of the expression's value is not known until it is evaluated.</summary>
		internal static bool IsUntyped(IExpr e)
		{
			return e is IUntypedValue { IsUntyped: true };
		}

		/// <summary>Whether + of these two has to look at the values: neither is a text for certain.</summary>
		internal static bool Handles(IExpr lhs, IExpr rhs)
		{
			bool left = IsUntyped(lhs), right = IsUntyped(rhs);
			return (left || right)
				&& (left || lhs.GetTypeCode() != TypeCode.String)
				&& (right || rhs.GetTypeCode() != TypeCode.String);
		}

		bool IUntypedValue.IsUntyped => true;

		// As a field without a TypeName; what uses the value looks at the value itself
		public TypeCode GetTypeCode()
		{
			return TypeCode.String;
		}

		public async Task<IExpr> ConstantOptimization()
		{
			_lhs = await _lhs.ConstantOptimization().ConfigureAwait(false);
			_rhs = await _rhs.ConstantOptimization().ConfigureAwait(false);
			return this;
		}

		public async Task<object> Evaluate(Report rpt, Row row)
		{
			object lhs = await _lhs.Evaluate(rpt, row).ConfigureAwait(false);
			object rhs = await _rhs.Evaluate(rpt, row).ConfigureAwait(false);
			bool noLeft = IsNothing(lhs), noRight = IsNothing(rhs);
			if (noLeft && noRight)
				return null;
			if ((noLeft || IsNumber(lhs)) && (noRight || IsNumber(rhs)))
				// Nothing may stand for a Double or a Decimal of another row, and Filter.ApplyCompare rounds what it
				// compares an integer with; 0m makes a Decimal of the integer, which prints the same and sorts right
				return Add(noLeft ? 0m : lhs, noRight ? 0m : rhs);
			return await Text(lhs, rpt, row).ConfigureAwait(false) + await Text(rhs, rpt, row).ConfigureAwait(false);
		}

		// As the operand's own EvaluateString gives it: a running list is its values one after another
		private static async Task<string> Text(object o, Report rpt, Row row)
		{
			return o is IEnumerable && o is not string ? VBFunctions.Join(o, "") : await ValueText.ToString(o, rpt, row).ConfigureAwait(false);
		}

		private static bool IsNothing(object o)
		{
			return o == null || o == DBNull.Value || EmptyNumber.Is(o);
		}

		internal static bool IsNumber(object o)
		{
			return Type.GetTypeCode(o.GetType()) is >= TypeCode.SByte and <= TypeCode.Decimal;
		}

		// The types VB gives a sum: Double with a Single or Double in it, else Decimal with a Decimal, else Integer,
		// or the next larger type that holds it.
		private static object Add(object lhs, object rhs)
		{
			if (lhs is double or float || rhs is double or float)
				return Convert.ToDouble(lhs) + Convert.ToDouble(rhs);

			decimal sum = Convert.ToDecimal(lhs) + Convert.ToDecimal(rhs);
			if (lhs is decimal || rhs is decimal)
				return sum;
			if (sum is >= int.MinValue and <= int.MaxValue)
				return (int)sum;
			return sum is >= long.MinValue and <= long.MaxValue ? (long)sum : sum;
		}

		public async Task<double> EvaluateDouble(Report rpt, Row row)
		{
			return Convert.ToDouble(await Evaluate(rpt, row).ConfigureAwait(false));
		}

		public async Task<decimal> EvaluateDecimal(Report rpt, Row row)
		{
			return Convert.ToDecimal(await Evaluate(rpt, row).ConfigureAwait(false));
		}

		public async Task<int> EvaluateInt32(Report rpt, Row row)
		{
			return Convert.ToInt32(await Evaluate(rpt, row).ConfigureAwait(false));
		}

		public async Task<string> EvaluateString(Report rpt, Row row)
		{
			return await ValueText.ToString(await Evaluate(rpt, row).ConfigureAwait(false), rpt, row).ConfigureAwait(false);
		}

		public async Task<DateTime> EvaluateDateTime(Report rpt, Row row)
		{
			return Convert.ToDateTime(await Evaluate(rpt, row).ConfigureAwait(false));
		}

		public async Task<bool> EvaluateBoolean(Report rpt, Row row)
		{
			return Convert.ToBoolean(await Evaluate(rpt, row).ConfigureAwait(false));
		}
	}
}
