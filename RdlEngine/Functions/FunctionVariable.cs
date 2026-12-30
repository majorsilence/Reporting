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
	internal class FunctionVariable : IExpr
	{
		private const string CacheKey = "variablevalue";
		private static readonly AsyncLocal<int> _variableDepth = new AsyncLocal<int>();
		private static readonly AsyncLocal<FailureFlag> _variableFailure = new AsyncLocal<FailureFlag>();
		private readonly Variable _Variable;

		private sealed class FailureFlag
		{
			internal bool Failed;
		}

		public FunctionVariable(Variable v)
		{
			_Variable = v;
		}

		public TypeCode GetTypeCode() => _Variable.Value.GetTypeCode();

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
			var failure = new FailureFlag();
			FailureFlag previousFailure = _variableFailure.Value;
			_variableFailure.Value = failure;
			object value;
			try
			{
				value = await _Variable.Value.EvaluateForTextbox(rpt, null).ConfigureAwait(false);
			}
			finally
			{
				_variableDepth.Value = depth;
				_variableFailure.Value = previousFailure;
			}
			if (failure.Failed && value == null)
				value = Expression.ErrorValue;
			rpt.Cache.AddReplace(_Variable, CacheKey, new Box(value));
			return Resolve(value);
		}

		private async Task<object> EvaluateGroupVariable(Report rpt, Row row)
		{
			int depth = _variableDepth.Value;
			_variableDepth.Value = depth + 1;
			var failure = new FailureFlag();
			FailureFlag previousFailure = _variableFailure.Value;
			_variableFailure.Value = failure;
			object value;
			try
			{
				value = await _Variable.Value.Evaluate(rpt, row).ConfigureAwait(false);
			}
			finally
			{
				_variableDepth.Value = depth;
				_variableFailure.Value = previousFailure;
			}
			if (failure.Failed && value == null)
			{
				if (depth == 0 && Expression.InTextboxErrorContext)
					throw new InvalidOperationException("Variable evaluation failed.");
				if (previousFailure != null)
					previousFailure.Failed = true;
				return null;
			}
			return value;
		}

		// A report variable is evaluated once. Its failure is cached as the sentinel and replayed
		// as ErrorValue to a direct textbox consumer, or as the ordinary Nothing fallback elsewhere
		// (including a nested read inside another variable).
		private static object Resolve(object value)
		{
			if (ReferenceEquals(value, Expression.ErrorValue))
			{
				if (_variableDepth.Value > 0)
				{
					FailureFlag failure = _variableFailure.Value;
					if (failure != null)
						failure.Failed = true;
					return null;
				}
				if (Expression.InTextboxErrorContext)
					throw new InvalidOperationException("Variable evaluation failed.");
				return null;
			}
			return value;
		}

		private static void ThrowIfError(object value)
		{
			if (ReferenceEquals(value, Expression.ErrorValue))
				throw new InvalidOperationException("Variable evaluation failed.");
		}

		public async Task<double> EvaluateDouble(Report rpt, Row row)
		{
			object v = await Evaluate(rpt, row).ConfigureAwait(false);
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
			ThrowIfError(v);
			return v == null ? null : await ValueText.ToString(v, rpt, row).ConfigureAwait(false);
		}

		public async Task<DateTime> EvaluateDateTime(Report rpt, Row row)
		{
			object v = await Evaluate(rpt, row).ConfigureAwait(false);
			ThrowIfError(v);
			return v == null ? DateTime.MinValue : Convert.ToDateTime(v);
		}

		public async Task<bool> EvaluateBoolean(Report rpt, Row row)
		{
			object v = await Evaluate(rpt, row).ConfigureAwait(false);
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
