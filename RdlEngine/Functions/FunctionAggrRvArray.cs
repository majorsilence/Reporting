using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;


namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// Aggregate function: RunningValue Aggregate
	/// </summary>
	[Serializable]
	internal class FunctionAggrRvArray : FunctionAggr, IExpr, ICacheData
	{
		string _key;			// key for cache of data between invocations
		/// <summary>
		/// Aggregate function: RunningValue(expr, Aggregate, scope) returns the values of the
		///		expression within the scope up to that row, in order, as Aggregate returns all of
		///		them: Join(RunningValue(Fields!Line.Value, Aggregate, "Group1"), ", ") is the list
		///		of the group's lines so far. Each row gets its own array; a row read later does
		///		not change what an earlier row returned.
		///	Return type is Object (an ArrayList).
		/// </summary>
        public FunctionAggrRvArray(List<ICacheData> dataCache, IExpr e, object scp)
            : base(e, scp)
		{
			_key = "aggrrvarray" + Interlocked.Increment(ref Parser.Counter).ToString();
			dataCache.Add(this);
		}

		public TypeCode GetTypeCode()
		{
			return TypeCode.Object;
		}

		public async Task<object> Evaluate(Report rpt, Row row)
		{
			RowEnumerable re = this.GetDataScope(rpt, row, out bool bSave);
			if (NoRows(re))
				return null;

			return await RunningState(rpt, _key, row, re,
				async (r, s) =>
				{
					object v = await _Expr.Evaluate(rpt, r).ConfigureAwait(false);
					ArrayList soFar = s as ArrayList;
					ArrayList ar = soFar == null ? new ArrayList() : new ArrayList(soFar);
					ar.Add(v);
					return (object)ar;
				}).ConfigureAwait(false);
		}

		public Task<double> EvaluateDouble(Report rpt, Row row)
		{
			return Task.FromResult(double.MinValue);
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
			return VBFunctions.Join(await Evaluate(rpt, row).ConfigureAwait(false), "");
		}

		public Task<DateTime> EvaluateDateTime(Report rpt, Row row)
		{
            return Task.FromResult(DateTime.MinValue);
		}

		#region ICacheData Members

		public void ClearCache(Report rpt)
		{
			rpt.Cache.Remove(_key);
		}

		#endregion
	}
}
