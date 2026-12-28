using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;


namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// Relational operator "Is": true when both operands are Nothing; for two non-null operands
	/// it compares as equality did. Visual Basic's "=" treats Nothing as the other side's
	/// default, so "Is Nothing" needs this path of its own.
	/// </summary>
	[Serializable]
	internal class FunctionRelopIs : FunctionBinary, IExpr
	{
		public FunctionRelopIs(IExpr lhs, IExpr rhs) 
		{
			_lhs = lhs;
			_rhs = rhs;
		}

		public TypeCode GetTypeCode()
		{
			return TypeCode.Boolean;
		}

		public async Task<IExpr> ConstantOptimization()
		{
			_lhs = await _lhs.ConstantOptimization().ConfigureAwait(false);
			_rhs = await _rhs.ConstantOptimization().ConfigureAwait(false);
			if (await _lhs.IsConstant().ConfigureAwait(false) && await _rhs.IsConstant().ConfigureAwait(false))
			{
				bool b = await EvaluateBoolean(null, null).ConfigureAwait(false);
				return new ConstantBoolean(b);
			}

			return this;
		}

		// Evaluate is for interpretation  (and is relatively slow)
		public async Task<object> Evaluate(Report rpt, Row row)
		{
			return await EvaluateBoolean(rpt, row).ConfigureAwait(false);
		}

		public async Task<bool> EvaluateBoolean(Report rpt, Row row)
		{
			object left = await _lhs.Evaluate(rpt, row).ConfigureAwait(false);
			object right = await _rhs.Evaluate(rpt, row).ConfigureAwait(false);
			bool leftNothing = IsNothingValue(left);
			bool rightNothing = IsNothingValue(right);
			if (leftNothing || rightNothing)
				return leftNothing && rightNothing;
			return Filter.ApplyCompare(_lhs.GetTypeCode(), left, right) == 0;
		}
		
		public Task<double> EvaluateDouble(Report rpt, Row row)
		{
			return Task.FromResult(double.NaN);
		}
		
		public Task<decimal> EvaluateDecimal(Report rpt, Row row)
		{
			return Task.FromResult(decimal.MinValue);
		}

        public Task<int> EvaluateInt32(Report rpt, Row row)
        {
            return Task.FromResult(int.MinValue);
        }

		public async Task<string> EvaluateString(Report rpt, Row row)
		{
			bool result = await EvaluateBoolean(rpt, row).ConfigureAwait(false);
			return result.ToString();
		}

		public Task<DateTime> EvaluateDateTime(Report rpt, Row row)
		{
			return Task.FromResult(DateTime.MinValue);
		}
	}
}
