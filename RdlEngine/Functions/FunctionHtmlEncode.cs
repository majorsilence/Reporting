using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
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

		private static readonly HashSet<string> VoidTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"br", "hr"
		};

		private static readonly HashSet<string> BlockTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"p", "div", "ul", "ol", "li", "hr", "h1", "h2", "h3", "h4", "h5", "h6"
		};

		private static readonly HashSet<string> SafeTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"b", "strong", "i", "cite", "var", "em", "code", "samp", "kbd", "big", "small",
			"u", "s", "h1", "h2", "h3", "h4", "h5", "h6",
			"br", "p", "div", "span", "font", "a", "ul", "ol", "li", "hr"
		};

		private static readonly HashSet<string> SafeCssProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"color", "background-color", "font-family", "font-size", "font-style", "font-weight",
			"text-decoration", "line-height", "text-align", "margin-left", "margin-right",
			"margin-top", "margin-bottom", "text-indent"
		};

		/// <summary>
		/// Reduces an HTML-marked run to the small HTML subset the report accepts, so field data
		/// cannot close an attribute or introduce a script or an image fetch. Text outside the
		/// allowed tags is kept; an unsupported tag is dropped and a dangerous element and its
		/// contents are dropped.
		/// </summary>
		internal static string Sanitize(string value)
		{
			if (string.IsNullOrEmpty(value))
				return string.Empty;
			var sb = new StringBuilder(value.Length);
			var openTags = new List<string>();
			int i = 0;
			while (i < value.Length)
			{
				char c = value[i];
				if (c != '<')
				{
					sb.Append(c);
					i++;
					continue;
				}
				if (i + 3 < value.Length && value[i + 1] == '!' && value[i + 2] == '-' && value[i + 3] == '-')
				{
					int commentEnd = value.IndexOf("-->", i + 4, StringComparison.Ordinal);
					i = commentEnd < 0 ? value.Length : commentEnd + 3;
					continue;
				}
				bool closing = i + 1 < value.Length && value[i + 1] == '/';
				int p = i + (closing ? 2 : 1);
				if (p >= value.Length || !char.IsLetter(value[p]))
				{
					sb.Append("&lt;");
					i++;
					continue;
				}
				int nameStart = p;
				while (p < value.Length && (char.IsLetterOrDigit(value[p]) || value[p] == '-' || value[p] == ':'))
					p++;
				string name = value.Substring(nameStart, p - nameStart).ToLowerInvariant();
				if (name.Length == 0)
				{
					sb.Append("&lt;");
					i++;
					continue;
				}
				int j = p;
				char quote = '\0';
				while (j < value.Length)
				{
					char q = value[j];
					if (quote != '\0')
					{
						if (q == quote)
							quote = '\0';
					}
					else if (q == '"' || q == '\'')
						quote = q;
					else if (q == '>')
						break;
					j++;
				}
				if (j >= value.Length)
				{
					// There is no closing '>' anywhere after this '<', so no later tag can be
					// valid either. Escape the whole suffix once instead of rescanning it.
					sb.Append("&lt;");
					for (int k = i + 1; k < value.Length; k++)
						sb.Append(value[k] == '<' ? "&lt;" : value[k].ToString());
					break;
				}
				string attributes = value.Substring(p, j - p).Trim();
				bool selfClose = attributes.EndsWith("/", StringComparison.Ordinal);
				if (selfClose)
					attributes = attributes.Substring(0, attributes.Length - 1).TrimEnd();
				i = j + 1;
				if (name == "script" || name == "style")
				{
					if (!closing)
					{
						int endTag = value.IndexOf("</" + name, i, StringComparison.OrdinalIgnoreCase);
						if (endTag < 0)
							i = value.Length;
						else
						{
							int end = value.IndexOf('>', endTag);
							i = end < 0 ? value.Length : end + 1;
						}
					}
					continue;
				}
				if (!SafeTags.Contains(name))
					continue;
				if (closing)
				{
					int match = openTags.LastIndexOf(name);
					if (match < 0)
						continue;
					CloseFrom(sb, openTags, match);
					continue;
				}
				if (BlockTags.Contains(name))
				{
					int pIndex = openTags.LastIndexOf("p");
					if (pIndex >= 0)
						CloseFrom(sb, openTags, pIndex);
				}
				if (name == "li")
				{
					int bound = Math.Max(openTags.LastIndexOf("ul"), openTags.LastIndexOf("ol"));
					for (int k = openTags.Count - 1; k > bound; k--)
					{
						if (openTags[k] == "li")
						{
							CloseFrom(sb, openTags, k);
							break;
						}
					}
				}
				sb.Append('<').Append(name).Append(SafeAttributes(name, attributes));
				bool isVoid = VoidTags.Contains(name);
				if (selfClose || isVoid)
				{
					sb.Append('/');
					sb.Append('>');
					continue;
				}
				sb.Append('>');
				openTags.Add(name);
			}
			for (int k = openTags.Count - 1; k >= 0; k--)
				sb.Append("</").Append(openTags[k]).Append('>');
			return sb.ToString();
		}

		private static void CloseFrom(StringBuilder sb, List<string> openTags, int index)
		{
			for (int k = openTags.Count - 1; k >= index; k--)
				sb.Append("</").Append(openTags[k]).Append('>');
			openTags.RemoveRange(index, openTags.Count - index);
		}

		private static string SafeAttributes(string tag, string attributes)
		{
			var sb = new StringBuilder();
			int k = 0;
			while (k < attributes.Length)
			{
				while (k < attributes.Length && char.IsWhiteSpace(attributes[k]))
					k++;
				if (k >= attributes.Length)
					break;
				int start = k;
				while (k < attributes.Length && !char.IsWhiteSpace(attributes[k]) && attributes[k] != '=')
					k++;
				string name = attributes.Substring(start, k - start).ToLowerInvariant();
				while (k < attributes.Length && char.IsWhiteSpace(attributes[k]))
					k++;
				string value = null;
				if (k < attributes.Length && attributes[k] == '=')
				{
					k++;
					while (k < attributes.Length && char.IsWhiteSpace(attributes[k]))
						k++;
					if (k < attributes.Length && (attributes[k] == '"' || attributes[k] == '\''))
					{
						char q = attributes[k++];
						int vs = k;
						while (k < attributes.Length && attributes[k] != q)
							k++;
						value = attributes.Substring(vs, k - vs);
						if (k < attributes.Length)
							k++;
					}
					else
					{
						int vs = k;
						while (k < attributes.Length && !char.IsWhiteSpace(attributes[k]))
							k++;
						value = attributes.Substring(vs, k - vs);
					}
				}
				if (name.Length == 0 || value == null || value.Length == 0)
					continue;
				string decoded = WebUtility.HtmlDecode(value);
				if (name == "style")
				{
					string css = SafeStyle(decoded);
					if (css.Length > 0)
						sb.Append(" style=\"").Append(WebUtility.HtmlEncode(css)).Append('"');
				}
				else if (tag == "a" && name == "href")
				{
					if (SafeUrl(decoded))
						sb.Append(" href=\"").Append(WebUtility.HtmlEncode(decoded.Trim())).Append('"');
				}
				else if (tag == "font" && (name == "color" || name == "face" || name == "size"))
				{
					if (SafeValueChars(decoded))
						sb.Append(' ').Append(name).Append("=\"").Append(WebUtility.HtmlEncode(decoded.Trim())).Append('"');
				}
				else if ((tag == "p" || tag == "div") && name == "align")
				{
					string a = decoded.Trim().ToLowerInvariant();
					if (a == "left" || a == "center" || a == "right" || a == "justify")
						sb.Append(" align=\"").Append(a).Append('"');
				}
			}
			return sb.ToString();
		}

		private static string SafeStyle(string style)
		{
			var sb = new StringBuilder();
			foreach (string item in style.Split(';'))
			{
				int colon = item.IndexOf(':');
				if (colon <= 0)
					continue;
				string property = item.Substring(0, colon).Trim().ToLowerInvariant();
				string value = item.Substring(colon + 1).Trim();
				if (!SafeCssProperties.Contains(property) || value.Length == 0 || !SafeValueChars(value))
					continue;
				if (sb.Length > 0)
					sb.Append(';');
				sb.Append(property).Append(':').Append(value);
			}
			return sb.ToString();
		}

		private static bool SafeValueChars(string value)
		{
			for (int i = 0; i < value.Length; i++)
			{
				char c = value[i];
				if (char.IsLetterOrDigit(c) || c == ' ' || c == '#' || c == '.' || c == ',' || c == '%' ||
					c == '-' || c == '+' || c == '/' || c == '\'' || c == '"' || c == ':' || c == '_')
					continue;
				return false;
			}
			return true;
		}

		private static bool SafeUrl(string value)
		{
			string url = value.Trim();
			if (url.Length == 0)
				return false;
			for (int i = 0; i < url.Length; i++)
				if (char.IsControl(url[i]))
					return false;
			string lower = url.ToLowerInvariant();
			if (lower.StartsWith("http://", StringComparison.Ordinal) || lower.StartsWith("https://", StringComparison.Ordinal) ||
				lower.StartsWith("mailto:", StringComparison.Ordinal) || lower.StartsWith("ftp:", StringComparison.Ordinal) ||
				lower.StartsWith("tel:", StringComparison.Ordinal) || lower.StartsWith("/", StringComparison.Ordinal) ||
				lower.StartsWith("#", StringComparison.Ordinal) || lower.StartsWith("./", StringComparison.Ordinal) ||
				lower.StartsWith("../", StringComparison.Ordinal))
				return true;
			int colon = lower.IndexOf(':');
			int slash = lower.IndexOf('/');
			int query = lower.IndexOf('?');
			int first = slash < 0 ? query : slash;
			return colon < 0 || (first >= 0 && first < colon);
		}
	}

	/// <summary>Maps an evaluated RDL font weight to a safe CSS value for the HTML style attribute.</summary>
	[Serializable]
	internal class FunctionCssFontWeight : IExpr
	{
		private readonly IExpr _arg;

		public FunctionCssFontWeight(IExpr arg)
		{
			_arg = arg;
		}

		public TypeCode GetTypeCode() => TypeCode.String;

		public Task<bool> IsConstant() => Task.FromResult(false);

		public Task<IExpr> ConstantOptimization() => Task.FromResult<IExpr>(this);

		public async Task<object> Evaluate(Report rpt, Row row) => await EvaluateString(rpt, row).ConfigureAwait(false);

		public async Task<double> EvaluateDouble(Report rpt, Row row) => Convert.ToDouble(await EvaluateString(rpt, row).ConfigureAwait(false));

		public async Task<decimal> EvaluateDecimal(Report rpt, Row row) => Convert.ToDecimal(await EvaluateString(rpt, row).ConfigureAwait(false));

		public async Task<int> EvaluateInt32(Report rpt, Row row) => Convert.ToInt32(await EvaluateString(rpt, row).ConfigureAwait(false));

		public async Task<string> EvaluateString(Report rpt, Row row) => Map(await _arg.EvaluateString(rpt, row).ConfigureAwait(false));

		public async Task<DateTime> EvaluateDateTime(Report rpt, Row row) => Convert.ToDateTime(await EvaluateString(rpt, row).ConfigureAwait(false));

		public async Task<bool> EvaluateBoolean(Report rpt, Row row) => Convert.ToBoolean(await EvaluateString(rpt, row).ConfigureAwait(false));

		internal static string Map(string value)
		{
			switch ((value ?? string.Empty).Trim().ToLowerInvariant())
			{
				case "thin": return "100";
				case "extralight":
				case "ultralight": return "200";
				case "light": return "300";
				case "normal": return "normal";
				case "medium": return "500";
				case "semibold":
				case "demibold": return "600";
				case "bold": return "bold";
				case "extrabold":
				case "ultrabold": return "800";
				case "heavy":
				case "black": return "900";
				case "bolder": return "bolder";
				case "lighter": return "lighter";
				case "100":
				case "200":
				case "300":
				case "400":
				case "500":
				case "600":
				case "700":
				case "800":
				case "900": return value.Trim();
				default: return "normal";
			}
		}
	}

	/// <summary>Evaluates an expression-valued run style to a safe CSS value.</summary>
	[Serializable]
	internal class FunctionCssValue : IExpr
	{
		private readonly int _kind;
		private readonly IExpr _arg;

		public FunctionCssValue(int kind, IExpr arg)
		{
			_kind = kind;
			_arg = arg;
		}

		public TypeCode GetTypeCode() => TypeCode.String;

		public Task<bool> IsConstant() => Task.FromResult(false);

		public Task<IExpr> ConstantOptimization() => Task.FromResult<IExpr>(this);

		public async Task<object> Evaluate(Report rpt, Row row) => await EvaluateString(rpt, row).ConfigureAwait(false);

		public async Task<double> EvaluateDouble(Report rpt, Row row) => Convert.ToDouble(await EvaluateString(rpt, row).ConfigureAwait(false));

		public async Task<decimal> EvaluateDecimal(Report rpt, Row row) => Convert.ToDecimal(await EvaluateString(rpt, row).ConfigureAwait(false));

		public async Task<int> EvaluateInt32(Report rpt, Row row) => Convert.ToInt32(await EvaluateString(rpt, row).ConfigureAwait(false));

		public async Task<DateTime> EvaluateDateTime(Report rpt, Row row) => Convert.ToDateTime(await EvaluateString(rpt, row).ConfigureAwait(false));

		public async Task<bool> EvaluateBoolean(Report rpt, Row row) => Convert.ToBoolean(await EvaluateString(rpt, row).ConfigureAwait(false));

		public async Task<string> EvaluateString(Report rpt, Row row)
		{
			object raw = await _arg.Evaluate(rpt, row).ConfigureAwait(false);
			string value = Convert.ToString(raw)?.Trim() ?? string.Empty;
			switch (_kind)
			{
				case 0:
					if (value.Length == 0)
						return "Arial";
					foreach (char c in value)
						if (!(char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' || c == ','))
							return "Arial";
					return value;
				case 1:
					try
					{
						float points = new RSize(null, value).Points;
						if (points > 0f)
							return points.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "pt";
					}
					catch { }
					return "10pt";
				case 2:
					var color = XmlUtil.ColorFromHtml(value, System.Drawing.Color.Black, null);
					return "#" + color.R.ToString("X2") + color.G.ToString("X2") + color.B.ToString("X2");
				default:
					switch (value.ToLowerInvariant())
					{
						case "underline": return "underline";
						case "overline": return "overline";
						case "linethrough":
						case "line-through": return "line-through";
						default: return "none";
					}
			}
		}
	}

	/// <summary>
	/// Evaluates the pieces of a rich-text HtmlValue once each, in order, escaping plain runs and
	/// sanitising HTML-marked runs. Mode letters: m is trusted markup (spans, CSS), p is a plain
	/// run, r is an HTML-marked run, b is trusted markup that starts a new line.
	/// </summary>
	[Serializable]
	internal class FunctionHtmlMarkup : IExpr
	{
		private readonly IExpr[] _args;

		public FunctionHtmlMarkup(IExpr[] args)
		{
			_args = args;
		}

		public TypeCode GetTypeCode() => TypeCode.String;

		public Task<bool> IsConstant() => Task.FromResult(false);

		public Task<IExpr> ConstantOptimization() => Task.FromResult<IExpr>(this);

		public async Task<object> Evaluate(Report rpt, Row row) => await EvaluateString(rpt, row).ConfigureAwait(false);

		public async Task<double> EvaluateDouble(Report rpt, Row row) => Convert.ToDouble(await EvaluateString(rpt, row).ConfigureAwait(false));

		public async Task<decimal> EvaluateDecimal(Report rpt, Row row) => Convert.ToDecimal(await EvaluateString(rpt, row).ConfigureAwait(false));

		public async Task<int> EvaluateInt32(Report rpt, Row row) => Convert.ToInt32(await EvaluateString(rpt, row).ConfigureAwait(false));

		public async Task<string> EvaluateString(Report rpt, Row row)
		{
			var sb = new StringBuilder();
			bool atLineStart = true;
			for (int i = 0; i + 1 < _args.Length; i += 2)
			{
				string mode = await _args[i].EvaluateString(rpt, row).ConfigureAwait(false);
				string value = await _args[i + 1].EvaluateString(rpt, row).ConfigureAwait(false) ?? string.Empty;
				switch (mode)
				{
					case "p":
						sb.Append(FunctionHtmlEncode.EscapePlain(value, atLineStart));
						atLineStart = string.IsNullOrEmpty(value) || value.EndsWith("\n", StringComparison.Ordinal) || value.EndsWith("\r", StringComparison.Ordinal);
						break;
					case "r":
						string sanitized = FunctionHtmlEncode.Sanitize(value);
						sb.Append(sanitized);
						if (!string.IsNullOrEmpty(sanitized))
							atLineStart = sanitized.EndsWith("\n", StringComparison.Ordinal) || sanitized.EndsWith("\r", StringComparison.Ordinal)
								|| sanitized.EndsWith("<br/>", StringComparison.OrdinalIgnoreCase) || sanitized.EndsWith("<br>", StringComparison.OrdinalIgnoreCase);
						break;
					case "b":
						sb.Append(value);
						atLineStart = true;
						break;
					default:
						sb.Append(value);
						break;
				}
			}
			return sb.ToString();
		}

		public async Task<DateTime> EvaluateDateTime(Report rpt, Row row) => Convert.ToDateTime(await EvaluateString(rpt, row).ConfigureAwait(false));

		public async Task<bool> EvaluateBoolean(Report rpt, Row row) => Convert.ToBoolean(await EvaluateString(rpt, row).ConfigureAwait(false));
	}
}
