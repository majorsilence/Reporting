

using System;
using System.Text;
using System.Threading.Tasks;
using System.Xml;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// Defines information needed for creating links to URLs in a report.  Primarily HTML.
	///</summary>
	[Serializable]
	internal class Drillthrough : ReportLink
	{
		string _ReportName;	// URL The path of the drillthrough report. Paths may be
							// absolute or relative.
		DrillthroughParameters _DrillthroughParameters;	// Parameters to the drillthrough report		
	
		internal Drillthrough(ReportDefn r, ReportLink p, XmlNode xNode) : base(r, p)
		{
			_ReportName=null;
			_DrillthroughParameters=null;

			// Loop thru all the child nodes
			foreach(XmlNode xNodeLoop in xNode.ChildNodes)
			{
				if (xNodeLoop.NodeType != XmlNodeType.Element)
					continue;
				switch (xNodeLoop.Name.ToLowerInvariant())
				{
					case "reportname":
						_ReportName = xNodeLoop.InnerText;
						break;
					case "parameters":
						_DrillthroughParameters = new DrillthroughParameters(r, this, xNodeLoop);
						break;
					default:
						break;
				}
			}
			if (_ReportName == null)
				OwnerReport.rl.LogError(8, "Drillthrough requires the ReportName element.");
		}
		
		async override internal Task FinalPass()
		{
			if (_DrillthroughParameters != null)
                await _DrillthroughParameters.FinalPass().ConfigureAwait(false);
			return;
		}

		/// <summary>
		/// The address of the report to open: its file name, then the parameters as a query string
		/// with their values escaped, such as <c>Orders.rdl?CustomerId=42&amp;Region=New%20York</c>.
		/// With <paramref name="viaPage"/> it is an argument of the ASP page that shows reports.
		/// </summary>
		internal async Task<string> LinkValue(Report rpt, Row r, bool viaPage)
		{
			if (string.IsNullOrEmpty(_ReportName))
				return null;

			var link = new StringBuilder();
			if (viaPage)
				link.Append("Default.aspx?rs:url=");
			link.Append(_ReportName);
			if (!_ReportName.EndsWith(".rdl", StringComparison.OrdinalIgnoreCase))
				link.Append(".rdl");
			if (_DrillthroughParameters == null)
				return link.ToString();

			char separator = viaPage ? '&' : '?';		// the page has an argument already
			foreach (DrillthroughParameter dtp in _DrillthroughParameters.Items)
			{
				if (await dtp.OmitValue(rpt, r).ConfigureAwait(false))
					continue;
				string value = await dtp.ValueValue(rpt, r).ConfigureAwait(false);
				link.Append(separator).Append(Uri.EscapeDataString(dtp.Name.Nm))
					.Append('=').Append(Uri.EscapeDataString(value ?? ""));
				separator = '&';
			}
			return link.ToString();
		}

		internal string ReportName
		{
			get { return  _ReportName; }
			set {  _ReportName = value; }
		}

		internal DrillthroughParameters DrillthroughParameters
		{
			get { return  _DrillthroughParameters; }
			set {  _DrillthroughParameters = value; }
		}
	}
}
