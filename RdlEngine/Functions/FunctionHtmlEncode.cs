using System;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;

namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// Escapes a value for display in html text, turning line breaks into &lt;br/&gt;.
	/// </summary>
	[Serializable]
	internal class FunctionHtmlEncode : IExpr
	{
		private readonly IExpr _arg;

		public FunctionHtmlEncode(IExpr arg)
		{
			_arg = arg;
		}

		public TypeCode GetTypeCode() => TypeCode.String;

		public Task<bool> IsConstant() => Task.FromResult(false);

		public Task<IExpr> ConstantOptimization() => Task.FromResult<IExpr>(this);

		public async Task<object> Evaluate(Report rpt, Row row) =>
			await EvaluateString(rpt, row).ConfigureAwait(false);

		public async Task<double> EvaluateDouble(Report rpt, Row row) =>
			Convert.ToDouble(await EvaluateString(rpt, row).ConfigureAwait(false));

		public async Task<decimal> EvaluateDecimal(Report rpt, Row row) =>
			Convert.ToDecimal(await EvaluateString(rpt, row).ConfigureAwait(false));

		public async Task<int> EvaluateInt32(Report rpt, Row row) =>
			Convert.ToInt32(await EvaluateString(rpt, row).ConfigureAwait(false));

		public async Task<string> EvaluateString(Report rpt, Row row)
		{
			string value = await _arg.EvaluateString(rpt, row).ConfigureAwait(false);
			return Escape(value);
		}

		public async Task<DateTime> EvaluateDateTime(Report rpt, Row row) =>
			Convert.ToDateTime(await EvaluateString(rpt, row).ConfigureAwait(false));

		public async Task<bool> EvaluateBoolean(Report rpt, Row row) =>
			Convert.ToBoolean(await EvaluateString(rpt, row).ConfigureAwait(false));

		internal static string Escape(string value)
		{
			if (string.IsNullOrEmpty(value))
				return string.Empty;

			var sb = new System.Text.StringBuilder(value.Length);
			for (int i = 0; i < value.Length; i++)
			{
				char c = value[i];
				switch (c)
				{
					case '&': sb.Append("&amp;"); break;
					case '<': sb.Append("&lt;"); break;
					case '>': sb.Append("&gt;"); break;
					case '"': sb.Append("&quot;"); break;
					case '\r':
						if (i + 1 < value.Length && value[i + 1] == '\n')
							i++;
						sb.Append("<br/>");
						break;
					case '\n': sb.Append("<br/>"); break;
					default: sb.Append(c); break;
				}
			}
			return sb.ToString();
		}
	}
}
