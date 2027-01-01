
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;


namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// iif function of the form iif(boolean, expr1, expr2)
	/// </summary>
	[Serializable]
	internal class FunctionIif : IExpr, IUntypedValue
	{
		IExpr _If;		// boolean expression
		IExpr _IfTrue;		// result if true
		IExpr _IfFalse;		// result if false

		/// <summary>
		/// Handle iif operator
		/// </summary>
		public FunctionIif(IExpr ife, IExpr ifTrue, IExpr ifFalse) 
		{
			_If = ife;
			_IfTrue = ifTrue;
			_IfFalse = ifFalse;
		}

		public TypeCode GetTypeCode()
		{
			TypeCode tc = _IfTrue.GetTypeCode();
			return tc == _IfFalse.GetTypeCode() ? tc : TypeCode.Object;
		}

		public bool IsUntyped => FunctionPlusUntyped.IsUntyped(_IfTrue) || FunctionPlusUntyped.IsUntyped(_IfFalse);

		public async Task<bool> IsConstant()
		{
			return await _If.IsConstant().ConfigureAwait(false) && await _IfTrue.IsConstant().ConfigureAwait(false) && await _IfFalse.IsConstant().ConfigureAwait(false);
		}

		public async Task<IExpr> ConstantOptimization()
		{
			_If = await _If.ConstantOptimization().ConfigureAwait(false);
			_IfTrue = await _IfTrue.ConstantOptimization().ConfigureAwait(false);
			_IfFalse = await _IfFalse.ConstantOptimization().ConfigureAwait(false);

			if (await _If.IsConstant().ConfigureAwait(false))
			{
				bool result = await _If.EvaluateBoolean(null, null).ConfigureAwait(false);
				return result? _IfTrue: _IfFalse;
			}

			return this;
		}

		// Evaluate is for interpretation  (and is relatively slow)
		public async Task<object> Evaluate(Report rpt, Row row)
		{
			bool result = await _If.EvaluateBoolean(rpt, row).ConfigureAwait(false);
			if (result)
				return await _IfTrue.Evaluate(rpt, row).ConfigureAwait(false);

			return await _IfFalse.Evaluate(rpt, row).ConfigureAwait(false);
		}

		public async Task<bool> EvaluateBoolean(Report rpt, Row row)
		{
			object result = await Evaluate(rpt, row).ConfigureAwait(false);
			return Convert.ToBoolean(result);
		}
		
		public async Task<double> EvaluateDouble(Report rpt, Row row)
		{
			object result = await Evaluate(rpt, row).ConfigureAwait(false);
			return Convert.ToDouble(result);
		}
		
		public async Task<decimal> EvaluateDecimal(Report rpt, Row row)
		{
			object result = await Evaluate(rpt, row).ConfigureAwait(false);
			return Convert.ToDecimal(result);
		}

        public async Task<int> EvaluateInt32(Report rpt, Row row)
        {
            object result = await Evaluate(rpt, row).ConfigureAwait(false);
            return Convert.ToInt32(result);
        }

		public async Task<string> EvaluateString(Report rpt, Row row)
		{
			object result = await Evaluate(rpt, row).ConfigureAwait(false);
			return await ValueText.ToString(result, rpt, row).ConfigureAwait(false);
		}

		public async Task<DateTime> EvaluateDateTime(Report rpt, Row row)
		{
			object result = await Evaluate(rpt, row).ConfigureAwait(false);
			return Convert.ToDateTime(result);
		}
	}
}
