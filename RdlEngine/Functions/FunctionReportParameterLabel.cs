
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;


namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// Obtain the runtime value of a report parameter label. For a multi-value parameter that is the list of its
	/// values' labels, as Value is the list of its values, and Label(0), Label.Count and the like read that list.
	/// </summary>
	[Serializable]
	internal class FunctionReportParameterLabel : FunctionReportParameter
	{
		/// <summary>
		/// obtain value of ReportParameter
		/// </summary>
		public FunctionReportParameterLabel(ReportParameter parm): base(parm) 
		{
		}

		public override TypeCode GetTypeCode()
		{
            switch (this.ParameterMethod)
            {
                case ReportParameterMethodEnum.Value:
                    return p.MultiValue ? base.GetTypeCode() : TypeCode.String;
                case ReportParameterMethodEnum.Index:
                    return TypeCode.String;
                default:
                    return base.GetTypeCode();
            }
		}

		public override Task<bool> IsConstant()
		{
			return Task.FromResult(false);
		}

		public override Task<IExpr> ConstantOptimization()
		{	// not a constant expression
			return Task.FromResult(this as IExpr);
		}

		// Evaluate is for interpretation  (and is relatively slow)
		public async override Task<object> Evaluate(Report rpt, Row row)
		{
			if (p.MultiValue)
				return await base.Evaluate(rpt, row).ConfigureAwait(false);

			return await LabelOf(rpt, await p.GetRuntimeValue(rpt).ConfigureAwait(false)).ConfigureAwait(false);
		}

		protected override async Task<ArrayList> GetList(Report rpt)
		{
			ArrayList values = await base.GetList(rpt).ConfigureAwait(false);
			if (values == null)
				return null;

			ArrayList labels = new ArrayList(values.Count);
			foreach (object v in values)
				labels.Add(await LabelOf(rpt, v).ConfigureAwait(false));
			return labels;
		}

		// The label of one of the parameter's values: the value itself when it has none
		private async Task<string> LabelOf(Report rpt, object value)
		{
			string v = value?.ToString();

			if (p.ValidValues == null)
				return v;

			string[] displayValues = await p.ValidValues.DisplayValues(rpt).ConfigureAwait(false);
			object[] dataValues = await p.ValidValues.DataValues(rpt).ConfigureAwait(false);

			for (int i=0; i < dataValues.Length; i++)
			{
				if (IsValue(dataValues[i], value))
					return displayValues[i];
			}

			return v;
		}

		// Whether a valid value is the parameter's value: the same text, or the same once it has the parameter's
		// type, as "true" is the Boolean True and "2026-01-31" a date.
		private bool IsValue(object valid, object value)
		{
			if (valid == null || valid == DBNull.Value || value == null)
				return value == null && (valid == null || valid == DBNull.Value);
			if (valid.ToString() == value.ToString())
				return true;
			if (p.dt == TypeCode.String)
				return false;
			try
			{
				return Equals(p.ConvertToDataType(valid), value);
			}
			catch (Exception e) when (e is FormatException or InvalidCastException or OverflowException)
			{
				return false;		// not a value of the parameter's type
			}
		}
		
		public async override Task<double> EvaluateDouble(Report rpt, Row row)
		{	
			string r = await EvaluateString(rpt, row).ConfigureAwait(false);

			return r == null? double.MinValue: Convert.ToDouble(r);
		}
		
		public override async Task<decimal> EvaluateDecimal(Report rpt, Row row)
		{
			string r = await EvaluateString(rpt, row).ConfigureAwait(false);

			return r == null? decimal.MinValue: Convert.ToDecimal(r);
		}

		public async override Task<string> EvaluateString(Report rpt, Row row)
		{
			return (await Evaluate(rpt, row).ConfigureAwait(false))?.ToString();
		}

		public async override Task<DateTime> EvaluateDateTime(Report rpt, Row row)
		{
			string r = await EvaluateString(rpt, row).ConfigureAwait(false);

			return r == null? DateTime.MinValue: Convert.ToDateTime(r);
		}

		public async override Task<bool> EvaluateBoolean(Report rpt, Row row)
		{
			string r = await EvaluateString(rpt, row).ConfigureAwait(false);

			return r?.ToLower() == "true"? true: false;
		}
	}
}
