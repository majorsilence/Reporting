
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;


namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// IsMissing attribute
	/// </summary>
	[Serializable]
	internal class FunctionFieldIsMissing : FunctionField
	{
		/// <summary>
		/// Determine if value of Field is available
		/// </summary>
		public FunctionFieldIsMissing(Field fld) : base(fld)
		{
		}
		public FunctionFieldIsMissing(string method) : base(method)
		{
		}

		public override TypeCode GetTypeCode()
		{
			return TypeCode.Boolean;
		}

		public override bool IsUntyped => false;

		public override Task<bool> IsConstant()
		{
			return Task.FromResult(false);
		}

		public override Task<IExpr> ConstantOptimization()
		{	
			return Task.FromResult(this as IExpr);	// not a constant
		}

		// 
		public override async Task<object> Evaluate(Report rpt, Row row)
		{
			return await EvaluateBoolean(rpt, row).ConfigureAwait(false);
		}
		
		public override async Task<double> EvaluateDouble(Report rpt, Row row)
		{
			return await EvaluateBoolean(rpt, row).ConfigureAwait(false) ? 1: 0;
		}
		
		public override async Task<decimal> EvaluateDecimal(Report rpt, Row row)
		{
			return await EvaluateBoolean(rpt, row).ConfigureAwait(false) ? 1m: 0m;
		}

		public override async Task<string> EvaluateString(Report rpt, Row row)
		{
			return await EvaluateBoolean(rpt, row).ConfigureAwait(false) ? "True": "False";
		}

		public override Task<DateTime> EvaluateDateTime(Report rpt, Row row)
		{
			return Task.FromResult(DateTime.MinValue);
		}

		public override Task<bool> EvaluateBoolean(Report rpt, Row row)
		{
			// IsMissing says whether the field's column was supplied with the data, not whether
			// this row's value is null: a null (or numeric NaN) is a value, not a missing column.
			if (f == null)
				return Task.FromResult(true);
			if (f.Value != null)
				return Task.FromResult(false);	// a calculated field always exists

			Row source = row;
			if (source == null && f.Parent is Fields fields && fields.Parent is DataSetDefn ds)
			{
				Rows rows = ds.Query?.GetMyData(rpt);
				if (rows?.Data != null && rows.Data.Count > 0)
					source = rows.Data[0];
			}
			if (source == null)
				return Task.FromResult(true);

			return Task.FromResult(!source.IsColumnPresent(f.ColumnNumber));
		}
	}
}
