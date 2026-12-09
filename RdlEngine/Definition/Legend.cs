

using System;
using System.Threading.Tasks;
using System.Xml;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// Chart legend definition (style, position, ...)
	///</summary>
	[Serializable]
	internal class Legend : ReportLink
	{
		bool _Visible;		// Specifies whether a legend is displayed.
							// Defaults to false.
		Style _Style;		// Defines text, border and background style
							// properties for the legend. All Textbox properties apply.
		LegendPositionEnum _Position;	// The position of the legend
									// Default: RightTop
		LegendLayoutEnum _Layout;	// The arrangement of labels within the legend
								// Default: Column
		bool _InsidePlotArea;	//Boolean If true, draw legend inside plot area, otherwise
								// draw outside plot area (default).
		double[] _Bounds;	// The legend's place in the chart: left, top, right, bottom as fractions; null when not given
		LegendMetricsEnum _Metrics;	// Whose measures the legend's entries are set out with. Default: the engine's own
	
		internal Legend(ReportDefn r, ReportLink p, XmlNode xNode) : base(r, p)
		{
			_Visible=false;
			_Style=null;
			_Position=LegendPositionEnum.RightTop;
			_Layout=LegendLayoutEnum.Column;
			_InsidePlotArea=false;
			_Bounds=null;
			_Metrics=LegendMetricsEnum.Default;

			// Loop thru all the child nodes
			foreach(XmlNode xNodeLoop in xNode.ChildNodes)
			{
				if (xNodeLoop.NodeType != XmlNodeType.Element)
					continue;
				switch (xNodeLoop.Name.ToLowerInvariant())
				{
					case "visible":
						_Visible = XmlUtil.Boolean(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					case "style":
						_Style = new Style(r, this, xNodeLoop);
						break;
					case "position":
						_Position = LegendPosition.GetStyle(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					case "layout":
						_Layout = LegendLayout.GetStyle(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					case "insideplotarea":
						_InsidePlotArea = XmlUtil.Boolean(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					case "bounds":
					case "fyi:bounds":
						_Bounds = PlotArea.ParseBounds(xNodeLoop.InnerText);
						if (_Bounds == null)
							OwnerReport.rl.LogError(4, "Legend Bounds '" + xNodeLoop.InnerText + "' is not four percentages (left top right bottom); ignored.");
						break;
					case "metrics":
					case "fyi:metrics":
						_Metrics = string.Equals(xNodeLoop.InnerText.Trim(), "Crystal", StringComparison.OrdinalIgnoreCase)
							? LegendMetricsEnum.Crystal : LegendMetricsEnum.Default;
						break;
					default:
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

		internal bool Visible
		{
			get { return  _Visible; }
			set {  _Visible = value; }
		}

		internal Style Style
		{
			get { return  _Style; }
			set {  _Style = value; }
		}

		internal LegendPositionEnum Position
		{
			get { return  _Position; }
			set {  _Position = value; }
		}

		internal LegendLayoutEnum Layout
		{
			get { return  _Layout; }
			set {  _Layout = value; }
		}

		/// <summary>
		/// The legend's place in the chart: the left, top, right and bottom edges of an area, as
		/// fractions of the chart's width and height from the top left corner (the Bounds element,
		/// four percentages). The legend is centred on that area. Null leaves it where its Position puts it.
		/// </summary>
		internal double[] Bounds
		{
			get { return  _Bounds; }
			set {  _Bounds = value; }
		}

		/// <summary>
		/// Whose measures a Row legend's entries are set out with (the Metrics element): the
		/// engine's own, or Crystal Reports'; see <see cref="CrystalLegendRow"/>.
		/// </summary>
		internal LegendMetricsEnum Metrics
		{
			get { return  _Metrics; }
			set {  _Metrics = value; }
		}

		internal bool InsidePlotArea
		{
			get { return  _InsidePlotArea; }
			set {  _InsidePlotArea = value; }
		}
	}

	/// <summary>Whose measures a legend's entries are set out with.</summary>
	internal enum LegendMetricsEnum
	{
		/// <summary>The engine's own.</summary>
		Default,
		/// <summary>The measures Crystal Reports gives a legend set out in a row; see <see cref="CrystalLegendRow"/>.</summary>
		Crystal
	}

	/// <summary>
	/// The measures Crystal Reports gives a legend set out in a row, in pixels. All of them come
	/// from the font: with its size in pixels as seven parts, every entry has a cell that holds
	/// three parts of room, the series' line of eight with a marker of four on it, one part of
	/// room and the label; the cells are all as wide as the widest label needs, which counts as
	/// at least nine parts. The frame is the cells and seven parts more. Rows are one font size
	/// apart and the frame is a row taller than its rows, so each row's middle is a font size
	/// below the row before it or the frame's top. A legend wider than the chart, less three
	/// parts either side, is broken into rows of as many cells as fit.
	/// </summary>
	internal readonly struct CrystalLegendRow
	{
		internal int Inset { get; }
		internal int Line { get; }
		internal int LineWidth { get; }
		internal int Marker { get; }
		internal int TextOffset { get; }
		internal int Trailing { get; }
		internal int Cell { get; }
		internal int RowPitch { get; }
		internal int PerRow { get; }
		internal int Rows { get; }
		internal int Width { get; }
		internal int Height { get; }

		CrystalLegendRow(float fontPixels, int widestLabel, int entries, int chartWidth)
		{
			float part = fontPixels / 7f;
			Inset = Px(3 * part);
			Line = Px(8 * part);
			LineWidth = Math.Max(1, Px(part));
			Marker = Px(4 * part);
			TextOffset = Inset + Line + Math.Max(1, Px(part));
			Trailing = Px(7 * part);
			Cell = TextOffset + Math.Max(widestLabel, Px(9 * part));
			RowPitch = Math.Max(1, Px(fontPixels));
			int room = chartWidth - (2 * Inset) - Trailing;
			PerRow = Math.Max(1, Math.Min(entries, room / Cell));
			Rows = Math.Max(1, (entries + PerRow - 1) / PerRow);
			Width = (PerRow * Cell) + Trailing;
			Height = RowPitch * (Rows + 1);
		}

		internal static CrystalLegendRow Measure(float fontPixels, int widestLabel, int entries, int chartWidth)
		{
			return new CrystalLegendRow(fontPixels, widestLabel, entries, chartWidth);
		}

		static int Px(float v)
		{
			return (int)Math.Round(v, MidpointRounding.AwayFromZero);
		}
	}
}
