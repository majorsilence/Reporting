

using System;
using System.Threading.Tasks;
using System.Xml;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// Chart plot area style.
	///</summary>
	[Serializable]
	internal class PlotArea : ReportLink
	{
		Style _Style;	// Defines borders and background for the plot area		
		double[] _Bounds;	// Left, top, right and bottom of the plot area as fractions of the chart, or null
	
		internal PlotArea(ReportDefn r, ReportLink p, XmlNode xNode) : base(r, p)
		{
			_Style=null;

			// Loop thru all the child nodes
			foreach(XmlNode xNodeLoop in xNode.ChildNodes)
			{
				if (xNodeLoop.NodeType != XmlNodeType.Element)
					continue;
				switch (xNodeLoop.Name.ToLowerInvariant())
				{
					case "style":
						_Style = new Style(r, this, xNodeLoop);
						break;
					case "bounds":
					case "fyi:bounds":
						_Bounds = ParseBounds(xNodeLoop.InnerText);
						if (_Bounds == null)
							OwnerReport.rl.LogError(4, "PlotArea Bounds '" + xNodeLoop.InnerText + "' is not four percentages (left top right bottom); ignored.");
						break;
					default:
						// don't know this element - log it
						OwnerReport.rl.LogError(4, "Unknown PlotArea element '" + xNodeLoop.Name + "' ignored.");
						break;
				}
			}
		}
		
		async override internal Task FinalPass()
		{
			if (_Style != null)
                await _Style.FinalPass().ConfigureAwait(false);
			return;
		}

		/// <summary>
		/// Where the plot area's frame sits in the chart: its left, top, right and bottom edges
		/// as fractions of the chart's width and height from the top left corner (the Bounds
		/// element, four percentages). Null leaves the plot area to the room the title, axis
		/// labels and legend leave it.
		/// </summary>
		internal double[] Bounds
		{
			get { return _Bounds; }
			set { _Bounds = value; }
		}

		// "10.5% 19.2% 81.2% 64.7%" as fractions; null unless four percentages with left < right and top < bottom.
		internal static double[] ParseBounds(string text)
		{
			string[] parts = (text ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
			if (parts.Length != 4)
				return null;
			var bounds = new double[4];
			for (int i = 0; i < 4; i++)
			{
				if (!double.TryParse(parts[i].TrimEnd('%'), System.Globalization.NumberStyles.Float,
						System.Globalization.CultureInfo.InvariantCulture, out double v) || v < 0 || v > 100)
					return null;
				bounds[i] = v / 100;
			}
			return bounds[0] < bounds[2] && bounds[1] < bounds[3] ? bounds : null;
		}

		internal Style Style
		{
			get { return  _Style; }
			set {  _Style = value; }
		}
	}
}
