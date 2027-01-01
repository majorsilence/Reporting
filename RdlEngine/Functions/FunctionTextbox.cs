
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;


namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// Reference to a Textbox data value
	/// </summary>
	[Serializable]
	internal class FunctionTextbox : IExpr
	{
		Textbox t;	
		string _expressionName;	 // name of the page header/footer expression that references this textbox
		readonly bool _isMe;		 // Me.Value of the enclosing textbox, not a ReportItems! lookup

		internal Textbox Item => t;

		/// <summary>
		/// obtain value of Textbox
		/// </summary>
		public FunctionTextbox(Textbox tb, string uniquename, bool meValue = false) 
		{
			t=tb;
			_isMe = meValue;
			if (uniquename == null)	
				return;
			_expressionName = uniquename;
			// We need to register this expression with the Textbox
			tb.AddExpressionReference(uniquename);
		}

		public TypeCode GetTypeCode()
		{
			return TypeCode.Object;
		}

		public Task<bool> IsConstant()
		{
			return Task.FromResult(false);
		}

		public Task<IExpr> ConstantOptimization()
		{	// not a constant expression
			return Task.FromResult(this as IExpr);
		}

		// Evaluate the value for the expression
		public async Task<object> Evaluate(Report rpt, Row row)
		{
			if (_expressionName != null && !_isMe && rpt != null && rpt.CurrentPage != null)
			{
				// A page header/footer sees only the instance of the textbox on the page
				// being drawn; it has no value there when the textbox was not on it. Instances
				// are kept per textbox so a standalone textbox and a table textbox in the same
				// header expression do not take each other's rows.
				Rows rows = rpt.GetPageExpressionRows(_expressionName, t);
				if (rows == null || rows.Data == null || rows.Data.Count == 0)
					return null;
				if (row == null || !rows.Data.Contains(row))
				{
					Row match = null;
					if (row != null && row.Data != null)
					{
						foreach (Row candidate in rows.Data)
						{
							if (candidate != null && ReferenceEquals(candidate.Data, row.Data))
							{
								match = candidate;
								break;
							}
						}
					}
					row = match ?? rows.Data[0];
				}
			}
			return await t.Evaluate(rpt, row).ConfigureAwait(false);
		}
		
		public async Task<double> EvaluateDouble(Report rpt, Row row)
		{
			object result = await Evaluate(rpt, row).ConfigureAwait(false);
			if (result is string text)
				return NumericText.ParseDouble(text, await NumericText.GetCulture(rpt, row).ConfigureAwait(false));
			return Convert.ToDouble(result);
		}
		
		public async Task<decimal> EvaluateDecimal(Report rpt, Row row)
		{
			object result = await Evaluate(rpt, row).ConfigureAwait(false);
			if (result is string text)
				return NumericText.ParseDecimal(text, await NumericText.GetCulture(rpt, row).ConfigureAwait(false));
			return Convert.ToDecimal(result);
		}

        public async Task<int> EvaluateInt32(Report rpt, Row row)
        {
            object result = await Evaluate(rpt, row).ConfigureAwait(false);
            if (result is string text)
                return NumericText.ParseInt32(text, await NumericText.GetCulture(rpt, row).ConfigureAwait(false));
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

		public async Task<bool> EvaluateBoolean(Report rpt, Row row)
		{
			object result = await Evaluate(rpt, row).ConfigureAwait(false);
			return Convert.ToBoolean(result);
		}
	}
}
