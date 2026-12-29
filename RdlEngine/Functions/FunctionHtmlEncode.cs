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
		private readonly bool _plain;
		private readonly bool _atLineStart;
		private readonly IExpr _prev;

		public FunctionHtmlEncode(IExpr arg)
		{
			_arg = arg;
		}

		public FunctionHtmlEncode(IExpr arg, bool plain, bool atLineStart = true)
		{
			_arg = arg;
			_plain = plain;
			_atLineStart = atLineStart;
		}

		public FunctionHtmlEncode(IExpr arg, IExpr prev)
		{
			_arg = arg;
			_prev = prev;
			_plain = true;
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
			if (!_plain)
				return Escape(value);
			bool atLineStart = _atLineStart;
			if (_prev != null)
			{
				string prev = await _prev.EvaluateString(rpt, row).ConfigureAwait(false);
				atLineStart = string.IsNullOrEmpty(prev)
					|| prev.EndsWith("\n", StringComparison.Ordinal)
					|| prev.EndsWith("\r", StringComparison.Ordinal);
			}
			return EscapePlain(value, atLineStart);
		}

		public async Task<DateTime> EvaluateDateTime(Report rpt, Row row) =>
			Convert.ToDateTime(await EvaluateString(rpt, row).ConfigureAwait(false));

		public async Task<bool> EvaluateBoolean(Report rpt, Row row) =>
			Convert.ToBoolean(await EvaluateString(rpt, row).ConfigureAwait(false));

		// Plain text in a rich-text box: escape as HTML, but keep significant spaces
		// (leading spaces and extra spaces in a run) as non-breaking spaces so the HTML
		// layout does not discard or collapse them. A single space between words stays
		// ordinary, so wrapping is unchanged.
		internal static string EscapePlain(string value, bool atLineStart = true)
		{
			if (string.IsNullOrEmpty(value))
				return string.Empty;

			var sb = new System.Text.StringBuilder(value.Length);
			bool lineStart = atLineStart;
			for (int i = 0; i < value.Length; i++)
			{
				char c = value[i];
				if (c == ' ')
				{
					int j = i;
					while (j < value.Length && value[j] == ' ')
						j++;
					int count = j - i;
					if (lineStart)
					{
						for (int k = 0; k < count; k++)
							sb.Append("&nbsp;");
					}
					else
					{
						sb.Append(' ');
						for (int k = 1; k < count; k++)
							sb.Append("&nbsp;");
					}
					i = j - 1;
					continue;
				}
				switch (c)
				{
					case '&': sb.Append("&amp;"); lineStart = false; break;
					case '<': sb.Append("&lt;"); lineStart = false; break;
					case '>': sb.Append("&gt;"); lineStart = false; break;
					case '"': sb.Append("&quot;"); lineStart = false; break;
					case '\r':
						if (i + 1 < value.Length && value[i + 1] == '\n')
							i++;
						sb.Append("<br/>");
						lineStart = true;
						break;
					case '\n': sb.Append("<br/>"); lineStart = true; break;
					default: sb.Append(c); lineStart = false; break;
				}
			}
			return sb.ToString();
		}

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
