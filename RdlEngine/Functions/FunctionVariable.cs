using System;
using System.Threading;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// Variables!Name.Value (RDL 2008+). A report variable is evaluated the first time it is read
	/// in a report run and keeps that value, as Now() in one must not change from page to page.
	/// A group variable is evaluated where it is read, in the scope of the row being processed,
	/// so an aggregate in it is that group instance's.
	/// </summary>
	[Serializable]
	internal class FunctionVariable : IExpr, IUntypedValue
	{
		private const string CacheKey = "variablevalue";
		private static readonly AsyncLocal<int> _variableDepth = new AsyncLocal<int>();
		private readonly Variable _Variable;

		public FunctionVariable(Variable v)
		{
			_Variable = v;
		}

		public TypeCode GetTypeCode() => _Variable.Value.GetTypeCode();

		public bool IsUntyped => FunctionPlusUntyped.IsUntyped(_Variable.Value.Expr);

		public Task<bool> IsConstant() => Task.FromResult(false);

		public Task<IExpr> ConstantOptimization() => Task.FromResult<IExpr>(this);

		public async Task<object> Evaluate(Report rpt, Row row)
		{
			if (!_Variable.IsReportVariable || rpt == null)
				return await EvaluateGroupVariable(rpt, row).ConfigureAwait(false);

			if (rpt.Cache.Get(_Variable, CacheKey) is Box cached)
				return Resolve(cached.Value);
			int depth = _variableDepth.Value;
			_variableDepth.Value = depth + 1;
			object value;
			try
			{
				value = await _Variable.Value.EvaluateForTextbox(rpt, null).ConfigureAwait(false);
			}
			finally
			{
				_variableDepth.Value = depth;
			}
			rpt.Cache.AddReplace(_Variable, CacheKey, new Box(value));
			return Resolve(value);
		}

		private async Task<object> EvaluateGroupVariable(Report rpt, Row row)
		{
			int depth = _variableDepth.Value;
			_variableDepth.Value = depth + 1;
			object value;
			try
			{
				value = await _Variable.Value.EvaluateForTextbox(rpt, row).ConfigureAwait(false);
			}
			finally
			{
				_variableDepth.Value = depth;
			}
			return Resolve(value);
		}

		// A report variable is evaluated once. Its failure is cached as a sentinel and replayed
		// as an error to a direct textbox consumer, or as a null-like marker elsewhere (including
		// a nested read inside another variable).
		private static object Resolve(object value)
		{
			if (ReferenceEquals(value, Expression.ErrorValue) || ReferenceEquals(value, Expression.NestedErrorValue))
			{
				if (_variableDepth.Value > 0)
					return Expression.NestedErrorValue;
				if (Expression.InTextboxErrorContext)
					throw new InvalidOperationException("Variable evaluation failed.");
				return null;
			}
			return value;
		}

		private static void ThrowIfError(object value)
		{
			if (ReferenceEquals(value, Expression.ErrorValue) || ReferenceEquals(value, Expression.NestedErrorValue))
				throw new InvalidOperationException("Variable evaluation failed.");
		}

		public async Task<double> EvaluateDouble(Report rpt, Row row)
		{
			object v = await Evaluate(rpt, row).ConfigureAwait(false);
			if (ReferenceEquals(v, Expression.NestedErrorValue))
				v = null;
			ThrowIfError(v);
			if (v == null)
				return double.NaN;
			if (v is string text)
				return NumericText.ParseDouble(text, await NumericText.GetCulture(rpt, row).ConfigureAwait(false));
			return Convert.ToDouble(v);
		}

		public async Task<decimal> EvaluateDecimal(Report rpt, Row row)
		{
			object v = await Evaluate(rpt, row).ConfigureAwait(false);
			if (ReferenceEquals(v, Expression.NestedErrorValue))
				v = null;
			ThrowIfError(v);
			if (v == null)
				return decimal.MinValue;
			if (v is string text)
				return NumericText.ParseDecimal(text, await NumericText.GetCulture(rpt, row).ConfigureAwait(false));
			return Convert.ToDecimal(v);
		}

		public async Task<int> EvaluateInt32(Report rpt, Row row)
		{
			object v = await Evaluate(rpt, row).ConfigureAwait(false);
			if (ReferenceEquals(v, Expression.NestedErrorValue))
				v = null;
			ThrowIfError(v);
			if (v == null)
				return int.MinValue;
			if (v is string text)
				return NumericText.ParseInt32(text, await NumericText.GetCulture(rpt, row).ConfigureAwait(false));
			return Convert.ToInt32(v);
		}

		public async Task<string> EvaluateString(Report rpt, Row row)
		{
			object v = await Evaluate(rpt, row).ConfigureAwait(false);
			if (ReferenceEquals(v, Expression.NestedErrorValue))
				v = null;
			ThrowIfError(v);
			return v == null ? null : await ValueText.ToString(v, rpt, row).ConfigureAwait(false);
		}

		public async Task<DateTime> EvaluateDateTime(Report rpt, Row row)
		{
			object v = await Evaluate(rpt, row).ConfigureAwait(false);
			if (ReferenceEquals(v, Expression.NestedErrorValue))
				v = null;
			ThrowIfError(v);
			return v == null ? DateTime.MinValue : Convert.ToDateTime(v);
		}

		public async Task<bool> EvaluateBoolean(Report rpt, Row row)
		{
			object v = await Evaluate(rpt, row).ConfigureAwait(false);
			if (ReferenceEquals(v, Expression.NestedErrorValue))
				v = null;
			ThrowIfError(v);
			return v != null && Convert.ToBoolean(v);
		}

		// A cached value of null must be told apart from no value cached.
		private sealed class Box
		{
			internal readonly object Value;
			internal Box(object value) { Value = value; }
		}
	}
}
