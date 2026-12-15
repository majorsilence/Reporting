

using System;
using System.Threading.Tasks;
using System.Xml;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// ThreeDProperties definition and processing.
	///</summary>
	[Serializable]
	internal class ThreeDProperties : ReportLink
	{
		bool _Enabled;		// Whether or not a chart is displayed in 3D. Default is False (2D).
		ThreeDPropertiesProjectionModeEnum _ProjectionMode;		// The projection mode used for the 3D rendering
		int _Rotation;		// Rotation angle
							//  Applies only for Perspective projection
		int _Inclination;	// Inclination angle
							//  Applies only for Perspective projection
		int _Perspective;	// Represents the percent of perspective
							//  Applies only for Perspective projection
		int _HeightRatio;	// Ratio between height and width
		double _DepthRatio;	// Ratio between depth and width, as a percentage (a pie's side: of the chart's width)
		ThreeDPropertiesShadingEnum _Shading;	// Default: None
		int _GapDepth;		// Percent depth gap between 3D bars and columns
		int _WallThickness;	// Percent thickness of outer walls
		ThreeDPropertiesDrawingStyleEnum _DrawingStyle;	// Determines shape of chart data displayed Default: cube
							//		Only applies to bar and column chart types.
		bool _Clustered;	// Determines if data series are clustered
							// (displayed along distinct rows). Only
							// applies to bar and column chart types.  Defaults to false.		
	
		internal ThreeDProperties(ReportDefn r, ReportLink p, XmlNode xNode) : base(r, p)
		{
			_Enabled=false;
			_ProjectionMode=ThreeDPropertiesProjectionModeEnum.Perspective;
			_Rotation=0;
			_Inclination=0;
			_Perspective=0;
			_HeightRatio=0;
			_DepthRatio=0;
			_Shading=ThreeDPropertiesShadingEnum.None;
			_GapDepth=0;
			_WallThickness=0;
			_DrawingStyle=ThreeDPropertiesDrawingStyleEnum.Cube;
			_Clustered=false;

			// Loop thru all the child nodes
			foreach(XmlNode xNodeLoop in xNode.ChildNodes)
			{
				if (xNodeLoop.NodeType != XmlNodeType.Element)
					continue;
				switch (xNodeLoop.Name.ToLowerInvariant())
				{
					case "enabled":
						_Enabled = XmlUtil.Boolean(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					case "projectionmode":
						_ProjectionMode = ThreeDPropertiesProjectionMode.GetStyle(xNodeLoop.InnerText);
						break;
					case "rotation":
						_Rotation = XmlUtil.Integer(xNodeLoop.InnerText);
						break;
					case "inclination":
						_Inclination = XmlUtil.Integer(xNodeLoop.InnerText);
						break;
					case "perspective":
						_Perspective = XmlUtil.Integer(xNodeLoop.InnerText);
						break;
					case "heightratio":
						_HeightRatio = XmlUtil.Integer(xNodeLoop.InnerText);
						break;
					case "depthratio":
						_DepthRatio = double.TryParse(xNodeLoop.InnerText, System.Globalization.NumberStyles.Float,
							System.Globalization.CultureInfo.InvariantCulture, out double depth) ? depth : 0;
						break;
					case "shading":
						_Shading = ThreeDPropertiesShading.GetStyle(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					case "gapdepth":
						_GapDepth = XmlUtil.Integer(xNodeLoop.InnerText);
						break;
					case "wallthickness":
						_WallThickness = XmlUtil.Integer(xNodeLoop.InnerText);
						break;
					case "drawingstyle":
						_DrawingStyle = ThreeDPropertiesDrawingStyle.GetStyle(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					case "clustered":
						_Clustered = XmlUtil.Boolean(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					default:
						break;
				}
			}
		}
		
		override internal Task FinalPass()
		{
			return Task.CompletedTask;
		}

		internal bool Enabled
		{
			get { return  _Enabled; }
			set {  _Enabled = value; }
		}

		internal ThreeDPropertiesProjectionModeEnum ProjectionMode
		{
			get { return  _ProjectionMode; }
			set {  _ProjectionMode = value; }
		}

		internal int Rotation
		{
			get { return  _Rotation; }
			set {  _Rotation = value; }
		}

		internal int Inclination
		{
			get { return  _Inclination; }
			set {  _Inclination = value; }
		}

		internal int Perspective
		{
			get { return  _Perspective; }
			set {  _Perspective = value; }
		}

		internal int HeightRatio
		{
			get { return  _HeightRatio; }
			set {  _HeightRatio = value; }
		}

		internal double DepthRatio
		{
			get { return  _DepthRatio; }
			set {  _DepthRatio = value; }
		}

		internal ThreeDPropertiesShadingEnum Shading
		{
			get { return  _Shading; }
			set {  _Shading = value; }
		}

		internal int GapDepth
		{
			get { return  _GapDepth; }
			set {  _GapDepth = value; }
		}

		internal int WallThickness
		{
			get { return  _WallThickness; }
			set {  _WallThickness = value; }
		}

		internal ThreeDPropertiesDrawingStyleEnum DrawingStyle
		{
			get { return  _DrawingStyle; }
			set {  _DrawingStyle = value; }
		}

		internal bool Clustered
		{
			get { return  _Clustered; }
			set {  _Clustered = value; }
		}
	}
}
