

using System;
using System.Xml;
using System.IO;
using System.Text;
using System.Threading.Tasks;

using Draw2 = Majorsilence.Forms.Drawing;
using Drawing2D = Majorsilence.Forms.Drawing.Drawing2D;
using System.Globalization;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// Style (borders, fonts, background, padding, ...) of a ReportItem.
	///</summary>
	[Serializable]
	internal class Style : ReportLink
	{
		StyleBorderColor _BorderColor;	// Color of the border
		StyleBorderStyle _BorderStyle;	// Style of the border
		StyleBorderWidth _BorderWidth;	// Width of the border
		Expression _BackgroundColor;	//(Color) Color of the background
		// If omitted, the background is transparent
		Expression _BackgroundGradientType;	// The type of background gradient
		Expression _BackgroundGradientEndColor;	//(Color) End color for the background gradient. If
		// omitted, there is no gradient.
		StyleBackgroundImage _BackgroundImage;	// A background image for the report item.
		// If omitted, there is no background image.
		Expression _FontStyle;		// (Enum FontStyle) Font style Default: Normal
		Expression _FontFamily;		//(string)Name of the font family Default: Arial
		Expression _FontSize;		//(Size) Point size of the font
		// Default: 10 pt. Min: 1 pt. Max: 200 pt.
		Expression _FontWeight;		//(Enum FontWeight) Thickness of the font
		Expression _Format;			//(string) .NET Framework formatting string1
		//	Note: Locale-dependent currency
		//	formatting (format code �C�) is based on
		//	the language setting for the report item
		//	Locale-dependent date formatting is
		//	supported and should be based on the
		//	language property of the ReportItem.
		//	Default: No formatting.
		Expression _TextDecoration;	// (Enum TextDecoration) Special text formatting Default: none
		Expression _TextAlign;		// (Enum TextAlign) Horizontal alignment of the text Default: General
		
		Expression _VerticalAlign;	// (Enum VerticalAlign)	Vertical alignment of the text Default: Top
		Expression _Color;			// (Color) The foreground color	Default: Black
		Expression _PaddingLeft;	// (Size)Padding between the left edge of the
		// report item and its contents1
		// Default: 0 pt. Max: 1000 pt.
		Expression _PaddingRight;	// (Size) Padding between the right edge of the
		// report item and its contents
		// Default: 0 pt. Max: 1000 pt.
		Expression _PaddingTop;		// (Size) Padding between the top edge of the
		// report item and its contents
		// Default: 0 pt. Max: 1000 pt.
		Expression _PaddingBottom;	// (Size) Padding between the top edge of the
		//	report item and its contents
		// Default: 0 pt. Max: 1000 pt
		Expression _LineHeight;		// (Size) Height of a line of text
		// Default: Report output format determines
		// line height based on font size
		// Min: 1 pt. Max: 1000 pt.
		Expression _CornerRadius;	// (Size, or two) Radius of a rectangle's rounded corners: one size for a
		// circular corner, or the radius along the top and bottom edges then the
		// radius along the sides ("12.5pt 5pt"). Not part of RDL. Default: square corners.
		Expression _Direction;		// (Enum Direction) Indicates whether text is written left-to-right (default)
		// or right-to-left.
		// Does not impact the alignment of text
		// unless using General alignment.
		Expression _WritingMode;	// (Enum WritingMode) Indicates whether text is written
		// horizontally or vertically.
		Expression _Language;		// (Language) The primary language of the text.
		// Default is Report.Language.
		Expression _UnicodeBiDirectional;	// (Enum UnicodeBiDirection) 
		// Indicates the level of embedding with
		// respect to the Bi-directional algorithm. Default: normal
		Expression _Calendar;		// (Enum Calendar)
		//	Indicates the calendar to use for
		//	formatting dates. Must be compatible in
		//	.NET framework with the Language
		//	setting.
		Expression _NumeralLanguage;	// (Language) The digit format to use as described by its
		// primary language. Any language is legal.
		// Default is the Language property.
		Expression _NumeralVariant;	//(Integer) The variant of the digit format to use.
		// Currently defined values are:
		// 1: default, follow Unicode context rules
		// 2: 0123456789
		// 3: traditional digits for the script as
		//     defined in GDI+. Currently supported for:
		//		ar | bn | bo | fa | gu | hi | kn | kok | lo | mr |
		//		ms | or | pa | sa | ta | te | th | ur and variants.
		// 4: ko, ja, zh-CHS, zh-CHT only
		// 5: ko, ja, zh-CHS, zh-CHT only
		// 6: ko, ja, zh-CHS, zh-CHT only [Wide
		//     versions of regular digits]
		// 7: ko only
		bool _ConstantStyle;		//  true if all Style elements are constant

		internal Style(ReportDefn r, ReportLink p, XmlNode xNode) : base(r, p)
		{
			_BorderColor=null;
			_BorderStyle=null;
			_BorderWidth=null;
			_BackgroundColor=null;
			_BackgroundGradientType=null;
			_BackgroundGradientEndColor=null;
			_BackgroundImage=null;
			_FontStyle=null;
			_FontFamily=null;
			_FontSize=null;
			_FontWeight=null;
			_Format=null;
			_TextDecoration=null;
			_TextAlign=null;
			_VerticalAlign=null;
			_Color=null;
			_PaddingLeft=null;
			_PaddingRight=null;
			_PaddingTop=null;
			_PaddingBottom=null;
			_LineHeight=null;
			_CornerRadius=null;
			_Direction=null;
			_WritingMode=null;
			_Language=null;
			_UnicodeBiDirectional=null;
			_Calendar=null;
			_NumeralLanguage=null;
			_NumeralVariant=null;

			// RDL 2008+ groups border properties by edge (Border, TopBorder, ...); read them as the
			// 2005 BorderColor/BorderStyle/BorderWidth they transpose to.
			if (xNode is XmlElement styleElement && Rdl2008Normalizer.HasEdgeBorders(styleElement))
			{
				var transposed = (XmlElement)styleElement.CloneNode(true);
				Rdl2008Normalizer.NormalizeBorder(transposed);
				xNode = transposed;
			}

			// Loop thru all the child nodes
			foreach(XmlNode xNodeLoop in xNode.ChildNodes)
			{
				if (xNodeLoop.NodeType != XmlNodeType.Element)
					continue;
				switch (xNodeLoop.Name.ToLowerInvariant())
				{
					case "bordercolor":
						_BorderColor = new StyleBorderColor(r, this, xNodeLoop);
						break;
					case "borderstyle":
						_BorderStyle = new StyleBorderStyle(r, this, xNodeLoop);
						break;
					case "borderwidth":
						_BorderWidth = new StyleBorderWidth(r, this, xNodeLoop);
						break;
					case "backgroundcolor":
						_BackgroundColor = new Expression(r, this, xNodeLoop, ExpressionType.Color);
						break;
					case "backgroundgradienttype": 
						_BackgroundGradientType = new Expression(r, this, xNodeLoop, ExpressionType.Enum);
						break;
					case "backgroundgradientendcolor":
						_BackgroundGradientEndColor = new Expression(r, this, xNodeLoop, ExpressionType.Color);
						break;
					case "backgroundimage":
						_BackgroundImage = new StyleBackgroundImage(r, this, xNodeLoop);
						break;
					case "fontstyle":
						_FontStyle = new Expression(r, this, xNodeLoop, ExpressionType.Enum);
						break;
					case "fontfamily":
						_FontFamily = new Expression(r, this, xNodeLoop, ExpressionType.String);
						break;
					case "fontsize":
						_FontSize = new Expression(r, this, xNodeLoop, ExpressionType.ReportUnit);
						break;
					case "fontweight":
						_FontWeight = new Expression(r, this, xNodeLoop, ExpressionType.Enum);
						break;
					case "format":
						_Format =  new Expression(r, this, xNodeLoop, ExpressionType.String);
						break;
					case "textdecoration":
						_TextDecoration = new Expression(r, this, xNodeLoop, ExpressionType.Enum);
						break;
					case "textalign":
						_TextAlign = new Expression(r, this, xNodeLoop, ExpressionType.Enum);
						break;
					case "verticalalign":
						_VerticalAlign = new Expression(r, this, xNodeLoop, ExpressionType.Enum);
						break;
					case "color":
						_Color =  new Expression(r, this, xNodeLoop, ExpressionType.Color);
						break;
					case "paddingleft":
						_PaddingLeft = new Expression(r, this, xNodeLoop, ExpressionType.ReportUnit);
						break;
					case "paddingright":
						_PaddingRight = new Expression(r, this, xNodeLoop, ExpressionType.ReportUnit);
						break;
					case "paddingtop":
						_PaddingTop =  new Expression(r, this, xNodeLoop, ExpressionType.ReportUnit);
						break;
					case "paddingbottom":
						_PaddingBottom = new Expression(r, this, xNodeLoop, ExpressionType.ReportUnit);
						break;
					case "lineheight":
						_LineHeight = new Expression(r, this, xNodeLoop, ExpressionType.ReportUnit);
						break;
					case "cornerradius":
						_CornerRadius = new Expression(r, this, xNodeLoop, ExpressionType.String);
						break;
					case "direction":
						_Direction = new Expression(r, this, xNodeLoop, ExpressionType.Enum);
						break;
					case "writingmode":
						_WritingMode = new Expression(r, this, xNodeLoop, ExpressionType.Enum);
						break;
					case "language":
						_Language = new Expression(r, this, xNodeLoop, ExpressionType.Language);
						break;
					case "unicodebidi":				// the RDL element's name
					case "unicodebidirectional":
						_UnicodeBiDirectional = new Expression(r, this, xNodeLoop, ExpressionType.Enum);
						break;
					case "calendar":
						_Calendar = new Expression(r, this, xNodeLoop, ExpressionType.Enum);
						break;
					case "numerallanguage":
						_NumeralLanguage = new Expression(r, this, xNodeLoop, ExpressionType.Language);
						break;
					case "numeralvariant":
						_NumeralVariant = new Expression(r, this, xNodeLoop, ExpressionType.Integer);
						break;
					default:	
						// don't know this element - log it
						OwnerReport.rl.LogError(4, "Unknown Style element '" + xNodeLoop.Name + "' ignored.");
						break;
				}
			}
		}

		// Handle parsing of function in final pass
		async override internal Task FinalPass()
		{
			if (_BorderColor != null)
				await _BorderColor.FinalPass().ConfigureAwait(false);
			if (_BorderStyle != null)
                await _BorderStyle.FinalPass().ConfigureAwait(false);
			if (_BorderWidth != null)
                await _BorderWidth.FinalPass().ConfigureAwait(false);
			if (_BackgroundColor != null)
                await _BackgroundColor.FinalPass().ConfigureAwait(false);
			if (_BackgroundGradientType != null)
                await _BackgroundGradientType.FinalPass().ConfigureAwait(false);
			if (_BackgroundGradientEndColor != null)
                await _BackgroundGradientEndColor.FinalPass().ConfigureAwait(false);
			if (_BackgroundImage != null)
                await _BackgroundImage.FinalPass().ConfigureAwait(false);
			if (_FontStyle != null)
                await _FontStyle.FinalPass().ConfigureAwait(false);
			if (_FontFamily != null)
                await _FontFamily.FinalPass().ConfigureAwait(false);
			if (_FontSize != null)
                await _FontSize.FinalPass().ConfigureAwait(false);
			if (_FontWeight != null)
                await _FontWeight.FinalPass().ConfigureAwait(false);
			if (_Format != null)
                await _Format.FinalPass().ConfigureAwait(false);
			if (_TextDecoration != null)
                await _TextDecoration.FinalPass().ConfigureAwait(false);
			if (_TextAlign != null)
                await _TextAlign.FinalPass().ConfigureAwait(false);
			if (_VerticalAlign != null)
                await _VerticalAlign.FinalPass().ConfigureAwait(false);
			if (_Color != null)
                await _Color.FinalPass().ConfigureAwait(false);
			if (_PaddingLeft != null)
                await _PaddingLeft.FinalPass().ConfigureAwait(false);
			if (_PaddingRight != null)
                await _PaddingRight.FinalPass().ConfigureAwait(false);
			if (_PaddingTop != null)
                await _PaddingTop.FinalPass().ConfigureAwait(false);
			if (_PaddingBottom != null)
                await _PaddingBottom.FinalPass().ConfigureAwait(false);
			if (_LineHeight != null)
                await _LineHeight.FinalPass().ConfigureAwait(false);
			if (_CornerRadius != null)
                await _CornerRadius.FinalPass().ConfigureAwait(false);
			if (_Direction != null)
                await _Direction.FinalPass().ConfigureAwait(false);
			if (_WritingMode != null)
                await _WritingMode.FinalPass().ConfigureAwait(false);
			if (_Language != null)
                await _Language.FinalPass().ConfigureAwait(false);
			if (_UnicodeBiDirectional != null)
                await _UnicodeBiDirectional.FinalPass().ConfigureAwait(false);
			if (_Calendar != null)
                await _Calendar.FinalPass().ConfigureAwait(false);
			if (_NumeralLanguage != null)
                await _NumeralLanguage.FinalPass().ConfigureAwait(false);
			if (_NumeralVariant != null)
                await _NumeralVariant.FinalPass().ConfigureAwait(false);

			_ConstantStyle = await IsConstant().ConfigureAwait(false);
			return;
		}

		internal async Task DrawBackground(Report rpt, Draw2.Graphics g, Row r, System.Drawing.Rectangle rect)
		{
			Drawing2D.LinearGradientBrush linGrBrush = null;

			if (this.BackgroundGradientType != null &&
				this.BackgroundGradientEndColor != null &&
				this.BackgroundColor != null)
			{
				string bgt = await BackgroundGradientType.EvaluateString(rpt, r).ConfigureAwait(false);
				string bgc = await BackgroundColor.EvaluateString(rpt, r).ConfigureAwait(false);
				
				System.Drawing.Color c = XmlUtil.ColorFromHtml(bgc, System.Drawing.Color.White, rpt);

				string bgec = await BackgroundGradientEndColor.EvaluateString(rpt, r).ConfigureAwait(false);
				System.Drawing.Color ec = XmlUtil.ColorFromHtml(bgec, System.Drawing.Color.White, rpt);

				switch (bgt)
				{
					case "LeftRight":
						linGrBrush = new Drawing2D.LinearGradientBrush(rect, c, ec, Drawing2D.LinearGradientMode.Horizontal); 
						break;
					case "TopBottom":
						linGrBrush = new Drawing2D.LinearGradientBrush(rect, c, ec, Drawing2D.LinearGradientMode.Vertical); 
						break;
					case "Center":	//??
						linGrBrush = new Drawing2D.LinearGradientBrush(rect, c, ec, Drawing2D.LinearGradientMode.Horizontal); 
						break;
					case "DiagonalLeft":
						linGrBrush = new Drawing2D.LinearGradientBrush(rect, c, ec, Drawing2D.LinearGradientMode.ForwardDiagonal); 
						break;
					case "DiagonalRight":
						linGrBrush = new Drawing2D.LinearGradientBrush(rect, c, ec, Drawing2D.LinearGradientMode.BackwardDiagonal); 
						break;
					case "HorizontalCenter":
						linGrBrush = new Drawing2D.LinearGradientBrush(rect, c, ec, Drawing2D.LinearGradientMode.Horizontal); 
						break;
					case "VerticalCenter":
						linGrBrush = new Drawing2D.LinearGradientBrush(rect, c, ec, Drawing2D.LinearGradientMode.Vertical); 
						break;
					case "None":
					default:
						break;
				}
			}

			if (linGrBrush != null)
			{
				g.FillRectangle(linGrBrush, rect);
				linGrBrush.Dispose();
			}
			else
			{
				if (this.BackgroundColor != null)
				{
					string bgc = await BackgroundColor.EvaluateString(rpt, r).ConfigureAwait(false);
					System.Drawing.Color c = XmlUtil.ColorFromHtml(bgc, System.Drawing.Color.White, rpt);

					using (Draw2.SolidBrush sb = new Draw2.SolidBrush(c)) {
						g.FillRectangle(sb, rect);
					}
				}
			}
		}
 
		internal async Task DrawBackgroundCircle(Report rpt, Draw2.Graphics g, Row r, System.Drawing.Rectangle rect)
		{
			// Don't use the gradient in this case (since it won't match) the rest of the 
			//    background.  (Routine is only used by ChartPie in the doughnut case.)
			if (this.BackgroundColor != null)
			{
				string bgc = await BackgroundColor.EvaluateString(rpt, r).ConfigureAwait(false);
				System.Drawing.Color c = XmlUtil.ColorFromHtml(bgc, System.Drawing.Color.White, rpt);

				using (Draw2.SolidBrush sb = new Draw2.SolidBrush(c)) {
					g.FillEllipse(sb, rect);
					g.DrawEllipse(Draw2.Pens.Black, rect);
				}
			}
		}

		// A border or line width as a chart draws it: in whole pixels, 96 to the inch, rounded down,
		// except that one thinner than a pixel is drawn at its own width. A chart going to a page is
		// drawn finer than that, and such a line was drawn as thin as the device can.
		private float LineWidth(string size)
		{
			RSize width = new RSize(this.OwnerReport, size);
			int whole = (int) width.PixelsX;
			return whole == 0 ? width.Points * 96 / 72 : whole;
		}

		// Draw a border using the current style
		internal async Task DrawBorder(Report rpt, Draw2.Graphics g, Row r, System.Drawing.Rectangle rect)
		{
			if (this.BorderStyle == null)
				return;

			StyleBorderStyle bs = this.BorderStyle;

			// Create points for each part of rectangular border
			System.Drawing.Point tl = new System.Drawing.Point(rect.Left, rect.Top);
			System.Drawing.Point tr = new System.Drawing.Point(rect.Right, rect.Top);
			System.Drawing.Point bl = new System.Drawing.Point(rect.Left, rect.Bottom);
			System.Drawing.Point br = new System.Drawing.Point(rect.Right, rect.Bottom);
			// Determine characteristics for each line to be drawn
			BorderStyleEnum topBS, bottomBS, leftBS, rightBS;
			topBS = bottomBS = leftBS = rightBS = BorderStyleEnum.None;
			string v;			// temporary work value
			if (BorderStyle != null)
			{
				if (BorderStyle.Default != null)
				{
					v = await BorderStyle.Default.EvaluateString(rpt, r).ConfigureAwait(false);
					topBS = bottomBS = leftBS = rightBS = StyleBorderStyle.GetBorderStyle(v, BorderStyleEnum.None);
				}
				if (BorderStyle.Top != null)
				{
					v = await BorderStyle.Top.EvaluateString(rpt, r).ConfigureAwait(false);
					topBS = StyleBorderStyle.GetBorderStyle(v, topBS);
				}
				if (BorderStyle.Bottom != null)
				{
					v = await BorderStyle.Bottom.EvaluateString(rpt, r).ConfigureAwait(false);
					bottomBS = StyleBorderStyle.GetBorderStyle(v, bottomBS);
				}
				if (BorderStyle.Left != null)
				{
					v = await BorderStyle.Left.EvaluateString(rpt, r).ConfigureAwait(false);
					leftBS = StyleBorderStyle.GetBorderStyle(v, leftBS);
				}
				if (BorderStyle.Right != null)
				{
					v = await BorderStyle.Right.EvaluateString(rpt, r).ConfigureAwait(false);
					rightBS = StyleBorderStyle.GetBorderStyle(v, rightBS);
				}
			}

			System.Drawing.Color topColor, bottomColor, leftColor, rightColor;
			topColor = bottomColor = leftColor = rightColor = System.Drawing.Color.Black;
			if (BorderColor != null)
			{
				if (BorderColor.Default != null)
				{
					v = await BorderColor.Default.EvaluateString(rpt, r).ConfigureAwait(false);
					topColor = bottomColor = leftColor = rightColor = 
						XmlUtil.ColorFromHtml(v, System.Drawing.Color.Black, rpt);
				}
				if (BorderColor.Top != null)
				{
					v = await BorderColor.Top.EvaluateString(rpt, r).ConfigureAwait(false);
					topColor = XmlUtil.ColorFromHtml(v, System.Drawing.Color.Black, rpt);
				}
				if (BorderColor.Bottom != null)
				{
					v = await BorderColor.Bottom.EvaluateString(rpt, r).ConfigureAwait(false);
					bottomColor = XmlUtil.ColorFromHtml(v, System.Drawing.Color.Black, rpt);
				}
				if (BorderColor.Left != null)
				{
					v = await BorderColor.Left.EvaluateString(rpt, r).ConfigureAwait(false);
					leftColor = XmlUtil.ColorFromHtml(v, System.Drawing.Color.Black, rpt);
				}
				if (BorderColor.Right != null)
				{
					v = await BorderColor.Right.EvaluateString(rpt, r).ConfigureAwait(false);
					rightColor = XmlUtil.ColorFromHtml(v, System.Drawing.Color.Black, rpt);
				}
			}

			float topWidth, bottomWidth, leftWidth, rightWidth;
			topWidth = bottomWidth = leftWidth = rightWidth = 1;
			if (BorderWidth != null)
			{
				if (BorderWidth.Default != null)
				{
					topWidth = bottomWidth = leftWidth = rightWidth = LineWidth(await BorderWidth.Default.EvaluateString(rpt, r).ConfigureAwait(false));
				}
				if (BorderWidth.Top != null)
				{
					topWidth = LineWidth(await BorderWidth.Top.EvaluateString(rpt, r).ConfigureAwait(false));
				}
				if (BorderWidth.Bottom != null)
				{
					bottomWidth = LineWidth(await BorderWidth.Bottom.EvaluateString(rpt, r).ConfigureAwait(false));
				}
				if (BorderWidth.Left != null)
				{
					leftWidth = LineWidth(await BorderWidth.Left.EvaluateString(rpt, r).ConfigureAwait(false));
				}
				if (BorderWidth.Right != null)
				{
					rightWidth = LineWidth(await BorderWidth.Right.EvaluateString(rpt, r).ConfigureAwait(false));
				}
			}

			// top line
			if (topBS != BorderStyleEnum.None)
			{
				using (Draw2.Brush b = new Draw2.SolidBrush(topColor))
				using (Draw2.Pen p = new Draw2.Pen(b, topWidth))
				{
					DrawBorderDashStyle(p, topBS);
					g.DrawLine(p, tl, tr);
				}
			}
			// right line
			if (rightBS != BorderStyleEnum.None)
			{
				using (Draw2.Brush b = new Draw2.SolidBrush(rightColor))
				using (Draw2.Pen p = new Draw2.Pen(b, rightWidth))
				{
					DrawBorderDashStyle(p, rightBS);
					g.DrawLine(p, tr, br);
				}
			}
			// bottom line
			if (bottomBS != BorderStyleEnum.None)
			{
				using (Draw2.Brush b = new Draw2.SolidBrush(bottomColor))
				using (Draw2.Pen p = new Draw2.Pen(b, bottomWidth))
				{
					DrawBorderDashStyle(p, bottomBS);
					g.DrawLine(p, br, bl);
				}
			}
			// left line
			if (leftBS != BorderStyleEnum.None)
			{
				using (Draw2.Brush b = new Draw2.SolidBrush(leftColor))
				using (Draw2.Pen p = new Draw2.Pen(b, leftWidth))
				{
					DrawBorderDashStyle(p, leftBS);
					g.DrawLine(p, bl, tl);
				}
			}
		}

		private void DrawBorderDashStyle(Draw2.Pen p, BorderStyleEnum bs)
		{
			switch (bs)
			{
				case BorderStyleEnum.Dashed:
					p.DashStyle = Drawing2D.DashStyle.Dash;
					break;
				case BorderStyleEnum.Dotted:
					p.DashStyle = Drawing2D.DashStyle.Dot;
					break;
				case BorderStyleEnum.Double:
					p.DashStyle = Drawing2D.DashStyle.Solid;		// TODO:	really need to create custom?
					break;
				case BorderStyleEnum.Groove:
					p.DashStyle = Drawing2D.DashStyle.Solid;		// TODO:
					break;
				case BorderStyleEnum.Inset:
					p.DashStyle = Drawing2D.DashStyle.Solid;		// TODO:
					break;
				case BorderStyleEnum.None:
					p.DashStyle = Drawing2D.DashStyle.Solid;		// only happens for lines
					break;
				case BorderStyleEnum.Outset:
					p.DashStyle = Drawing2D.DashStyle.Solid;		// TODO:
					break;
				case BorderStyleEnum.Ridge:
					p.DashStyle = Drawing2D.DashStyle.Solid;		// TODO:
					break;
				case BorderStyleEnum.Solid:
					p.DashStyle = Drawing2D.DashStyle.Solid;
					break;
				case BorderStyleEnum.WindowInset:
					p.DashStyle = Drawing2D.DashStyle.Solid;		// TODO:
					break;
				default:
					p.DashStyle = Drawing2D.DashStyle.Solid;		// really an error
					break;
			}
		}

		// Draw a line into the specified graphics object using the current style
		internal async Task DrawStyleLine(Report rpt, Draw2.Graphics g, Row r, System.Drawing.Point s, System.Drawing.Point e)
		{
			float width;
			System.Drawing.Color color;
			BorderStyleEnum bs;

			// Border Width default is used for the line width
			if (BorderWidth != null && BorderWidth.Default != null)
				width = LineWidth(await BorderWidth.Default.EvaluateString(rpt, r).ConfigureAwait(false));
			else
				width = 1;

			// Border Color default is used for the line color
			if (BorderColor != null && BorderColor.Default != null)
			{
				string v = await BorderColor.Default.EvaluateString(rpt, r).ConfigureAwait(false);
				color = XmlUtil.ColorFromHtml(v, System.Drawing.Color.Black, rpt);
			}
			else
				color = System.Drawing.Color.Black;
			
			if (BorderStyle != null && BorderStyle.Default != null)
			{
				string v = await BorderStyle.Default.EvaluateString(rpt, r).ConfigureAwait(false);
				bs = StyleBorderStyle.GetBorderStyle(v, BorderStyleEnum.None);
			}
			else
				bs = BorderStyleEnum.Solid;

			using (var b = new Draw2.SolidBrush(color))
			using (var p = new Draw2.Pen(b, width))
			{
				DrawBorderDashStyle(p, bs);
				g.DrawLine(p, s, e);
			}
		}

		// Draw a string into the specified graphics object using the current style
		//  information
		internal async Task DrawString(Report rpt, Draw2.Graphics g, object o, TypeCode tc, Row r, System.Drawing.Rectangle rect)
		{
			// the string to draw
			var s = await GetFormatedString(rpt, this, r, o, tc).ConfigureAwait(false);
				
			using (Draw2.Font drawFont = await GetFont(rpt, r).ConfigureAwait(false)) // Font we'll draw with
			using (Draw2.Brush drawBrush = await GetBrush(rpt, r).ConfigureAwait(false)) // Brush we'll draw with
			using (Draw2.StringFormat drawFormat = await GetStringFormat(rpt, r).ConfigureAwait(false)) // StringFormat we'll draw with
			{
				// Draw string
				drawFormat.FormatFlags |= Draw2.StringFormatFlags.NoWrap;
				g.DrawString(s, drawFont, drawBrush, rect, drawFormat);
			}
		}

		static internal void DrawStringDefaults(Draw2.Graphics g, object o, System.Drawing.Rectangle rect)
		{
			// Just use defaults to Create font and brush.
			using (var drawFont = new Draw2.Font("Arial", 10))
			using (var drawBrush = new Draw2.SolidBrush(System.Drawing.Color.Black)) 
			// Set format of string.
			using (var drawFormat = new Draw2.StringFormat())
			{
				drawFormat.Alignment = Draw2.StringAlignment.Center;

				// 06122007AJM Fixed so that long names are written vertically
				// need to add w to make slightly bigger
				System.Drawing.SizeF len = g.MeasureString(o.ToString() + "w", drawFont);
				if (len.Width > rect.Width)
				{
					drawFormat.FormatFlags = Draw2.StringFormatFlags.DirectionVertical;
					rect = (new System.Drawing.Rectangle(rect.X, rect.Y, rect.Width, (int)len.Width));
					drawFormat.Alignment = Draw2.StringAlignment.Near;
				}

				// Draw string to image
				g.DrawString(o.ToString(), drawFont, drawBrush, rect, drawFormat);
			}
		}

		/// <summary>
		/// What measuring text needs from a constant style, made once per run instead of per cell: the font, the
		/// font the PDF draws it in, the string formats with and without wrapping, the line height and the paddings.
		/// They come from the same calls the per-cell code makes, so the measurements are the same.
		/// </summary>
		internal sealed class MeasureSetup
		{
			internal Draw2.Font Font;
			internal Majorsilence.Pdf.TrueTypeFont DrawnFont;
			internal Draw2.StringFormat Wrap, NoWrap;
			internal float LineHeight;
			internal float PadLeft, PadRight, PadTop, PadBottom;
			internal Draw2.Graphics OneLineG;	// the surface OneLine was measured on, per format
			internal float OneLineWrap, OneLineNoWrap;
		}

		private static readonly MeasureSetup NoMeasureSetup = new MeasureSetup();	// the style is not constant enough

		/// <summary>The measure setup when it has been made for this run already; null otherwise.</summary>
		internal MeasureSetup TryGetMeasureSetup(Report rpt)
		{
			MeasureSetup m = GetWC(rpt)?.Measure;
			return m == NoMeasureSetup ? null : m;
		}

		/// <summary>The measure setup of a constant style (made on first use in a run); null when the style is not constant.</summary>
		internal async Task<MeasureSetup> GetMeasureSetup(Report rpt, Row r)
		{
			WorkClass wc = GetWC(rpt);
			if (wc == null)
				return null;
			if (wc.Measure != null)
				return wc.Measure == NoMeasureSetup ? null : wc.Measure;

			// ConstantStyle does not cover these two, which the string format depends on
			if ((this.Direction != null && !await this.Direction.IsConstant().ConfigureAwait(false)) ||
				(this.WritingMode != null && !await this.WritingMode.IsConstant().ConfigureAwait(false)))
			{
				wc.Measure = NoMeasureSetup;
				return null;
			}

			var m = new MeasureSetup();
			m.Font = await GetFont(rpt, r).ConfigureAwait(false);
			m.DrawnFont = RenderPdf_Raw.DrawnFont(await EvalFontFamily(rpt, r).ConfigureAwait(false), m.Font.Bold, m.Font.Italic);
			m.Wrap = await GetStringFormat(rpt, r).ConfigureAwait(false);
			m.NoWrap = await GetStringFormat(rpt, r).ConfigureAwait(false);
			m.NoWrap.FormatFlags |= Draw2.StringFormatFlags.NoWrap;
			m.LineHeight = await EvalLineHeight(rpt, r).ConfigureAwait(false);
			m.PadLeft = await EvalPaddingLeft(rpt, r).ConfigureAwait(false);
			m.PadRight = await EvalPaddingRight(rpt, r).ConfigureAwait(false);
			m.PadTop = await EvalPaddingTop(rpt, r).ConfigureAwait(false);
			m.PadBottom = await EvalPaddingBottom(rpt, r).ConfigureAwait(false);
			wc.Measure = m;
			return m;
		}

		private static System.Drawing.Size MeasureWith(MeasureSetup m, Draw2.Graphics g, string s, int maxWidth)
		{
			bool noWrap = maxWidth == int.MaxValue;
			Draw2.StringFormat drawFormat = noWrap ? m.NoWrap : m.Wrap;

			// 06122007AJM need to add w to make slightly bigger
			System.Drawing.SizeF ms = g.MeasureString(s + "w", m.Font, maxWidth, drawFormat);
			if (m.LineHeight > 0)
			{
				// an explicit line height replaces the font's own line pitch
				if (m.OneLineG != g)
				{
					m.OneLineWrap = g.MeasureString("Xg", m.Font, int.MaxValue, m.Wrap).Height;
					m.OneLineNoWrap = g.MeasureString("Xg", m.Font, int.MaxValue, m.NoWrap).Height;
					m.OneLineG = g;
				}
				float oneLine = noWrap ? m.OneLineNoWrap : m.OneLineWrap;
				if (oneLine > 0)
				{
					int lines = Math.Max(1, (int) Math.Round(ms.Height / oneLine));
					ms = new System.Drawing.SizeF(ms.Width, lines * m.LineHeight * g.DpiY / 72f);
				}
			}
			return new System.Drawing.Size((int) Math.Ceiling(ms.Width),
				(int) Math.Ceiling(ms.Height));
		}

		/// <summary>
		/// <see cref="MeasureHeight"/> without a Task when the measure setup is made and the value formats
		/// without one; false means MeasureHeight has to do it.
		/// </summary>
		internal bool TryMeasureHeight(Report rpt, Draw2.Graphics g, object o, TypeCode tc, float wrapPoints, out float height)
		{
			height = 0;
			MeasureSetup m = TryGetMeasureSetup(rpt);
			if (m == null || !TryGetFormatedString(rpt, this, o, tc, out string s))
				return false;
			height = HeightWith(rpt, m, g, s, wrapPoints);
			return true;
		}

		private static float HeightWith(Report rpt, MeasureSetup m, Draw2.Graphics g, string s, float wrapPoints)
		{
			if (m.OneLineG != g)
			{
				m.OneLineWrap = g.MeasureString("Xg", m.Font, int.MaxValue, m.Wrap).Height;
				m.OneLineNoWrap = g.MeasureString("Xg", m.Font, int.MaxValue, m.NoWrap).Height;
				m.OneLineG = g;
			}
			return WrappedHeight(g, m.Font, m.DrawnFont, s, wrapPoints, m.LineHeight, m.OneLineWrap, Kerned(rpt), Unkerned(rpt), StretchUnits(rpt));
		}

		/// <summary>
		/// The height in points of the text of a growing box, wrapped to <paramref name="wrapPoints"/>, the width
		/// between its paddings: the lines it is drawn in (see <see cref="TextWrap"/>) at the line height, or at the
		/// font's own pitch.
		/// </summary>
		internal async Task<float> MeasureHeight(Report rpt, Draw2.Graphics g, object o, TypeCode tc, Row r, float wrapPoints)
		{
			MeasureSetup setup = await GetMeasureSetup(rpt, r).ConfigureAwait(false);
			if (setup != null)
				return HeightWith(rpt, setup, g, await GetFormatedString(rpt, this, r, o, tc).ConfigureAwait(false), wrapPoints);

			string s = await GetFormatedString(rpt, this, r, o, tc).ConfigureAwait(false); // the string to draw
			using (Draw2.Font drawFont = await GetFont(rpt, r).ConfigureAwait(false))
			using (Draw2.StringFormat drawFormat = await GetStringFormat(rpt, r).ConfigureAwait(false))
			{
				var drawnFont = RenderPdf_Raw.DrawnFont(await EvalFontFamily(rpt, r).ConfigureAwait(false), drawFont.Bold, drawFont.Italic);
				return WrappedHeight(g, drawFont, drawnFont, s, wrapPoints, await EvalLineHeight(rpt, r).ConfigureAwait(false),
					g.MeasureString("Xg", drawFont, int.MaxValue, drawFormat).Height, Kerned(rpt), Unkerned(rpt), StretchUnits(rpt));
			}
		}

		/// <summary><see cref="MeasureHeight"/> for a box with no Style: the default font, no line height.</summary>
		static internal async Task<float> MeasureHeightDefaults(Report rpt, Draw2.Graphics g, object o, TypeCode tc, Row r, float wrapPoints)
		{
			string s = await GetFormatedString(rpt, null, r, o, tc).ConfigureAwait(false); // the string to draw
			using (Draw2.Font drawFont = new Draw2.Font("Arial", 10))
			using (Draw2.StringFormat drawFormat = new Draw2.StringFormat())
			{
				drawFormat.Alignment = Draw2.StringAlignment.Near;
				return WrappedHeight(g, drawFont, RenderPdf_Raw.DrawnFont("Arial", false, false), s, wrapPoints, 0,
					g.MeasureString("Xg", drawFont, int.MaxValue, drawFormat).Height, Kerned(rpt), Unkerned(rpt), StretchUnits(rpt));
			}
		}

		// The box was measured by the graphics library wrapping the text with a "w" added to make room. It broke
		// lines differently from the drawing - inside a word, and a "w" sooner - so a box whose text fits grew by
		// a line it never drew. Without a line height the height is still taken in whole pixels, as it was.
		// The widths are those of drawnFont, the font the PDF draws the text in, when it has every character of
		// the text: the graphics library measures a family the machine lacks in the system's fallback font, so a
		// box in a font only the PDF has, or in the PDF's substitute for a missing one, grew by other lines than
		// it was drawn in. Text with characters the font lacks, which the PDF draws in fallback fonts, is
		// measured by the graphics library, as it was. A report that asks for kerning (ReportDefn.Kerning)
		// has its lines measured kerned, as the PDF draws them, but for the pairs it leaves unkerned
		// (ReportDefn.UnkernedCharacters).
		private static float WrappedHeight(Draw2.Graphics g, Draw2.Font font, Majorsilence.Pdf.TrueTypeFont drawnFont, string s,
			float wrapPoints, float lineHeight, float oneLinePx, bool kerning, string unkerned, int stretchUnits)
		{
			float pointsPerPixel = 72f / g.DpiX;
			float size = font.SizeInPoints;
			Func<string, float> width = drawnFont != null && HasEveryCharacter(drawnFont, s)
				? line => stretchUnits > 0 ? drawnFont.GetStretchWidthPoint(line, size, stretchUnits, false)
					: drawnFont.GetWidthPoint(line, size, kerning, unkerned)
				: line => g.MeasureRunWidth(line, font) * pointsPerPixel;
			int lines = TextWrap.LineCount(s, Math.Max(wrapPoints, 1), width);
			// With a line height the box is its lines at that height, to the point: taken up to a whole
			// pixel, a box of four 9.25pt lines came out 37.5pt and each row of a list sat half a point
			// lower than the one before.
			if (lineHeight > 0)
				return lines * lineHeight;
			return RSize.PointsFromPixels(g, (int) Math.Ceiling(lines * oneLinePx));
		}

		private static bool Kerned(Report rpt) => rpt?.ReportDefinition?.Kerning ?? false;

		private static string Unkerned(Report rpt) => rpt?.ReportDefinition?.UnkernedCharacters;

		private static int StretchUnits(Report rpt) => rpt?.ReportDefinition?.StretchKerningUnits ?? 0;

		internal static bool HasEveryCharacter(Majorsilence.Pdf.TrueTypeFont font, string s)
		{
			if (s == null)
				return true;
			for (int i = 0; i < s.Length; i++)
			{
				char c = s[i];
				if (char.IsControl(c) || c == ' ')
					continue;
				int cp = c;
				if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
					cp = char.ConvertToUtf32(c, s[++i]);
				if (font.GetGlyphId(cp) == 0)
					return false;
			}
			return true;
		}

		// Calc size of a string with the specified graphics object using the current style
		//  information
		internal async Task<System.Drawing.Size> MeasureString(Report rpt, Draw2.Graphics g, object o, TypeCode tc, Row r, int maxWidth)
		{
			MeasureSetup setup = await GetMeasureSetup(rpt, r).ConfigureAwait(false);
			if (setup != null)
				return MeasureWith(setup, g, await GetFormatedString(rpt, this, r, o, tc).ConfigureAwait(false), maxWidth);

			string s = await GetFormatedString(rpt, this, r, o, tc).ConfigureAwait(false); // the string to draw

			using (Draw2.Font drawFont = await GetFont(rpt, r).ConfigureAwait(false)) // Font we'll draw with
			using (Draw2.StringFormat drawFormat = await GetStringFormat(rpt, r).ConfigureAwait(false)) // StringFormat we'll draw with
			{
				// Measure string
				if (maxWidth == int.MaxValue)
					drawFormat.FormatFlags |= Draw2.StringFormatFlags.NoWrap;

				// 06122007AJM need to add w to make slightly bigger
				System.Drawing.SizeF ms = g.MeasureString(s + "w", drawFont, maxWidth, drawFormat);
				float lineH = await EvalLineHeight(rpt, r).ConfigureAwait(false);
				if (lineH > 0)
				{
					// an explicit line height replaces the font's own line pitch
					float oneLine = g.MeasureString("Xg", drawFont, int.MaxValue, drawFormat).Height;
					if (oneLine > 0)
					{
						int lines = Math.Max(1, (int) Math.Round(ms.Height / oneLine));
						ms = new System.Drawing.SizeF(ms.Width, lines * lineH * g.DpiY / 72f);
					}
				}
				return new System.Drawing.Size((int) Math.Ceiling(ms.Width), 
					(int) Math.Ceiling(ms.Height));
			}
		}

		// Measure a string using the defaults for a Style font
		static internal async Task<System.Drawing.Size> MeasureStringDefaults(Report rpt, Draw2.Graphics g, object o, TypeCode tc, Row r, int maxWidth)
		{
			string s = await GetFormatedString(rpt, null, r, o, tc).ConfigureAwait(false); // the string to draw

			System.Drawing.Size size = System.Drawing.Size.Empty;
			using (Draw2.Font drawFont = new Draw2.Font("Arial", 10)) // Font we'll draw with
			using (Draw2.StringFormat drawFormat = new Draw2.StringFormat()) // StringFormat we'll draw with
			{
				drawFormat.Alignment = Draw2.StringAlignment.Near;

				// Measure string
				if (maxWidth == int.MaxValue)
					drawFormat.FormatFlags |= Draw2.StringFormatFlags.NoWrap;
                // 06122007AJM need to add w to make slightly bigger
                System.Drawing.SizeF ms = g.MeasureString(s + "w", drawFont, maxWidth, drawFormat);
				return new System.Drawing.Size((int) Math.Ceiling(ms.Width), 
					(int) Math.Ceiling(ms.Height));
			}
		}

		internal async Task<Draw2.Brush> GetBrush(Report rpt, Row r)
		{
			Draw2.Brush drawBrush;
			// Get the brush information
			if (this.Color != null)
			{
				string c = await Color.EvaluateString(rpt, r).ConfigureAwait(false);
				System.Drawing.Color color = XmlUtil.ColorFromHtml(c, System.Drawing.Color.Black, rpt);
				drawBrush = new Draw2.SolidBrush(color);
			}
			else
				drawBrush = new Draw2.SolidBrush(System.Drawing.Color.Black);
			return drawBrush;
		}

		internal async Task<Draw2.Font> GetFont(Report rpt, Row r)
		{
			// Get the font information
			// FAMILY
			string ff;
			if (this.FontFamily != null)
				ff = await FontFamily.EvaluateString(rpt, r).ConfigureAwait(false) ?? "Arial";	// null: e.g. an expression that evaluated to no result
			else
				ff = "Arial";

			// STYLE
			Draw2.FontStyle fs = 0;
			if (this.FontStyle != null)
			{
				string fStyle = await FontStyle.EvaluateString(rpt, r).ConfigureAwait(false);
				if (fStyle == "Italic")
					fs |= Draw2.FontStyle.Italic;
			}
			if (this.TextDecoration != null)
			{
				string td = await TextDecoration.EvaluateString(rpt, r).ConfigureAwait(false);
				switch (td)
				{
					case "Underline":
						fs |= Draw2.FontStyle.Underline;
						break;
					case "Overline":	// Don't support this
						break;
					case "LineThrough":
						fs |= Draw2.FontStyle.Strikeout;
						break;
					case "None":
					default:
						break;
				}
			}

			// WEIGHT
			if (this.FontWeight != null)
			{
				string weight = await FontWeight.EvaluateString(rpt, r).ConfigureAwait(false);
				switch(weight?.ToLower())		// null: e.g. an expression that evaluated to no result
				{
					case "bold":
					case "bolder":
					case "500":
					case "600":
					case "700":
					case "800":
					case "900":
						fs |= Draw2.FontStyle.Bold;
						break;
						// Nothing to do otherwise since we don't have finer gradations
					case "normal":
					case "lighter":
					case "100":
					case "200":
					case "300":
					case "400":
					default:
						break;
				}
			}

			// SIZE
			float size;			// Value is in points
			if (this.FontSize != null)
			{
				string lsize = await FontSize.EvaluateString(rpt, r).ConfigureAwait(false);
				if (lsize == null)		// e.g. an expression that evaluated to no result
					size = 10;
				else
				{
					RSize rs = new RSize(this.OwnerReport, lsize);
					size = rs.Points > 0 ? rs.Points : 10;
				}
			}
			else
				size = 10;
			
			Draw2.FontFamily fFamily = StyleInfo.GetFontFamily(ff);
			return new Draw2.Font(fFamily, size, fs);
		}

        
        internal async Task<Draw2.StringFormat> GetStringFormat(Report rpt, Row r)
        {
            return await GetStringFormat(rpt, r, Draw2.StringAlignment.Center).ConfigureAwait(false);
        }

		internal async Task<Draw2.StringFormat> GetStringFormat(Report rpt, Row r, Draw2.StringAlignment defTextAlign)
		{
			// Set format of string.
			Draw2.StringFormat drawFormat = new Draw2.StringFormat();
			
			if (this.Direction != null)
			{
				string dir = await Direction.EvaluateString(rpt, r).ConfigureAwait(false);
				if (dir == "RTL")
					drawFormat.FormatFlags |= Draw2.StringFormatFlags.DirectionRightToLeft;
			}
			if (this.WritingMode != null)
			{
				string wm = await WritingMode.EvaluateString(rpt, r).ConfigureAwait(false);
				if (wm == "tb-rl")
					drawFormat.FormatFlags |= Draw2.StringFormatFlags.DirectionVertical;
			}

			if (this.TextAlign != null)
			{
				string ta = await TextAlign.EvaluateString(rpt, r).ConfigureAwait(false);
				switch (ta?.ToLower())		// null: e.g. an expression that evaluated to no result
				{
					case "left":
						drawFormat.Alignment = Draw2.StringAlignment.Near;
						break;
					case "right":
						drawFormat.Alignment = Draw2.StringAlignment.Far;
						break;
					case "general":
                        drawFormat.Alignment = defTextAlign;
                        break;
                    case "center":
                    default:
						drawFormat.Alignment = Draw2.StringAlignment.Center;
						break;
				}
			}
			else
				drawFormat.Alignment = defTextAlign;

			if (this.VerticalAlign != null)
			{
				string va = await VerticalAlign.EvaluateString(rpt, r).ConfigureAwait(false);
				switch (va.ToLower())
				{
					case "top":
					default:
						drawFormat.LineAlignment = Draw2.StringAlignment.Near;
						break;
					case "bottom":
						drawFormat.LineAlignment = Draw2.StringAlignment.Far;
						break;
					case "middle":
						drawFormat.LineAlignment = Draw2.StringAlignment.Center;
						break;
				}
			}
			else
				drawFormat.LineAlignment = Draw2.StringAlignment.Near;

			drawFormat.Trimming = Draw2.StringTrimming.None;
			return drawFormat;
		}

		// Generate a CSS string from the specified styles
		internal async Task<string> GetCSS(Report rpt, Row row, bool bDefaults)
		{
			WorkClass wc = GetWC(rpt);
			if (wc != null && wc.CssStyle != null)	// When CssStyle is available; style is a constant
				return wc.CssStyle;					//   The first time called bDefaults will affect all subsequant calls

			StringBuilder sb = new StringBuilder();

			if (this.Parent is Table || this.Parent is Matrix)
				sb.Append("border-collapse:collapse;");	// collapse the borders

			if (_BorderColor != null)
				sb.Append(await _BorderColor.GetCSS(rpt, row, bDefaults).ConfigureAwait(false));
			else if (bDefaults)
				sb.Append(StyleBorderColor.GetCSSDefaults());

			if (_BorderStyle != null)
				sb.Append(await _BorderStyle.GetCSS(rpt, row, bDefaults).ConfigureAwait(false));
			else if (bDefaults)
				sb.Append(StyleBorderStyle.GetCSSDefaults());

			if (_BorderWidth != null)
				sb.Append(await _BorderWidth.GetCSS(rpt, row, bDefaults).ConfigureAwait(false));
			else if (bDefaults)
				sb.Append(StyleBorderWidth.GetCSSDefaults());

			if (_BackgroundColor != null)
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "background-color:{0};", await _BackgroundColor.EvaluateString(rpt, row).ConfigureAwait(false));
			else if (bDefaults)
				sb.Append("background-color:transparent;");

			if (_BackgroundImage != null)
				sb.Append(await _BackgroundImage.GetCSS(rpt, row, bDefaults).ConfigureAwait(false));
			else if (bDefaults)
				sb.Append(StyleBackgroundImage.GetCSSDefaults());

			if (_FontStyle != null)
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "font-style:{0};",await _FontStyle.EvaluateString(rpt, row).ConfigureAwait(false));
			else if (bDefaults)
				sb.Append("font-style:normal;");

			if (_FontFamily != null)
			{
				var _ff = await _FontFamily.EvaluateString(rpt, row).ConfigureAwait(false);
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "font-family:{0};", Draw2.FontResourceLoader.GetCssFontStack(_ff));
			}
			else if (bDefaults)
				sb.Append("font-family:" + Draw2.FontResourceLoader.GetCssFontStack("Arial") + ";");

			if (_FontSize != null)
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "font-size:{0};", await _FontSize.EvaluateString(rpt, row).ConfigureAwait(false));
			else if (bDefaults)
				sb.Append("font-size:10pt;");

			if (_FontWeight != null)
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "font-weight:{0};",await _FontWeight.EvaluateString(rpt, row).ConfigureAwait(false));
			else if (bDefaults)
				sb.Append("font-weight:normal;");

			if (_TextDecoration != null)
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "text-decoration:{0};",await _TextDecoration.EvaluateString(rpt, row).ConfigureAwait(false));
			else if (bDefaults)
				sb.Append("text-decoration:none;");

			if (_TextAlign != null)
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "text-align:{0};",await _TextAlign.EvaluateString(rpt, row).ConfigureAwait(false));
			else if (bDefaults)
				sb.Append("");	// no CSS default for text align

			if (_VerticalAlign != null)
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "vertical-align:{0};",await _VerticalAlign.EvaluateString(rpt, row).ConfigureAwait(false));
			else if (bDefaults)
				sb.Append("vertical-align:top;");

			if (_Color != null)
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "color:{0};",await _Color.EvaluateString(rpt, row).ConfigureAwait(false));
			else if (bDefaults)
				sb.Append("color:black;");

			if (_PaddingLeft != null)
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "padding-left:{0};",await _PaddingLeft.EvaluateString(rpt, row).ConfigureAwait(false));
			else if (bDefaults)
				sb.Append("padding-left:0pt;");

			if (_PaddingRight != null)
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "padding-right:{0};",await _PaddingRight.EvaluateString(rpt, row).ConfigureAwait(false));
			else if (bDefaults)
				sb.Append("padding-right:0pt;");

			if (_PaddingTop != null)
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "padding-top:{0};",await _PaddingTop.EvaluateString(rpt, row).ConfigureAwait(false));
			else if (bDefaults)
				sb.Append("padding-top:0pt;");

			if (_PaddingBottom != null)
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "padding-bottom:{0};",await _PaddingBottom.EvaluateString(rpt, row).ConfigureAwait(false));
			else if (bDefaults)
				sb.Append("padding-bottom:0pt;");

			if (_LineHeight != null)
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "line-height:{0};",await _LineHeight.EvaluateString(rpt, row).ConfigureAwait(false));
			else if (bDefaults)
				sb.Append("line-height:normal;");

			if (_CornerRadius != null)
			{
				var (radiusX, radiusY) = await EvalCornerRadius(rpt, row).ConfigureAwait(false);
				if (radiusX > 0 && radiusY > 0)
					sb.AppendFormat(NumberFormatInfo.InvariantInfo, "border-radius:{0:0.###}pt / {1:0.###}pt;", radiusX, radiusY);
			}

			if (this._ConstantStyle)		// We'll only do this work once
			{								//   when all are constant
				wc.CssStyle = sb.ToString();
				return wc.CssStyle;
			}

			return sb.ToString();
		}

		/// <summary>
		/// The evaluated style for callers that only read it. When every part of the style is constant this is
		/// one instance shared by every item that uses the style, so it must not be modified (clone it first,
		/// as <see cref="GetStyleInfo"/> callers get); otherwise it is a fresh instance, as GetStyleInfo returns.
		/// </summary>
		internal Task<StyleInfo> GetStyleInfoShared(Report rpt, Row r)
		{
			WorkClass wc = GetWC(rpt);
			if (wc != null && wc.StyleInfo != null)
				return wc.StyleInfoTask ??= Task.FromResult(wc.StyleInfo);	// one completed task, not one per item

			return GetStyleInfoSharedAsync(rpt, r, wc);
		}

		private async Task<StyleInfo> GetStyleInfoSharedAsync(Report rpt, Row r, WorkClass wc)
		{
			StyleInfo si = await GetStyleInfo(rpt, r).ConfigureAwait(false);   // fills wc.StyleInfo when the style is constant
			return wc?.StyleInfo ?? si;
		}

		// Generate an evaluated version of all the style parameters; used for page processing
		internal async Task<StyleInfo> GetStyleInfo(Report rpt, Row r)
		{
			WorkClass wc = GetWC(rpt);
			if (wc != null && wc.StyleInfo != null)		// When StyleInfo is available; style is a constant
			{
				return (StyleInfo) wc.StyleInfo.Clone();	// clone it because others can modify it after this		
			}

			StyleInfo si = new StyleInfo();

			if (this.BorderColor != null)
			{
				StyleBorderColor bc = this.BorderColor;
				si.BColorLeft = await bc.EvalLeft(rpt, r).ConfigureAwait(false);
				si.BColorRight = await bc.EvalRight(rpt, r).ConfigureAwait(false);
				si.BColorTop = await bc.EvalTop(rpt, r).ConfigureAwait(false);
				si.BColorBottom = await bc.EvalBottom(rpt, r).ConfigureAwait(false);
			}

			if (this.BorderStyle != null)
			{
				StyleBorderStyle bs = this.BorderStyle;
				si.BStyleLeft = await bs.EvalLeft(rpt, r).ConfigureAwait(false);
				si.BStyleRight = await bs.EvalRight(rpt, r).ConfigureAwait(false);
				si.BStyleTop = await bs.EvalTop(rpt, r).ConfigureAwait(false);
				si.BStyleBottom = await bs.EvalBottom(rpt, r).ConfigureAwait(false);
			}

			if (this.BorderWidth != null)
			{
				StyleBorderWidth bw = this.BorderWidth;
				si.BWidthLeft = await bw.EvalLeft(rpt, r).ConfigureAwait(false);
				si.BWidthRight = await bw.EvalRight(rpt, r).ConfigureAwait(false);
				si.BWidthTop = await bw.EvalTop(rpt, r).ConfigureAwait(false);
				si.BWidthBottom = await bw.EvalBottom(rpt, r).ConfigureAwait(false);
			}

			si.BackgroundColor = await EvalBackgroundColor(rpt, r).ConfigureAwait(false);
			// When background color not specified; and reportitem part of table
			//   use the tables background color
			if (si.BackgroundColor == System.Drawing.Color.Empty)
			{
				ReportItem ri = this.Parent as ReportItem;
				if (ri != null)
				{
					if (ri.TC != null)
					{
						Table t = ri.TC.OwnerTable;
						if (t.Style != null)
							si.BackgroundColor = await t.Style.EvalBackgroundColor(rpt, r).ConfigureAwait(false);
					}
				}
			}
			si.BackgroundGradientType = await EvalBackgroundGradientType(rpt, r).ConfigureAwait(false);
			si.BackgroundGradientEndColor = await EvalBackgroundGradientEndColor(rpt, r).ConfigureAwait(false);
			if (this._BackgroundImage != null)
			{
				si.BackgroundImage = await _BackgroundImage.GetPageImage(rpt, r).ConfigureAwait(false);
			}
			else
				si.BackgroundImage = null;

			si.FontStyle = await EvalFontStyle(rpt, r).ConfigureAwait(false);
			si.FontFamily = await EvalFontFamily(rpt, r).ConfigureAwait(false);
			si.FontSize = await EvalFontSize(rpt, r).ConfigureAwait(false);
			si.FontWeight = await EvalFontWeight(rpt, r).ConfigureAwait(false);
			si._Format = await EvalFormat(rpt, r).ConfigureAwait(false);			//(string) .NET Framework formatting string1
			si.TextDecoration = await EvalTextDecoration(rpt, r).ConfigureAwait(false);
			si.TextAlign = await EvalTextAlign(rpt, r).ConfigureAwait(false);
			si.VerticalAlign = await EvalVerticalAlign(rpt, r).ConfigureAwait(false);
			si.Color = await EvalColor(rpt, r).ConfigureAwait(false);
			si.PaddingLeft = await EvalPaddingLeft(rpt, r).ConfigureAwait(false);
			si.PaddingRight = await EvalPaddingRight(rpt, r).ConfigureAwait(false);
			si.PaddingTop = await EvalPaddingTop(rpt, r).ConfigureAwait(false);
			si.PaddingBottom = await EvalPaddingBottom(rpt, r).ConfigureAwait(false);
			si.LineHeight = await EvalLineHeight(rpt, r).ConfigureAwait(false);
			(si.CornerRadiusX, si.CornerRadiusY) = await EvalCornerRadius(rpt, r).ConfigureAwait(false);
			si.Direction = await EvalDirection(rpt, r).ConfigureAwait(false);
			si.WritingMode = await EvalWritingMode(rpt, r).ConfigureAwait(false);
			si.Language = await EvalLanguage(rpt, r).ConfigureAwait(false);
			si.UnicodeBiDirectional = await EvalUnicodeBiDirectional(rpt, r).ConfigureAwait(false);
			si.Calendar = await EvalCalendar(rpt, r).ConfigureAwait(false);
			si.NumeralLanguage = await EvalNumeralLanguage(rpt, r).ConfigureAwait(false);
			si.NumeralVariant = await EvalNumeralVariant(rpt, r).ConfigureAwait(false);

			if (this._ConstantStyle)		// We'll only do this work once
			{
				wc.StyleInfo = si;			//   when all are constant
				si = (StyleInfo) wc.StyleInfo.Clone();
			}

			return si;
		}

		// The language for formatting, when it needs no evaluation (nothing set, or constants).
		internal bool TryEvalLanguage(out string language)
		{
			if (_Language == null)
				return OwnerReport.TryEvalLanguage(out language);

			if (!_Language.TryEvaluateString(out language))
				return false;
			if (language != null)
				return true;
			return OwnerReport.TryEvalLanguage(out language);
		}

		// Format a string without a Task when the style's Format and Language are constants (or absent);
		// false means GetFormatedString has to do it. Same result and error handling as GetFormatedString.
		static internal bool TryGetFormatedString(Report rpt, Style s, object o, TypeCode tc, out string t)
		{
			if (o == null)
			{
				t = "";
				return true;
			}

			if (s == null || s.Format == null)
			{   // No style or format provided
				t = o.ToString();
				return true;
			}

			t = null;
			if (!s.Format.TryEvaluateString(out string format))
				return false;

			try
			{
				if (format != null && format.Length > 0)
				{
					if (!s.TryEvalLanguage(out string language))
						return false;
					t = FormatValue(o, tc, format, language);
				}
				else
					t = o.ToString();       // No format provided
			}
			catch (Exception ex)
			{
				rpt.rl.LogError(1, string.Format("Value:{0} Format:{1} exception: {2}", o, format,
					ex.InnerException != null ? ex.InnerException.Message : ex.Message));
				t = o.ToString();       // probably type mismatch from expectation
			}
			return true;
		}

		// Format a string; passed a style but style may be null;
		static internal async Task<string> GetFormatedString(Report rpt, Style s, Row row, object o, TypeCode tc)
		{
			string t = null;
			if (o == null)
				return "";

			string format = null;
			try
			{
                if (s != null && s.Format != null)
                {
                    format = await s.Format.EvaluateString(rpt, row).ConfigureAwait(false);
                    if (format != null && format.Length > 0)
                    {
                        string language = await s.EvalLanguage(rpt, row).ConfigureAwait(false);
                        t = FormatValue(o, tc, format, language);
                    }
                    else
                        t = o.ToString();       // No format provided
                }
                else
                {   // No style provided
                    t = o.ToString();
                }
			}
			catch (Exception ex)
			{
				rpt.rl.LogError(1, string.Format("Value:{0} Format:{1} exception: {2}", o, format,
					ex.InnerException != null ? ex.InnerException.Message : ex.Message));
				t = o.ToString();       // probably type mismatch from expectation
			}
			return t;
		}

		// Apply a format string to a value using the given BCP 47 language tag for locale-sensitive
		// formats (C, N, P, etc.). Falls back to CurrentCulture if the tag is absent or unrecognised.
		// The culture of the last language string FormatValue was given (one report repeats one Language string).
		private static Tuple<string, CultureInfo> _lastCulture;

		static internal string FormatValue(object o, TypeCode tc, string format, string language)
		{
			if (string.IsNullOrEmpty(format))
				return o.ToString();

			CultureInfo ci = CultureInfo.CurrentCulture;
			if (!string.IsNullOrEmpty(language))
			{
				var last = _lastCulture;     // GetCultureInfo lower-cases the name and takes a lock on every call
				if (last != null && string.Equals(last.Item1, language, StringComparison.Ordinal))
					ci = last.Item2;
				else
				{
					try
					{
						ci = CultureInfo.GetCultureInfo(language);
						_lastCulture = Tuple.Create(language, ci);
					}
					catch (CultureNotFoundException) { }
				}
			}

			// tc is what the definition DECLARED; o is what actually arrived. They disagree
			// more often than they ought to — a column declared Decimal carrying a Double NaN,
			// for one — and an unboxing cast on a mismatch throws, where IFormattable below
			// produces the very same text. Matching on the runtime type keeps the declared
			// intent where it holds and stops a formatting difference becoming an exception.
			switch (tc)
			{
				case TypeCode.DateTime when o is DateTime dateTime:
					return dateTime.ToString(format, ci);
				case TypeCode.Int16 when o is short int16:
					return int16.ToString(format, ci);
				case TypeCode.UInt16 when o is ushort uint16:
					return uint16.ToString(format, ci);
				case TypeCode.Int32 when o is int int32:
					return int32.ToString(format, ci);
				case TypeCode.UInt32 when o is uint uint32:
					return uint32.ToString(format, ci);
				case TypeCode.Int64 when o is long int64:
					return int64.ToString(format, ci);
				case TypeCode.UInt64 when o is ulong uint64:
					return uint64.ToString(format, ci);
				case TypeCode.String when o is string text:
					return text;
				case TypeCode.Decimal when o is decimal dec:
					return dec.ToString(format, ci);
				case TypeCode.Single when o is float single:
					return UnsignedZero(single.ToString(format, ci), float.IsNegative(single), format, ci);
				case TypeCode.Double when o is double dbl:
					return FormatDouble(dbl, format, ci);
				default:
					if (o is double d)
						return FormatDouble(d, format, ci);
					if (o is float f)
						return UnsignedZero(f.ToString(format, ci), float.IsNegative(f), format, ci);
					return (o is IFormattable fmt)
						? fmt.ToString(format, ci)
						: o.ToString();
			}
		}

		private static readonly char[] Digits = "0123456789".ToCharArray();

		// .NET Framework and Reporting Services round a double's halves away from zero, while
		// modern .NET's double formatting rounds to even. Formatting through decimal for the
		// numeric formats (and custom numeric formats) keeps the Reports Services result.
		internal static string FormatDouble(double value, string format, CultureInfo ci)
		{
			if (UseDecimalRounding(format, value))
			{
					try
					{
						decimal dec = Convert.ToDecimal(value);
						if ((double)dec == value)
							return UnsignedZero(dec.ToString(format, ci), double.IsNegative(value), format, ci);
					}
					catch (OverflowException)
					{
					}
			}
			return UnsignedZero(value.ToString(format, ci), double.IsNegative(value), format, ci);
		}

		private static bool UseDecimalRounding(string format, double value)
		{
			if (string.IsNullOrEmpty(format) || double.IsNaN(value) || double.IsInfinity(value))
				return false;
			string trimmed = format.Trim();
			if (trimmed.Length == 0)
				return false;
			char spec = char.ToUpperInvariant(trimmed[0]);
			switch (spec)
			{
				case 'E':
				case 'G':
				case 'R':
				case 'X':
				case 'B':
				case 'D':
					return false;
				case 'N':
				case 'F':
				case 'C':
				case 'P':
					if (trimmed.Length > 1 && int.TryParse(trimmed.Substring(1), out int precision) && precision > 15)
						return false;
					return true;
				default:
					int placeholders = 0;
					foreach (char c in trimmed)
						if (c == '0' || c == '#')
							placeholders++;
					return placeholders <= 15;
			}
		}

		// A negative double that is zero at the format's precision (-0.0, or a remainder like -1E-13)
		// keeps its minus sign in .NET ("-0.00", "-$0.00"); it prints as the format's zero, as Excel and
		// SSRS print it, and a format with a zero section uses that section.
		private static string UnsignedZero(string text, bool negative, string format, CultureInfo ci)
		{
			if (!negative)
				return text;
			string sign = ci.NumberFormat.NegativeSign;
			int i = text.IndexOf(sign, StringComparison.Ordinal);
			if (i < 0)
				return text;
			string zero = 0d.ToString(format, ci);
			// a format with no digits ("Cr") says nothing of the value's size
			if (zero.IndexOfAny(Digits) < 0 || !string.Equals(text.Remove(i, sign.Length), zero, StringComparison.Ordinal))
				return text;
			return zero;
		}

		private async Task<bool> IsConstant()
		{
			bool rc = true;

			if (_BorderColor != null)
				rc = await _BorderColor.IsConstant().ConfigureAwait(false);

			if (!rc)
				return false;

			if (_BorderStyle != null)
				rc = await _BorderStyle.IsConstant().ConfigureAwait(false);

			if (!rc)
				return false;

			if (_BorderWidth != null)
				rc = await _BorderWidth.IsConstant().ConfigureAwait(false);

			if (!rc)
				return false;

			if (_BackgroundColor != null)
				rc = await _BackgroundColor.IsConstant().ConfigureAwait(false);

			if (!rc)
				return false;

			if (_BackgroundImage != null)
				rc = await _BackgroundImage.IsConstant().ConfigureAwait(false);

			if (!rc)
				return false;

			if (_FontStyle != null)
				rc = await _FontStyle.IsConstant().ConfigureAwait(false);

			if (!rc)
				return false;

			if (_FontFamily != null)
				rc = await _FontFamily.IsConstant().ConfigureAwait(false);

			if (!rc)
				return false;

			if (_FontSize != null)
				rc = await _FontSize.IsConstant().ConfigureAwait(false);

			if (!rc)
				return false;

			if (_FontWeight != null)
				rc = await _FontWeight.IsConstant().ConfigureAwait(false);

			if (!rc)
				return false;

			if (_TextDecoration != null)
				rc = await _TextDecoration.IsConstant().ConfigureAwait(false);

			if (!rc)
				return false;

			if (_TextAlign != null)
				rc = await _TextAlign.IsConstant().ConfigureAwait(false);

			if (!rc)
				return false;

			if (_VerticalAlign != null)
				rc = await _VerticalAlign.IsConstant().ConfigureAwait(false);

			if (!rc)
				return false;

			if (_Color != null)
				rc = await _Color.IsConstant().ConfigureAwait(false);

			if (!rc)
				return false;

			if (_PaddingLeft != null)
				rc = await _PaddingLeft.IsConstant().ConfigureAwait(false);

			if (!rc)
				return false;

			if (_PaddingRight != null)
				rc = await _PaddingRight.IsConstant().ConfigureAwait(false);

			if (!rc)
				return false;

			if (_PaddingTop != null)
				rc = await _PaddingTop.IsConstant().ConfigureAwait(false);

			if (!rc)
				return false;

			if (_PaddingBottom != null)
				rc = await _PaddingBottom.IsConstant().ConfigureAwait(false);

			if (!rc)
				return false;

			if (_LineHeight != null)
				rc = await _LineHeight.IsConstant().ConfigureAwait(false);

			if (!rc)
				return false;

			if (_CornerRadius != null)
				rc = await _CornerRadius.IsConstant().ConfigureAwait(false);

			if (!rc)
				return false;

			return rc;
		}

		internal async Task<System.Drawing.Rectangle> PaddingAdjust(Report rpt, Row r, System.Drawing.Rectangle rect, bool bAddIn)
		{
			int pbottom = await EvalPaddingBottomPx(rpt, r).ConfigureAwait(false);
			int ptop = await EvalPaddingTopPx(rpt, r).ConfigureAwait(false);
			int pleft = await EvalPaddingLeftPx(rpt, r).ConfigureAwait(false);
			int pright = await EvalPaddingRightPx(rpt, r).ConfigureAwait(false);

			System.Drawing.Rectangle rt;
			if (bAddIn)		// add in when trying to size the object
				rt = new System.Drawing.Rectangle(rect.Left - pleft, rect.Top - ptop, 
					rect.Width + pleft + pright, rect.Height + ptop + pbottom);
			else			// otherwise you want the rectangle of the embedded object
				rt = new System.Drawing.Rectangle(rect.Left + pleft, rect.Top + ptop, 
					rect.Width - pleft - pright, rect.Height - ptop - pbottom);
			return rt;
		}

		internal StyleBorderColor BorderColor
		{
			get { return  _BorderColor; }
			set {  _BorderColor = value; }
		}

		internal StyleBorderStyle BorderStyle
		{
			get { return  _BorderStyle; }
			set {  _BorderStyle = value; }
		}

		internal StyleBorderWidth BorderWidth
		{
			get { return  _BorderWidth; }
			set {  _BorderWidth = value; }
		}

		internal Expression BackgroundColor
		{
			get { return  _BackgroundColor; }
			set {  _BackgroundColor = value; }
		}

		internal async Task<System.Drawing.Color> EvalBackgroundColor(Report rpt, Row row)
		{
			if (_BackgroundColor == null)
				return System.Drawing.Color.Empty;

			string c = await _BackgroundColor.EvaluateString(rpt, row).ConfigureAwait(false);
			return XmlUtil.ColorFromHtml(c, System.Drawing.Color.Empty, rpt);
		}

		internal Expression BackgroundGradientType
		{
			get { return  _BackgroundGradientType; }
			set {  _BackgroundGradientType = value; }
		}

		internal async Task<BackgroundGradientTypeEnum> EvalBackgroundGradientType(Report rpt, Row r)
		{
			if (_BackgroundGradientType == null)
				return BackgroundGradientTypeEnum.None;

			string bgt = await _BackgroundGradientType.EvaluateString(rpt, r).ConfigureAwait(false);
			return 	StyleInfo.GetBackgroundGradientType(bgt, BackgroundGradientTypeEnum.None);
		}

		internal Expression BackgroundGradientEndColor
		{
			get { return  _BackgroundGradientEndColor; }
			set {  _BackgroundGradientEndColor = value; }
		}

		internal async Task<System.Drawing.Color> EvalBackgroundGradientEndColor(Report rpt, Row r)
		{
			if (_BackgroundGradientEndColor == null)
				return System.Drawing.Color.Empty;

			string c = await _BackgroundGradientEndColor.EvaluateString(rpt, r).ConfigureAwait(false);
			return XmlUtil.ColorFromHtml(c, System.Drawing.Color.Empty, rpt);
		}

		internal StyleBackgroundImage BackgroundImage
		{
			get { return  _BackgroundImage; }
			set {  _BackgroundImage = value; }
		}

		internal bool ConstantStyle
		{
			get { return _ConstantStyle; }
		}

		internal Expression FontStyle
		{
			get { return  _FontStyle; }
			set {  _FontStyle = value; }
		}

		internal async Task<bool> IsFontItalic(Report rpt, Row r)
		{
			if (await EvalFontStyle(rpt, r).ConfigureAwait(false) == FontStyleEnum.Italic)
				return true;

			return false;
		}

		internal async Task<FontStyleEnum> EvalFontStyle(Report rpt, Row row)
		{
			if (_FontStyle == null)
				return FontStyleEnum.Normal;

			string fs = await _FontStyle.EvaluateString(rpt, row).ConfigureAwait(false);
			return StyleInfo.GetFontStyle(fs, FontStyleEnum.Normal);
		}

		internal Expression FontFamily
		{
			get { return  _FontFamily; }
			set {  _FontFamily = value; }
		}

		internal async Task<string> EvalFontFamily(Report rpt, Row row)
		{
			if (_FontFamily == null)
				return "Arial";

			return await _FontFamily.EvaluateString(rpt, row).ConfigureAwait(false) ?? "Arial";	// null: e.g. an expression that evaluated to no result
		}

		internal Expression FontSize
		{
			get { return  _FontSize; }
			set {  _FontSize = value; }
		}

		internal async Task<float> EvalFontSize(Report rpt, Row row)
		{
			if (_FontSize == null)
				return 10;

			string pts;
			pts = await _FontSize.EvaluateString(rpt, row).ConfigureAwait(false);
			if (pts == null)		// e.g. an expression that evaluated to no result
				return 10;
			RSize sz = new RSize(this.OwnerReport, pts);

			return sz.Points;
		}

		internal Expression FontWeight
		{
			get { return  _FontWeight; }
			set {  _FontWeight = value; }
		}

		internal async Task<FontWeightEnum> EvalFontWeight(Report rpt, Row row)
		{
			if (_FontWeight == null)
				return FontWeightEnum.Normal;

			string weight = await FontWeight.EvaluateString(rpt, row).ConfigureAwait(false);
			return StyleInfo.GetFontWeight(weight, FontWeightEnum.Normal);
		}

		internal async Task<bool> IsFontBold(Report rpt, Row r)
		{
			if (this.FontWeight == null)
				return false;

			string weight = await FontWeight.EvaluateString(rpt, r).ConfigureAwait(false);
			switch(weight.ToLower())
			{
				case "bold":
				case "bolder":
				case "500":
				case "600":
				case "700":
				case "800":
				case "900":
					return true;
				default:
					return false;
			}
		}

		internal Expression Format
		{
			get { return  _Format; }
			set {  _Format = value; }
		}

        internal async Task<string> EvalFormat(Report rpt, Row row)
        {
            if (_Format == null)
                return "General";
            
            string f = await _Format.EvaluateString(rpt, row).ConfigureAwait(false);

            if (f == null || f.Length == 0)
                return "General";
            return f;
        }

        
        
		internal Expression TextDecoration
		{
			get { return  _TextDecoration; }
			set {  _TextDecoration = value; }
		}

		internal async Task<TextDecorationEnum> EvalTextDecoration(Report rpt, Row r)
		{
			if (_TextDecoration == null)
				return TextDecorationEnum.None;

			string td = await _TextDecoration.EvaluateString(rpt, r).ConfigureAwait(false);
			return StyleInfo.GetTextDecoration(td, TextDecorationEnum.None);
		}

		internal Expression TextAlign
		{
			get { return  _TextAlign; }
			set {  _TextAlign = value; }
		}

		internal async Task<TextAlignEnum> EvalTextAlign(Report rpt, Row row)
		{
			if (_TextAlign == null)
				return TextAlignEnum.General;
	
			string a = await _TextAlign.EvaluateString(rpt, row).ConfigureAwait(false);
			return StyleInfo.GetTextAlign(a, TextAlignEnum.General);
		}

		internal Expression VerticalAlign
		{
			get { return  _VerticalAlign; }
			set {  _VerticalAlign = value; }
		}

		internal async Task<VerticalAlignEnum> EvalVerticalAlign(Report rpt, Row row)
		{
			if (_VerticalAlign == null)
				return VerticalAlignEnum.Top;

			string v = await _VerticalAlign.EvaluateString(rpt, row).ConfigureAwait(false);
			return StyleInfo.GetVerticalAlign(v, VerticalAlignEnum.Top);
		}

		internal Expression Color
		{
			get { return  _Color; }
			set {  _Color = value; }
		}

		internal async Task<System.Drawing.Color> EvalColor(Report rpt, Row row)
		{
			if (_Color == null)
				return System.Drawing.Color.Black;

			string c = await _Color.EvaluateString(rpt, row).ConfigureAwait(false);
			return XmlUtil.ColorFromHtml(c, System.Drawing.Color.Black, rpt);
		}

		internal Expression PaddingLeft
		{
			get { return  _PaddingLeft; }
			set {  _PaddingLeft = value; }
		}

		internal async Task<float> EvalPaddingLeft(Report rpt, Row row)
		{
			if (_PaddingLeft == null)
				return 0;

			string v = await _PaddingLeft.EvaluateString(rpt, row).ConfigureAwait(false);
			RSize rz = new RSize(OwnerReport, v);
			return rz.Points;
		}

		internal async Task<int> EvalPaddingLeftPx(Report rpt, Row row)
		{
			if (_PaddingLeft == null)
				return 0;

			string v = await _PaddingLeft.EvaluateString(rpt, row).ConfigureAwait(false);
			RSize rz = new RSize(OwnerReport, v);
			return rz.PixelsX;
		}

		internal Expression PaddingRight
		{
			get { return  _PaddingRight; }
			set {  _PaddingRight = value; }
		}

		internal async Task<float> EvalPaddingRight(Report rpt, Row row)
		{
			if (_PaddingRight == null)
				return 0;

			string v = await _PaddingRight.EvaluateString(rpt, row).ConfigureAwait(false);
			RSize rz = new RSize(OwnerReport, v);
			return rz.Points;
		}

		internal async Task<int> EvalPaddingRightPx(Report rpt, Row row)
		{
			if (_PaddingRight == null)
				return 0;

			string v = await _PaddingRight.EvaluateString(rpt, row).ConfigureAwait(false);
			RSize rz = new RSize(OwnerReport, v);
			return rz.PixelsX;
		}

		internal Expression PaddingTop
		{
			get { return  _PaddingTop; }
			set {  _PaddingTop = value; }
		}

		internal async Task<float> EvalPaddingTop(Report rpt, Row row)
		{
			if (_PaddingTop == null)
				return 0;

			string v = await _PaddingTop.EvaluateString(rpt, row).ConfigureAwait(false);
			RSize rz = new RSize(OwnerReport, v);
			return rz.Points;
		}

		internal async Task<int> EvalPaddingTopPx(Report rpt, Row row)
		{
			if (_PaddingTop == null)
				return 0;

			string v = await _PaddingTop.EvaluateString(rpt, row).ConfigureAwait(false);
			RSize rz = new RSize(OwnerReport, v);
			return rz.PixelsY;
		}

		internal Expression PaddingBottom
		{
			get { return  _PaddingBottom; }
			set {  _PaddingBottom = value; }
		}

		internal async Task<float> EvalPaddingBottom(Report rpt, Row row)
		{
			if (_PaddingBottom == null)
				return 0;

			string v = await _PaddingBottom.EvaluateString(rpt, row).ConfigureAwait(false);
			RSize rz = new RSize(OwnerReport, v);
			return rz.Points;
		}

		internal async Task<int> EvalPaddingBottomPx(Report rpt, Row row)
		{
			if (_PaddingBottom == null)
				return 0;

			string v = await _PaddingBottom.EvaluateString(rpt, row).ConfigureAwait(false);
			RSize rz = new RSize(OwnerReport, v);
			return rz.PixelsY;
		}

		internal Expression LineHeight
		{
			get { return  _LineHeight; }
			set {  _LineHeight = value; }
		}

		internal async Task<float> EvalLineHeight(Report rpt, Row r)
		{
			if (_LineHeight == null)
				return float.NaN;

			string sz = await _LineHeight.EvaluateString(rpt, r).ConfigureAwait(false);
			RSize rz = new RSize(OwnerReport, sz);
			return rz.Points;
		}

		internal Expression CornerRadius
		{
			get { return  _CornerRadius; }
			set {  _CornerRadius = value; }
		}

		// The corner radii in points: along the top and bottom edges, then along the sides. One size
		// gives a circular corner. (0, 0) when unset, or when either radius is not a positive size.
		internal async Task<(float X, float Y)> EvalCornerRadius(Report rpt, Row r)
		{
			if (_CornerRadius == null)
				return (0f, 0f);

			string v = await _CornerRadius.EvaluateString(rpt, r).ConfigureAwait(false);
			string[] parts = (v ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
			if (parts.Length == 0 || parts.Length > 2)
				return (0f, 0f);

			float x = new RSize(OwnerReport, parts[0]).Points;
			float y = parts.Length == 2 ? new RSize(OwnerReport, parts[1]).Points : x;
			return x > 0 && y > 0 ? (x, y) : (0f, 0f);
		}

		internal Expression Direction
		{
			get { return  _Direction; }
			set {  _Direction = value; }
		}

		internal async Task<DirectionEnum> EvalDirection(Report rpt, Row r)
		{
			if (_Direction == null)
				return DirectionEnum.LTR;

			string d = await _Direction.EvaluateString(rpt, r).ConfigureAwait(false);
			return StyleInfo.GetDirection(d, DirectionEnum.LTR);
		}

		internal Expression WritingMode
		{
			get { return  _WritingMode; }
			set {  _WritingMode = value; }
		}

		internal async Task<WritingModeEnum> EvalWritingMode(Report rpt, Row r)
		{
			if (_WritingMode == null)
				return WritingModeEnum.lr_tb;

			string w = await _WritingMode.EvaluateString(rpt, r).ConfigureAwait(false);

			return StyleInfo.GetWritingMode(w, WritingModeEnum.lr_tb ); 
		}

		internal Expression Language
		{
			get { return  _Language; }
			set {  _Language = value; }
		}

		internal async Task<string> EvalLanguage(Report rpt, Row r)
		{
			if (_Language == null)
				return await OwnerReport.EvalLanguage(rpt, r).ConfigureAwait(false);

			return await _Language.EvaluateString(rpt, r).ConfigureAwait(false) ?? await OwnerReport.EvalLanguage(rpt, r).ConfigureAwait(false);
		}

		internal Expression UnicodeBiDirectional
		{
			get { return  _UnicodeBiDirectional; }
			set {  _UnicodeBiDirectional = value; }
		}

		internal async Task<UnicodeBiDirectionalEnum> EvalUnicodeBiDirectional(Report rpt, Row r)
		{
			if (_UnicodeBiDirectional == null)
				return UnicodeBiDirectionalEnum.Normal;

			string u = await _UnicodeBiDirectional.EvaluateString(rpt, r).ConfigureAwait(false);
			return StyleInfo.GetUnicodeBiDirectional(u, UnicodeBiDirectionalEnum.Normal);
		}

		internal Expression Calendar
		{
			get { return  _Calendar; }
			set {  _Calendar = value; }
		}

		internal async Task<CalendarEnum> EvalCalendar(Report rpt, Row r)
		{
			if (_Calendar == null)
				return CalendarEnum.Gregorian;

			string c = await _Calendar.EvaluateString(rpt, r).ConfigureAwait(false);
			return StyleInfo.GetCalendar(c, CalendarEnum.Gregorian);
		}

		internal Expression NumeralLanguage
		{
			get { return  _NumeralLanguage; }
			set {  _NumeralLanguage = value; }
		}

		internal async Task<string> EvalNumeralLanguage(Report rpt, Row r)
		{
			if (_NumeralLanguage == null)
				return await EvalLanguage(rpt, r).ConfigureAwait(false);

			return await _NumeralLanguage.EvaluateString(rpt, r).ConfigureAwait(false) ?? await EvalLanguage(rpt, r).ConfigureAwait(false);
		}

		internal Expression NumeralVariant
		{
			get { return  _NumeralVariant; }
			set {  _NumeralVariant = value; }
		}

		internal async Task<int> EvalNumeralVariant(Report rpt, Row r)
		{
			if (_NumeralVariant == null)
				return 1;

			int v = (int)await _NumeralVariant.EvaluateDouble(rpt, r).ConfigureAwait(false);
			if (v < 1 || v > 7)		// correct for bad data
				v = 1;
			return v;
		}

		private WorkClass GetWC(Report rpt)
		{
			if (!this.ConstantStyle)
				return null;

			WorkClass wc = rpt.Cache.Get(this, "wc") as WorkClass;
			if (wc == null)
			{
				wc = new WorkClass();
				rpt.Cache.Add(this, "wc", wc);
			}
			return wc;
		}

		private void RemoveWC(Report rpt)
		{
			rpt.Cache.Remove(this, "wc");
		}

		class WorkClass
		{
			internal string CssStyle;		// When ConstantStyle is true; this will hold cache of css
			internal StyleInfo StyleInfo;	// When ConstantStyle is true; this will hold cache of StyleInfo
			internal Task<StyleInfo> StyleInfoTask;	// StyleInfo as a completed task, for GetStyleInfoShared
			internal MeasureSetup Measure;			// font, formats and paddings for measuring text; see GetMeasureSetup
			internal WorkClass()
			{
				CssStyle = null;
				StyleInfo = null;
			}
		}

	}
}
