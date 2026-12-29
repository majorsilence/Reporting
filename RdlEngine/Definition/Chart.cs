using System;
using System.Xml;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;


using Draw2 = Majorsilence.Forms.Drawing;
using Imaging = Majorsilence.Forms.Drawing.Imaging;

namespace Majorsilence.Reporting.Rdl
{
    ///<summary>
    /// Defines the Chart.  A DataRegion and ReportItem
    ///</summary>
    [Serializable]
	internal class Chart : DataRegion
	{
		static readonly Imaging.ImageFormat IMAGEFORMAT = Imaging.ImageFormat.Jpeg;
		ChartTypeEnum _Type;	// Generic Type of the chart Default: Column
        Expression _Subtype;	// Available subtypes (and default subtype) depends on Type //AJM GJL 14022008 Allowing Expressions
		SeriesGroupings _SeriesGroupings;	// Set of series groupings for the chart
		CategoryGroupings _CategoryGroupings;	// Set of category (X) groupings for the chart
		ChartData _ChartData;	// Defines the data values for the chart
		Legend _Legend;				// Defines the chart legend
		CategoryAxis _CategoryAxis;	// Defines the category axis
		ValueAxis _ValueAxis;		// Defines the value axis
		Title _Title;				// Defines a title for the chart
		bool _ColorByCategory;		// Whether columns and bars are coloured by category; see ColorByCategory
		double _PointGap;			// Percent of each column's share left between it and the next; see PointGap
		int _PointWidth;			//Non-zero Percent width for bars and
									//	columns. A value of 100 represents 100%
									//	of the distance between points (i.e. a
									//	value greater than 100 will cause columns
									//	to overlap each other).
		Expression _Palette;		// Determines the color palette for the chart items. //AJM GJL 14022008 Allowing Expressions
		List<System.Drawing.Color> _CustomPaletteColors = new List<System.Drawing.Color>();	// The Custom palette's colours, in order
		ThreeDProperties _ThreeDProperties;	//Properties for a 3D chart layout.
		PlotArea _PlotArea;			//Properties for the plot area
		ChartElementOutputEnum _ChartElementOutput;	// Indicates whether a DataPoints element
									// containing the chart data points should
									// appear in a data rendering.  Default: Output
		Matrix _ChartMatrix;		// Pseudo matrix to calculate chart data
        Expression _isHYNEsWonderfulVector; // 14 Aug 08 AJM GJL: If true we will use the wonderful HYNE vector imaging for better, clearer and smaller file sizes.
        internal Expression _showTooltips; //3 Oct 08 GJL: Show the tooltips for each data point
        internal Expression _showTooltipsX;
        internal Expression _ToolTipYFormat;
        internal Expression _ToolTipXFormat;
		internal Chart(ReportDefn r, ReportLink p, XmlNode xNode):base(r, p, xNode)
		{
			
            _Type=ChartTypeEnum.Column;
			_Subtype= new Expression(r,p,"Plain",ExpressionType.Enum); //AJM GJL 14082008 Allowing Expression
			_SeriesGroupings=null;
			_CategoryGroupings=null;
			_ChartData=null;
			_Legend=null;
			_CategoryAxis=null;
			_ValueAxis=null;
			_Title=null;
			_PointWidth=0;
            _Palette = new Expression(r, p, "Default", ExpressionType.Enum); //AJM GJL 14082008 Allowing Expression
			_ThreeDProperties=null;
			_PlotArea=null;
			_ChartElementOutput=ChartElementOutputEnum.Output;
            _isHYNEsWonderfulVector = new Expression(r, p, "False", ExpressionType.Boolean);
            _showTooltips = new Expression(r,p,"False",ExpressionType.Boolean);
            _showTooltipsX = new Expression(r, p, "False", ExpressionType.Boolean);
            _ToolTipXFormat = new Expression(r, p, "", ExpressionType.String);
            _ToolTipYFormat = new Expression(r, p, "", ExpressionType.String);

			// Loop thru all the child nodes
			foreach(XmlNode xNodeLoop in xNode.ChildNodes)
			{
				if (xNodeLoop.NodeType != XmlNodeType.Element)
					continue;
				switch (xNodeLoop.Name.ToLowerInvariant())
				{
					case "type":
						_Type = ChartType.GetStyle(xNodeLoop.InnerText);
						if (_Type == ChartTypeEnum.Stock ||
							_Type == ChartTypeEnum.Unknown)
						{
							OwnerReport.rl.LogError(8, "Chart type '" + xNodeLoop.InnerText + "' is not currently supported.");
						}
						break;
					case "subtype":
                        _Subtype = new Expression(r, p, xNodeLoop, ExpressionType.Enum); //AJM GJL 14082008
						break;
					case "seriesgroupings":
						_SeriesGroupings = new SeriesGroupings(r, this, xNodeLoop);
						break;
					case "categorygroupings":
						_CategoryGroupings = new CategoryGroupings(r, this, xNodeLoop);
						break;
					case "chartdata":
						_ChartData = new ChartData(r, this, xNodeLoop);
						break;
					case "legend":
						_Legend = new Legend(r, this, xNodeLoop);
						break;
					case "categoryaxis":
						_CategoryAxis = new CategoryAxis(r, this, xNodeLoop);
						break;
					case "valueaxis":
						_ValueAxis = new ValueAxis(r, this, xNodeLoop);
						break;
					case "title":
						_Title = new Title(r, this, xNodeLoop);
						break;
					case "pointwidth":
						_PointWidth = XmlUtil.Integer(xNodeLoop.InnerText);
						break;
					case "colorby":
					case "fyi:colorby":
						_ColorByCategory = string.Equals(xNodeLoop.InnerText.Trim(), "Category", StringComparison.OrdinalIgnoreCase);
						break;
					case "pointgap":
					case "fyi:pointgap":
						_PointGap = double.TryParse(xNodeLoop.InnerText, System.Globalization.NumberStyles.Float,
							System.Globalization.CultureInfo.InvariantCulture, out double gap) ? Math.Max(0, Math.Min(90, gap)) : 0;
						break;
					case "palette":
                        _Palette = new Expression(r, p, xNodeLoop, ExpressionType.Enum); //AJM GJL 14082008
						break;
					case "custompalettecolors":
					case "fyi:custompalettecolors":
						foreach (XmlNode colour in xNodeLoop.ChildNodes)
						{
							if (colour.NodeType != XmlNodeType.Element)
								continue;
							var c = XmlUtil.ColorFromHtml(colour.InnerText.Trim(), System.Drawing.Color.Empty);
							if (c.IsEmpty)
								OwnerReport.rl.LogError(4, "CustomPaletteColor '" + colour.InnerText + "' is not a colour; ignored.");
							else
								_CustomPaletteColors.Add(c);
						}
						break;
					case "threedproperties":
						_ThreeDProperties = new ThreeDProperties(r, this, xNodeLoop);
						break;
					case "plotarea":
						_PlotArea = new PlotArea(r, this, xNodeLoop);
						break;
					case "chartelementoutput":
						_ChartElementOutput = Majorsilence.Reporting.Rdl.ChartElementOutput.GetStyle(xNodeLoop.InnerText, OwnerReport.rl);
						break;
                    case "hynewonderfulvector": //AJM GJL 14082008
                    case "renderasvector":
                    case "fyi:renderasvector":
                        _isHYNEsWonderfulVector = new Expression(r,p,xNodeLoop,ExpressionType.Boolean);
                        break;
                    case "fyi:tooltip":
                        _showTooltips = new Expression(r, p, xNodeLoop, ExpressionType.Boolean);
                        break;
                    case "fyi:tooltipx":
                        _showTooltipsX = new Expression(r, p, xNodeLoop, ExpressionType.Boolean);
                        break;
                    case "fyi:tooltipyformat":
                        _ToolTipYFormat = new Expression(r, p, xNodeLoop, ExpressionType.Boolean);
                        break;
                    case "fyi:tooltipxformat":
                        _ToolTipXFormat = new Expression(r, p, xNodeLoop, ExpressionType.Boolean);
                        break;
					default:	
						if (DataRegionElement(xNodeLoop))	// try at DataRegion level
							break;
						// don't know this element - log it
						OwnerReport.rl.LogError(4, "Unknown Chart element '" + xNodeLoop.Name + "' ignored.");
						break;
				}
			}
			DataRegionFinish();			// Tidy up the DataRegion

			if (_SeriesGroupings == null && _CategoryGroupings == null)
				OwnerReport.rl.LogError(8, "Chart requires either the SeriesGroupings element or CategoryGroupings element or both.");

            if (OwnerReport.rl.MaxSeverity > 4)     // if we already have severe error don't check for these additional issues
                return;

            // Do some specific checking based on the type of the Chart specified
            switch (_Type)
            {
                case ChartTypeEnum.Bubble:
                    if (_ChartData == null || 
                        _ChartData.Items[0].Datapoints.Items[0].DataValues.Items.Count != 3)
                        OwnerReport.rl.LogError(8, "Bubble charts require three DataPoints defined.");
                    break;
                case ChartTypeEnum.Scatter:
                    if (_ChartData == null ||
                        _ChartData.Items[0].Datapoints.Items[0].DataValues.Items.Count != 2)
                        OwnerReport.rl.LogError(8, "Scatter charts require two DataPoints defined.");
                    break;
                default:
                    break;
            }
            
        }

		async override internal Task FinalPass()
		{
            await base.FinalPass().ConfigureAwait(false);
			if (_SeriesGroupings != null)
                await _SeriesGroupings.FinalPass().ConfigureAwait(false);
			if (_CategoryGroupings != null)
                await _CategoryGroupings.FinalPass().ConfigureAwait(false);
			if (_ChartData != null)
                await _ChartData.FinalPass().ConfigureAwait(false);
			if (_Legend != null)
                await _Legend.FinalPass().ConfigureAwait(false);
			if (_CategoryAxis != null)
                await _CategoryAxis.FinalPass().ConfigureAwait(false);
			if (_ValueAxis != null)
                await _ValueAxis.FinalPass().ConfigureAwait(false);
			if (_Title != null)
                await _Title.FinalPass().ConfigureAwait(false);
			if (_ThreeDProperties != null)
                await _ThreeDProperties.FinalPass().ConfigureAwait(false);
			if (_PlotArea != null)
                await _PlotArea.FinalPass().ConfigureAwait(false);
			//AJM GJL 14082008
            if (_Palette != null)
                await _Palette.FinalPass().ConfigureAwait(false);
            if (_isHYNEsWonderfulVector != null)
                await _isHYNEsWonderfulVector.FinalPass().ConfigureAwait(false);
            if (_showTooltips != null)
                await _showTooltips.FinalPass().ConfigureAwait(false);
            if (_showTooltipsX != null)
                await _showTooltipsX.FinalPass().ConfigureAwait(false);
            if (_Subtype != null)
                await _Subtype.FinalPass().ConfigureAwait(false);
            if (_ToolTipXFormat != null)
                await _ToolTipXFormat.FinalPass().ConfigureAwait(false);
            if (_ToolTipYFormat != null)
                await _ToolTipYFormat.FinalPass().ConfigureAwait(false);


			if (this.OwnerReport.rl.MaxSeverity < 8)	// Don't take this step if already have errors
			{
				_ChartMatrix = GenerateMatrix();        //   GenerateMatrix() needs no error in defn to date
                await _ChartMatrix.FinalPass().ConfigureAwait(false);
			}
			return;
		}

		override internal async Task Run(IPresent ip, Row row)
		{
			Report rpt = ip.Report();

			if (_ChartMatrix == null)	// FinalPass skips building this when the report already has other errors
				return;

			_ChartMatrix.RunReset(rpt);
			Rows _Data = await GetFilteredData(ip.Report(), row).ConfigureAwait(false);
			SetMyData(ip.Report(), _Data);

			if (!await AnyRows(ip, _Data).ConfigureAwait(false))		// if no rows, return
				return;

			// Build the Chart bitmap, along with data regions
			ChartBase cb=null;
			try
			{
				cb = await RunChartBuild(rpt, row).ConfigureAwait(false);

                await ip.Chart(this, row, cb).ConfigureAwait(false);
			}
			catch (Exception ex)
			{
				rpt.rl.LogError(8, string.Format("Exception in Chart handling.\n{0}\n{1}", ex.Message, ex.StackTrace));
			}
			finally
			{
				if (cb != null)
					cb.Dispose();
			}
			return;
		}

		override internal async Task RunPage(Pages pgs, Row row)
		{
			Report rpt = pgs.Report;

			if (await IsHidden(pgs.Report, row).ConfigureAwait(false))
				return;

			if (_ChartMatrix == null)	// FinalPass skips building this when the report already has other errors
				return;

			_ChartMatrix.RunReset(rpt);
			Rows _Data = await GetFilteredData(rpt, row).ConfigureAwait(false);
			SetMyData(rpt, _Data);

			SetPagePositionBegin(pgs);

			if (!await AnyRowsPage(pgs, _Data).ConfigureAwait(false))		// if no rows return
				return;						//   nothing left to do

			// Build the Chart bitmap, along with data regions
			Page p = pgs.CurrentPage;
			ChartBase cb=null;
			try
			{
				cb = await RunChartBuild(rpt, row).ConfigureAwait(false);                   // Build the chart
                cb.DrawScale = PageDrawScale;

                p = await RunPage_Bitmap(pgs, row, rpt, cb).ConfigureAwait(false);

            }
            catch (Exception ex)
			{
				rpt.rl.LogError(8, string.Format("Exception in Chart handling.\n{0}\n{1}", ex.Message, ex.StackTrace));
			}
			finally
			{
				if (cb != null)
					cb.Dispose();
			}

            return;
		}


        // A chart on a page is drawn at three times its layout's 96 pixels to the inch: 288 dpi,
        // where a 96 dpi picture printed its hairlines as blurred grey bands and its labels soft.
        internal const int PageDrawScale = 3;

        // Found once: GetImageEncoders() and the search through it ran for every chart.
        private static readonly Lazy<Imaging.ImageCodecInfo> JpegCodec = new Lazy<Imaging.ImageCodecInfo>(() =>
        {
            foreach (Imaging.ImageCodecInfo c in Imaging.ImageCodecInfo.GetImageEncoders())
            {
                if (c.FormatDescription == "JPEG")
                    return c;
            }
            return null;
        });

        private async Task<Page> RunPage_Bitmap(Pages pgs, Row row, Report rpt, ChartBase cb)
        {
            Page p;
            Draw2.Image im = await cb.ImageAsync(rpt).ConfigureAwait(false);   // Grab the image
            int height = im.Height;                         // save height and width
            int width = im.Width;

            MemoryStream ostrm = new MemoryStream();
            /* The following is a new image saving logic which will allow for higher 
             * quality images using JPEG with 100% quality
             * 06122007AJM */
            Imaging.EncoderParameters encoderParameters;
            encoderParameters = new Imaging.EncoderParameters(1);
            // 20022008 AJM GJL - Centralised class with global encoder settings
            // Assign the whole Param array, not Param[0]: portable across System.Drawing and the
            // SkiaSharp compat shim (whose count-ctor left Param empty before Majorsilence.Forms 26.0.51).
            encoderParameters.Param = new[] { new Imaging.EncoderParameter(Imaging.Encoder.Quality, ImageQualityManager.ChartImageQuality) };
            Imaging.ImageCodecInfo codec = JpegCodec.Value;
            // NOTE: if you are on linux and see "System.ArgumentException: A null reference or invalid value was found [GDI+ status: InvalidParameter]"
            // then you need to install a newer libgdiplus package. This should work on Ubuntu 24.04 or newer "sudo apt-get install libgdiplus"
            im.Save(ostrm, codec, encoderParameters);
            // 06122007AJM The follow has been replaced with the code above
            //im.Save(ostrm, info);	// generate a jpeg   TODO: get png to work with pdf

            byte[] ba = ostrm.ToArray();
            ostrm.Close();
            PageImage pi = new PageImage(IMAGEFORMAT, ba, width, height);   // Create an image
            // The picture has more pixels than the chart's box has at the screen's 96 to the inch,
            // so it is fitted to the box: at its own size a viewer drew it three times too large.
            pi.Sizing = ImageSizingEnum.Fit;

            await RunPageRegionBegin(pgs).ConfigureAwait(false);

            await SetPagePositionAndStyle(rpt, pi, row).ConfigureAwait(false);
            if (pi.SI.BackgroundImage != null)
            {
                pi.SI = (StyleInfo) pi.SI.Clone();      // the style may be shared with other items
                pi.SI.BackgroundImage = null;           // chart already has the background image
            }

            // Only a chart in the body's flow moves to the next page, as a textbox does: in a
            // table cell, or a rectangle in one, it stays with what holds it, which pages itself.
            // Moving alone left the row's rectangle behind and printed the chart a page later.
            if (this.BreaksPageToFit(pgs, pi.Y, pi.H))
            {   // force page break if it doesn't fit on the page
                pgs.NextOrNew();
                pgs.CurrentPage.YOffset = OwnerReport.TopOfPage;
                if (this.YParents != null)
                    pi.Y = 0;
            }

            p = pgs.CurrentPage;

            p.AddObject(pi);    // Put image onto the current page

            await RunPageRegionEnd(pgs).ConfigureAwait(false);

            if (!this.PageBreakAtEnd && !IsTableOrMatrixCell(rpt))
            {
                float newY = pi.Y + pi.H;
                p.YOffset += newY;  // bump the y location
            }
            SetPagePositionEnd(pgs, pi.Y + pi.H);
            return p;
        }

        // internal so tests can build a chart as rendering does and look at its data (ChartHierarchyTests)
        internal async Task<ChartBase> RunChartBuild(Report rpt, Row row)
		{
			// Get the matrix that defines the data; 
			_ChartMatrix.SetMyData(rpt, GetMyData(rpt));	// set the data in the matrix
			int maxColumns;
			int maxRows;
            MatrixCellEntry[,] matrix;
            (matrix, maxRows, maxColumns)= await _ChartMatrix.RunBuild(rpt).ConfigureAwait(false);

			// Build the Chart bitmap, along with data regions
			ChartBase cb=null;
			switch (_Type)
			{
				case ChartTypeEnum.Column:
					cb = new ChartColumn(rpt, row, this, matrix,_showTooltips,_showTooltipsX,_ToolTipYFormat,_ToolTipXFormat);
					break;
				case ChartTypeEnum.Line:
				case ChartTypeEnum.Area:			// handled by line
                    cb = new ChartLine(rpt, row, this, matrix, _showTooltips, _showTooltipsX, _ToolTipYFormat, _ToolTipXFormat);
					break;
				case ChartTypeEnum.Bar:
                    cb = new ChartBar(rpt, row, this, matrix, _showTooltips, _showTooltipsX, _ToolTipYFormat, _ToolTipXFormat);
					break;
				case ChartTypeEnum.Pie:
				case ChartTypeEnum.Doughnut:		// handled by pie
                    cb = new ChartPie(rpt, row, this, matrix, _showTooltips, _showTooltipsX, _ToolTipYFormat, _ToolTipXFormat);
					break;
                case ChartTypeEnum.Bubble:
                case ChartTypeEnum.Scatter:
                    cb = new ChartBubble(rpt, row, this, matrix, _showTooltips, _showTooltipsX, _ToolTipYFormat, _ToolTipXFormat);
                    break;
                case ChartTypeEnum.Map:
                    cb = new ChartMap(rpt, row, this, matrix, _showTooltips, _showTooltipsX, _ToolTipYFormat, _ToolTipXFormat);
                    break;
                case ChartTypeEnum.TreeMap:
                    cb = new ChartTreeMap(rpt, row, this, matrix, _showTooltips, _showTooltipsX, _ToolTipYFormat, _ToolTipXFormat);
                    break;
                case ChartTypeEnum.Sunburst:
                    cb = new ChartSunburst(rpt, row, this, matrix, _showTooltips, _showTooltipsX, _ToolTipYFormat, _ToolTipXFormat);
                    break;
                case ChartTypeEnum.Stock:
				default:
                    cb = new ChartColumn(rpt, row, this, matrix, _showTooltips, _showTooltipsX, _ToolTipYFormat, _ToolTipXFormat);
					break;
			}

			await cb.InitAsync().ConfigureAwait(false);
			return cb;
		}

		// We generate a matrix so at runtime the matrix data engine
		//  will create the necessary summary data for the chart
		private Matrix GenerateMatrix()
		{
			XmlDocument mDoc = new XmlDocument();
			XmlElement m = mDoc.CreateElement("Matrix");
			mDoc.AppendChild(m);
			// Add in DataSetName if provided in Chart
			if (this.DataSetName != null)
			{
				XmlElement dsn = mDoc.CreateElement("DataSetName");
				dsn.InnerText = this.DataSetName;
				m.AppendChild(dsn);
			}

			/* MatrixColumns -- required but not really used for this case
			XmlElement mcols = mDoc.CreateElement("MatrixColumns");
			m.AppendChild(mcols);
			XmlElement mcol = mDoc.CreateElement("MatrixColumn");
			mcols.AppendChild(mcol);
			XmlElement w = mDoc.CreateElement("Width");
			w.InnerText = "1in";
			mcol.AppendChild(w); Moved this to below GJL */ 

			// ColumnGroupings -- cooresponds to SeriesGroupings
			GenerateMatrixSeries(mDoc, m);

			// RowGroupings -- corresponds to CategoryGroupings
			GenerateMatrixCategories(mDoc, m);

			// MatrixRows -- corresponds to ChartData
			XmlElement mrs = mDoc.CreateElement("MatrixRows"); // DataPoints
			m.AppendChild(mrs);
            XmlElement mr = mDoc.CreateElement("MatrixRow"); //DataPoint
			mrs.AppendChild(mr);
			XmlElement h = mDoc.CreateElement("Height");
			h.InnerText = "1in";				
            mr.AppendChild(h);
            XmlElement mcs = mDoc.CreateElement("MatrixCells"); //DataValues
			mr.AppendChild(mcs);//Moved this out of the loops GJL
			foreach (ChartSeries cs in this.ChartData.Items)
			{
				
                foreach (DataPoint dp in cs.Datapoints.Items)
				{
					
					XmlElement mc = mDoc.CreateElement("MatrixCell");  //DataValue
					mcs.AppendChild(mc);
					XmlElement mcris = mDoc.CreateElement("ReportItems");
					mc.AppendChild(mcris);
					XmlElement mcri = mDoc.CreateElement("ChartExpression");
					mcris.AppendChild(mcri);
                    
                    /* Added this so that the plot type can be seen when
                     * the chart it being drawn
                     * 05122007AJM */
                    XmlElement aPlotType = mDoc.CreateElement("PlotType");
                    aPlotType.InnerText = cs.PlotType.ToString();
                    mcri.AppendChild(aPlotType);

                    /*Custom Element for Colour GJL 18092008*/
                    XmlElement aColour = mDoc.CreateElement("Color");
                    aColour.InnerText = cs.Colour;
                    mcri.AppendChild(aColour);

                    /*Custom Element for YAxis GJL 14022008*/
                    XmlElement aYaxis = mDoc.CreateElement("YAxis");
                    aYaxis.InnerText = cs.YAxis.ToString();
                    mcri.AppendChild(aYaxis);

                    //Custom Element to stop datapoint from showing // GJL 
                    XmlElement NoMarker = mDoc.CreateElement("NoMarker");
                    NoMarker.InnerText = cs.NoMarker.ToString();
                    mcri.AppendChild(NoMarker);

                    //Custom Element to change size of lines // GJL 
                    XmlElement LineSize = mDoc.CreateElement("LineSize");
                    LineSize.InnerText = cs.LineSize;
                    mcri.AppendChild(LineSize);
                     

                    XmlElement dvl = mDoc.CreateElement("DataPoint");
                    dvl.InnerText = this.OwnerReport.CreateDynamicName(dp);
                    mcri.AppendChild(dvl);

                    XmlElement dvs = mDoc.CreateElement("DataValues");
                    mcri.AppendChild(dvs);
                    foreach (DataValue dv in dp.DataValues.Items)
                    {
                        XmlElement dvv = mDoc.CreateElement("DataValue");
                        dvs.AppendChild(dvv);
                        XmlElement dve = mDoc.CreateElement("Value");
                        dvv.AppendChild(dve);
                        dve.InnerText = dv.Value.Source;
					}
				}
			}

			Matrix mt = new Matrix(this.OwnerReport, this, m);
			return mt;	
		}

        // Handle simple case with single expression
        void CreateChartExpression(XmlDocument mDoc, XmlElement ce, string expr, Expression label)
        {
            XmlElement dvs = mDoc.CreateElement("DataValues");
            ce.AppendChild(dvs);

            XmlElement dvv = mDoc.CreateElement("DataValue");
            dvs.AppendChild(dvv);
            XmlElement dve = mDoc.CreateElement("Value");
            dvv.AppendChild(dve);
            dve.InnerText = expr;
            if (label == null)
                return;

            XmlElement lbl = mDoc.CreateElement("ChartLabel");
            ce.AppendChild(lbl);
            lbl.InnerText = label.Source;
        }

		// A category's or series' group keeps its Filters in the matrix that groups the chart's data.
		static void CopyFilters(XmlDocument mDoc, XmlElement grouping, Filters filters)
		{
			if (filters == null)
				return;
			XmlElement fs = mDoc.CreateElement("Filters");
			grouping.AppendChild(fs);
			foreach (Filter filter in filters.Items)
			{
				if (filter.FilterExpression == null || filter.FilterValues == null)
					continue;		// already reported as an error
				XmlElement f = mDoc.CreateElement("Filter");
				fs.AppendChild(f);
				XmlElement fe = mDoc.CreateElement("FilterExpression");
				fe.InnerText = filter.FilterExpression.Source;
				f.AppendChild(fe);
				XmlElement op = mDoc.CreateElement("Operator");
				op.InnerText = filter.FilterOperator.ToString();
				f.AppendChild(op);
				XmlElement values = mDoc.CreateElement("FilterValues");
				f.AppendChild(values);
				foreach (FilterValue fv in filter.FilterValues.Items)
				{
					XmlElement v = mDoc.CreateElement("FilterValue");
					v.InnerText = fv.Expression.Source;
					values.AppendChild(v);
				}
			}
		}

		void GenerateMatrixCategories(XmlDocument mDoc, XmlNode m)
		{
			XmlElement rgs = mDoc.CreateElement("RowGroupings");
			m.AppendChild(rgs);
			if (this.CategoryGroupings == null)
			{
				XmlElement rg = mDoc.CreateElement("RowGrouping");
				rgs.AppendChild(rg);
				XmlElement width = mDoc.CreateElement("Width");
				width.InnerText = "1in";
				rg.AppendChild(width);
				XmlElement dr = mDoc.CreateElement("DynamicRows");
				rg.AppendChild(dr);
				
				XmlElement drgrp = mDoc.CreateElement("Grouping");
				dr.AppendChild(drgrp);
				XmlElement drges = mDoc.CreateElement("GroupExpressions");
				drgrp.AppendChild(drges);
				XmlElement drris = mDoc.CreateElement("ReportItems");
				dr.AppendChild(drris);
				XmlElement drge = mDoc.CreateElement("GroupExpression");
				drges.AppendChild(drge);
				drge.InnerText = "";
				XmlElement drri = mDoc.CreateElement("ChartExpression");
				drris.AppendChild(drri);
                CreateChartExpression(mDoc, drri, "", null);
				return;
			}

			foreach (CategoryGrouping catGrp in this.CategoryGroupings.Items)
			{
				XmlElement rg = mDoc.CreateElement("RowGrouping");
				rgs.AppendChild(rg);
				XmlElement width = mDoc.CreateElement("Width");
				width.InnerText = "1in";
				rg.AppendChild(width);
				//Additional for static rows...not yet implemented
                if (catGrp.StaticCategories != null && catGrp.StaticCategories.Items.Count == 1)
                {
                    // One static category holds every row, as a chart with no categories does: group on a
                    // constant and show the member's label.
                    XmlElement dr = mDoc.CreateElement("DynamicRows");
                    rg.AppendChild(dr);
                    XmlElement drgrp = mDoc.CreateElement("Grouping");
                    dr.AppendChild(drgrp);
                    XmlElement drges = mDoc.CreateElement("GroupExpressions");
                    drgrp.AppendChild(drges);
                    XmlElement drge = mDoc.CreateElement("GroupExpression");
                    drges.AppendChild(drge);
                    drge.InnerText = "";
                    XmlElement drris = mDoc.CreateElement("ReportItems");
                    dr.AppendChild(drris);
                    XmlElement drri = mDoc.CreateElement("ChartExpression");
                    drris.AppendChild(drri);
                    CreateChartExpression(mDoc, drri, catGrp.StaticCategories.Items[0].Label?.Source ?? "", null);
                }
                else if (catGrp.StaticCategories != null)
                {
                    XmlElement dr = mDoc.CreateElement("StaticRows");
                    rg.AppendChild(dr);

                }
                else
                {
                    XmlElement dr = mDoc.CreateElement("DynamicRows");
                    rg.AppendChild(dr);

                    XmlElement drgrp = mDoc.CreateElement("Grouping");
                    dr.AppendChild(drgrp);
                    XmlElement drges = mDoc.CreateElement("GroupExpressions");
                    drgrp.AppendChild(drges);
                    XmlElement drris = mDoc.CreateElement("ReportItems");
                    dr.AppendChild(drris);
                    foreach (GroupExpression ge in catGrp.DynamicCategories.Grouping.GroupExpressions.Items)
                    {
                        XmlElement drge = mDoc.CreateElement("GroupExpression");
                        drges.AppendChild(drge);
                        drge.InnerText = ge.Expression.Source;
                    }
                    CopyFilters(mDoc, drgrp, catGrp.DynamicCategories.Grouping.Filters);
                    // A group on several expressions is still one category: DynamicRows takes exactly one
                    // display item, so it shows the first expression, as it does for a one-expression group.
                    XmlElement drri = mDoc.CreateElement("ChartExpression");
                    drris.AppendChild(drri);
                    CreateChartExpression(mDoc, drri, catGrp.DynamicCategories.Grouping.GroupExpressions.Items[0].Expression.Source, catGrp.DynamicCategories.Label);

                    if (catGrp.DynamicCategories.Sorting != null)
                    {
                        XmlElement drsrt = mDoc.CreateElement("Sorting");
                        dr.AppendChild(drsrt);
                        foreach (SortBy sb in catGrp.DynamicCategories.Sorting.Items)
                        {
                            XmlElement drsrtby = mDoc.CreateElement("SortBy");
                            drsrt.AppendChild(drsrtby);
                            XmlElement srtexp = mDoc.CreateElement("SortExpression");
                            srtexp.InnerText = sb.SortExpression.Source;
                            drsrtby.AppendChild(srtexp);
                            if (sb.Direction == SortDirectionEnum.Descending)
                            {
                                XmlElement srtdir = mDoc.CreateElement("Direction");
                                srtdir.InnerText = "Descending";
                                drsrtby.AppendChild(srtdir);
                            }
                        }
                    }
                }				
			}
		}
		
		void GenerateMatrixSeries(XmlDocument mDoc, XmlNode m)
		{
			XmlElement cgs = mDoc.CreateElement("ColumnGroupings");
			m.AppendChild(cgs);
			if (this.SeriesGroupings == null)
			{
				XmlElement cg = mDoc.CreateElement("ColumnGrouping");
				cgs.AppendChild(cg);
				XmlElement h = mDoc.CreateElement("Height");
				h.InnerText = "1in";
				cg.AppendChild(h);
				XmlElement dc = mDoc.CreateElement("DynamicColumns");
				cg.AppendChild(dc);
				
				XmlElement dcgrp = mDoc.CreateElement("Grouping");
				dc.AppendChild(dcgrp);
				XmlElement dcges = mDoc.CreateElement("GroupExpressions");
				dcgrp.AppendChild(dcges);
				XmlElement dcris = mDoc.CreateElement("ReportItems");
				dc.AppendChild(dcris);
				XmlElement dcge = mDoc.CreateElement("GroupExpression");
				dcges.AppendChild(dcge);
				dcge.InnerText = "";
				XmlElement dcri = mDoc.CreateElement("ChartExpression");
				dcris.AppendChild(dcri);
                CreateChartExpression(mDoc, dcri, "", null);

                XmlElement mcols = mDoc.CreateElement("MatrixColumns");
                m.AppendChild(mcols);
                XmlElement mcol = mDoc.CreateElement("MatrixColumn");
                mcols.AppendChild(mcol);
                XmlElement w = mDoc.CreateElement("Width");
                w.InnerText = "1in";
                mcol.AppendChild(w); //GJL

				return;
			}

			foreach (SeriesGrouping serGrp in this.SeriesGroupings.Items)
			{
                XmlElement cg = mDoc.CreateElement("ColumnGrouping");
                cgs.AppendChild(cg);
                XmlElement h = mDoc.CreateElement("Height");
                h.InnerText = "1in";
                cg.AppendChild(h);
				//GJL 041207
              
                XmlElement mcols = mDoc.CreateElement("MatrixColumns");
                m.AppendChild(mcols);
                if (serGrp.StaticSeries != null)
                {  
                    XmlElement sgs = mDoc.CreateElement("StaticColumns");
                    cg.AppendChild(sgs);
                    foreach (StaticMember sm in serGrp.StaticSeries.Items)
                    {
                        XmlElement sg = mDoc.CreateElement("StaticColumn");
                        sgs.AppendChild(sg);

                        XmlElement sgRI = mDoc.CreateElement("ReportItems");                        
                        sg.AppendChild(sgRI);
                        XmlElement sgRIe = mDoc.CreateElement("ChartExpression");
                        sgRI.AppendChild(sgRIe);
                        CreateChartExpression(mDoc, sgRIe, sm.Label.Source, sm.Label);

                   
                        XmlElement mcol = mDoc.CreateElement("MatrixColumn");
                        mcols.AppendChild(mcol);
                        XmlElement w = mDoc.CreateElement("Width");
                        w.InnerText = "1in";
                        mcol.AppendChild(w);

                    }
                }

                //end GJL
                else
                {                
                    XmlElement mcol = mDoc.CreateElement("MatrixColumn");
                    mcols.AppendChild(mcol);
                    XmlElement w = mDoc.CreateElement("Width");
                    w.InnerText = "1in";
                    mcol.AppendChild(w); //GJL
                    
                    XmlElement dc = mDoc.CreateElement("DynamicColumns");
                    cg.AppendChild(dc);

                    XmlElement dcgrp = mDoc.CreateElement("Grouping");
                    dc.AppendChild(dcgrp);
                    XmlElement dcges = mDoc.CreateElement("GroupExpressions");
                    dcgrp.AppendChild(dcges);
                    XmlElement dcris = mDoc.CreateElement("ReportItems");
                    dc.AppendChild(dcris);
                    if (serGrp.DynamicSeries != null)
                    {
                        foreach (GroupExpression ge in serGrp.DynamicSeries.Grouping.GroupExpressions.Items)
                        {
                            XmlElement dcge = mDoc.CreateElement("GroupExpression");
                            dcges.AppendChild(dcge);
                            dcge.InnerText = ge.Expression.Source;
                        }
                        CopyFilters(mDoc, dcgrp, serGrp.DynamicSeries.Grouping.Filters);
                        // One series per group however many expressions it groups on: DynamicColumns takes
                        // exactly one display item and one Sorting.
                        XmlElement dcri = mDoc.CreateElement("ChartExpression");
                        dcris.AppendChild(dcri);
                        CreateChartExpression(mDoc, dcri, serGrp.DynamicSeries.Grouping.GroupExpressions.Items[0].Expression.Source, serGrp.DynamicSeries.Label);

                        if (serGrp.DynamicSeries.Sorting != null)
                        {
                            XmlElement dcsrt = mDoc.CreateElement("Sorting");
                            dc.AppendChild(dcsrt);
                            foreach (SortBy sb in serGrp.DynamicSeries.Sorting.Items)
                            {
                                XmlElement dcsrtby = mDoc.CreateElement("SortBy");
                                dcsrt.AppendChild(dcsrtby);
                                XmlElement srtexp = mDoc.CreateElement("SortExpression");
                                srtexp.InnerText = sb.SortExpression.Source;
                                dcsrtby.AppendChild(srtexp);
                                if (sb.Direction == SortDirectionEnum.Descending)
                                {
                                    XmlElement srtdir = mDoc.CreateElement("Direction");
                                    srtdir.InnerText = "Descending";
                                    dcsrtby.AppendChild(srtdir);
                                }
                            }
                        }
                    }
                    else
                    {
                        XmlElement dcge = mDoc.CreateElement("GroupExpression");
                        dcges.AppendChild(dcge);
                        dcge.InnerText = "=''";          // just put in constant expression
                        XmlElement dcri = mDoc.CreateElement("ChartExpression");
                        dcris.AppendChild(dcri);
                        CreateChartExpression(mDoc, dcri, "=''", null);
                    }
                }
             }
		}

		internal ChartTypeEnum Type
		{
			get { return  _Type; }
			set {  _Type = value; }
		}

		internal Expression Subtype //AJM GJL 14082008
		{
			get { return  _Subtype; }
			//set {  _Subtype = value; }
		}

		internal SeriesGroupings SeriesGroupings
		{
			get { return  _SeriesGroupings; }
			set {  _SeriesGroupings = value; }
		}

		internal CategoryGroupings CategoryGroupings
		{
			get { return  _CategoryGroupings; }
			set {  _CategoryGroupings = value; }
		}

		internal ChartData ChartData
		{
			get { return  _ChartData; }
			set {  _ChartData = value; }
		}

		internal Legend Legend
		{
			get { return  _Legend; }
			set {  _Legend = value; }
		}

		internal CategoryAxis CategoryAxis
		{
			get { return  _CategoryAxis; }
			set {  _CategoryAxis = value; }
		}

		internal ValueAxis ValueAxis
		{
			get { return  _ValueAxis; }
			set {  _ValueAxis = value; }
		}

		internal Title Title
		{
			get { return  _Title; }
			set {  _Title = value; }
		}

		/// <summary>
		/// Whether a column or bar chart takes the palette's colours by category and not by series (the
		/// ColorBy element, this engine's own: Series, the default, or Category). Every column of a
		/// category is then in its colour, and the legend lists the categories.
		/// </summary>
		internal bool ColorByCategory
		{
			get { return  _ColorByCategory && (_Type == ChartTypeEnum.Column || _Type == ChartTypeEnum.Bar); }
			set {  _ColorByCategory = value; }
		}

		/// <summary>
		/// How much of a column's share of its category is left empty beside it, as a percentage, half
		/// on either side (the PointGap element, this engine's own). It is read with PointWidth, which
		/// says how much of the category its columns share: without one a column chart is set out the
		/// engine's way.
		/// </summary>
		internal double PointGap
		{
			get { return  _PointGap; }
			set {  _PointGap = value; }
		}

		internal int PointWidth
		{
			get { return  _PointWidth; }
			set {  _PointWidth = value; }
		}

		internal Expression Palette
		{
			get { return  _Palette; }
			//set {  _Palette = value; }
		}

		/// <summary>
		/// The Custom palette's colours in order: CustomPaletteColors, one CustomPaletteColor
		/// each. The palette takes the nth for the nth series, or for a chart coloured by
		/// category the nth category, and starts over past the last. A static series with a
		/// colour of its own keeps it.
		/// </summary>
		internal List<System.Drawing.Color> CustomPaletteColors
		{
			get { return _CustomPaletteColors; }
		}

		internal ThreeDProperties ThreeDProperties
		{
			get { return  _ThreeDProperties; }
			set {  _ThreeDProperties = value; }
		}

		internal PlotArea PlotArea
		{
			get { return  _PlotArea; }
			set {  _PlotArea = value; }
		}

		internal ChartElementOutputEnum ChartElementOutput
		{
			get { return  _ChartElementOutput; }
			set {  _ChartElementOutput = value; }
		}

		internal Matrix ChartMatrix
		{
			get { return _ChartMatrix; }
		}

		// Runtime data; either original query if no groups
		// or sorting or a copied version that is grouped/sorted
		private Rows GetMyData(Report rpt)
		{
			return rpt.Cache.Get(this, "data") as Rows;
		}

		internal void SetMyData(Report rpt, Rows data)
		{
			if (data == null)
				rpt.Cache.Remove(this, "data");
			else
				rpt.Cache.AddReplace(this, "data", data);
		}
	}
}
