

using System;
using System.Threading.Tasks;
using System.Xml;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// Chart (or axis) title definition.
	///</summary>
	[Serializable]
	internal class Title : ReportLink
	{
		Expression _Caption;	//(string) Caption of the title
		Style _Style;			// Defines text, border and background style
								// properties for the title.
								// All Textbox properties apply.
		TitlePositionEnum _Position;	// The position of the title; Default: center
		double[] _Bounds;		// A chart title's place in the chart: left, top, right, bottom as fractions; null when not given
	
		internal Title(ReportDefn r, ReportLink p, XmlNode xNode) : base(r, p)
		{
			_Caption=null;
			_Style=null;
			_Position=TitlePositionEnum.Center;

			// Loop thru all the child nodes
			foreach(XmlNode xNodeLoop in xNode.ChildNodes)
			{
				if (xNodeLoop.NodeType != XmlNodeType.Element)
					continue;
				switch (xNodeLoop.Name.ToLowerInvariant())
				{
					case "caption":
						_Caption = new Expression(r, this, xNodeLoop, ExpressionType.String);
						break;
					case "style":
						_Style = new Style(r, this, xNodeLoop);
						break;
					case "position":
						_Position = TitlePosition.GetStyle(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					case "bounds":
					case "fyi:bounds":
						_Bounds = PlotArea.ParseBounds(xNodeLoop.InnerText);
						if (_Bounds == null)
							OwnerReport.rl.LogError(4, "Title Bounds '" + xNodeLoop.InnerText + "' is not four percentages (left top right bottom); ignored.");
						break;
					default:
						// don't know this element - log it
						OwnerReport.rl.LogError(4, "Unknown Title element '" + xNodeLoop.Name + "' ignored.");
						break;
				}
			}
		}

		// Handle parsing of function in final pass
		async override internal Task FinalPass()
		{
			if (_Caption != null)
                await _Caption.FinalPass().ConfigureAwait(false);
			if (_Style != null)
                await _Style.FinalPass().ConfigureAwait(false);
			return;
		}

		internal Expression Caption
		{
			get { return  _Caption; }
			set {  _Caption = value; }
		}

		internal Style Style
		{
			get { return  _Style; }
			set {  _Style = value; }
		}

		/// <summary>
		/// Where a chart's or an axis's title is drawn: the left, top, right and bottom of its place
		/// as fractions of the chart's width and height from the top left corner (the Bounds element,
		/// four percentages). Its text is centred there. Null leaves it where the chart puts it.
		/// </summary>
		internal double[] Bounds
		{
			get { return _Bounds; }
			set { _Bounds = value; }
		}

		internal TitlePositionEnum Position
		{
			get { return  _Position; }
			set {  _Position = value; }
		}
	}
}
