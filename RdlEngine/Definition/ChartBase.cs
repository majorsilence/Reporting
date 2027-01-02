
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;

using Draw2 = Majorsilence.Forms.Drawing;
using Drawing2D = Majorsilence.Forms.Drawing.Drawing2D;
using Imaging = Majorsilence.Forms.Drawing.Imaging;



namespace Majorsilence.Reporting.Rdl
{
    ///<summary>
    /// Base class of all charts.
    ///</summary>
    internal abstract class ChartBase : IDisposable
    {
        protected Chart _ChartDefn; // GJL 14082008 Using Vector Graphics
        MatrixCellEntry[,] _Grid;           // as the matrix built it: a header row and column per grouping
        MatrixCellEntry[,] _DataDefn;       // as the chart reads it (see ReadsEveryLevel)
        protected Draw2.Bitmap _bm;
        protected ChartLayout Layout;
        Draw2.Brush[] _SeriesBrush;
        ChartMarkerEnum[] _SeriesMarker;
        protected int _LastCategoryWidth = 0;
        protected Row _row;					// row chart created on
        protected int _gridIncrs = 10; //PJR 20071113 - made global to class so it can be "adjusted" to fit MAX value
        protected bool _showToolTips;
        protected bool _showToolTipsX;
        protected string _tooltipXFormat;
        protected string _tooltipYFormat;

        internal ChartBase(Report r, Row row, Chart c, MatrixCellEntry[,] m, Expression showTooltips, Expression showTooltipsX, Expression _ToolTipYFormat, Expression _ToolTipXFormat)
        {
            _ChartDefn = c;
            _row = row;
            _Grid = m;
            _DataDefn = ReadsEveryLevel ? m : SingleLevelGrid(m, SeriesHeaderRowCount, CategoryLevelCount);
            _bm = null;
            int width = _ChartDefn.WidthCalc(r, null);
            int height = RSize.PixelsFromPoints(_ChartDefn.HeightOrOwnerHeight);
            Layout = new ChartLayout(width, height);
            _SeriesBrush = null;
            _SeriesMarker = null;

            // evaluated by InitAsync: a constructor cannot await
            _initReport = r;
            _showTooltipsExpr = showTooltips;
            _showTooltipsXExpr = showTooltipsX;
            _tooltipYFormatExpr = _ToolTipYFormat;
            _tooltipXFormatExpr = _ToolTipXFormat;
        }

        /// <summary>
        /// Whether the chart reads the grid with all its header rows and columns (TreeMap, Sunburst).
        /// The others read column 0 as the category and row 0 as the series, and get a grid with
        /// one of each however many groupings the chart has.
        /// </summary>
        protected virtual bool ReadsEveryLevel => false;

        /// <summary>
        /// The grid without its outer header rows and columns: the innermost series header is row 0,
        /// the innermost category header is column 0, and every data cell follows them.
        /// </summary>
        internal static MatrixCellEntry[,] SingleLevelGrid(MatrixCellEntry[,] grid, int headerRows, int levels)
        {
            if (headerRows == 1 && levels == 1)
                return grid;

            var single = new MatrixCellEntry[grid.GetLength(0) - headerRows + 1, grid.GetLength(1) - levels + 1];
            for (int row = 0; row < single.GetLength(0); row++)
            {
                for (int col = 0; col < single.GetLength(1); col++)
                    single[row, col] = grid[row + headerRows - 1, col + levels - 1];
            }
            return single;
        }

        private Report _initReport;
        private Expression _showTooltipsExpr, _showTooltipsXExpr, _tooltipYFormatExpr, _tooltipXFormatExpr;

        /// <summary>Evaluates the tooltip settings; call once after construction, before Draw.</summary>
        internal async Task InitAsync()
        {
            _showToolTips = await _showTooltipsExpr.EvaluateBoolean(_initReport, _row).ConfigureAwait(false);
            _showToolTipsX = await _showTooltipsXExpr.EvaluateBoolean(_initReport, _row).ConfigureAwait(false);
            _tooltipYFormat = await _tooltipYFormatExpr.EvaluateString(_initReport, _row).ConfigureAwait(false);
            _tooltipXFormat = await _tooltipXFormatExpr.EvaluateString(_initReport, _row).ConfigureAwait(false);
        }

        internal virtual Task Draw(Report rpt)
        {
            return Task.CompletedTask;
        }

        protected Row ChartRow
        {
            get { return _row; }
        }

        internal async Task SaveAsync(Report rpt, System.IO.Stream stream, Imaging.ImageFormat im)
        {
            await EnsureDrawn(rpt).ConfigureAwait(false);
            _bm.Save(stream, im);
        }

        internal async Task<Draw2.Image> ImageAsync(Report rpt) // GJL 14082008 Using Vector Graphics
        {
            await EnsureDrawn(rpt).ConfigureAwait(false);
            return _bm;
        }

        // Draw used to be called without being awaited, so an exception inside it (a sparkline whose plot area
        // has no height, for one) was lost and the half-drawn bitmap was still saved. That output is kept, but
        // the failure is now logged as a warning instead of vanishing.
        private async Task EnsureDrawn(Report rpt)
        {
            if (_bm != null)
                return;
            try
            {
                await Draw(rpt).ConfigureAwait(false);
            }
            catch (Exception e) when (_bm != null)
            {
                rpt.rl.LogError(4, "Chart drawing stopped early: " + e.Message);
            }
        }

        protected Draw2.Bitmap CreateSizedBitmap()
        {
            if (_bm != null)
            {
                _bm.Dispose();
                _bm = null;
            }
            _bm = new Draw2.Bitmap(Layout.Width * DrawScale, Layout.Height * DrawScale);
            return _bm;
        }

        /// <summary>
        /// How many of the bitmap's pixels each pixel of the chart's layout is drawn on. The layout is
        /// worked out in pixels at 96 to the inch; a chart going to a page is drawn finer than that,
        /// so its lines and text are not a 96 dpi picture enlarged on paper.
        /// </summary>
        internal int DrawScale { get; set; } = 1;

        /// <summary>The graphics every chart draws on: the bitmap's, in the layout's pixels.</summary>
        protected Draw2.Graphics CreateGraphics()
        {
            Draw2.Graphics g = Draw2.Graphics.FromImage(_bm);
            if (DrawScale != 1)
                g.ScaleTransform(DrawScale, DrawScale);
            return g;
        }

        protected Draw2.Bitmap CreateSizedBitmap(int W, int H)
        {
            if (_bm != null)
            {
                _bm.Dispose();
                _bm = null;
            }
            _bm = new Draw2.Bitmap(W * DrawScale, H * DrawScale);
            return _bm;
        }

        protected int AxisTickMarkMajorLen
        {
            get { return 6; }
        }

        protected int AxisTickMarkMinorLen
        {
            get { return 3; }
        }

        protected int CategoryCount
        {
            get { return (_DataDefn.GetLength(0) - 1); }
        }

        protected Chart ChartDefn
        {
            get { return _ChartDefn; }
        }

        protected MatrixCellEntry[,] DataDefn
        {
            get { return _DataDefn; }
        }

        protected async Task<Draw2.Brush[]> SeriesBrush(Report rpt, Row row, ReportDefn defn)
        {
            if (_SeriesBrush == null)
                _SeriesBrush = await GetSeriesBrushes(rpt, row, defn).ConfigureAwait(false);  // These are all from Brushes class; so no Dispose should be used
            return _SeriesBrush;
        }

        protected ChartMarkerEnum[] SeriesMarker
        {
            get
            {
                if (_SeriesMarker == null)
                    _SeriesMarker = GetSeriesMarkers();
                return _SeriesMarker;
            }
        }

        protected int SeriesCount
        {
            get { return (_DataDefn.GetLength(1) - 1); }
        }

        protected async Task DrawChartStyle(Report rpt, Draw2.Graphics g)
        {
            System.Drawing.Rectangle rect = new System.Drawing.Rectangle(0, 0, Layout.Width, Layout.Height);
            if (_ChartDefn.Style == null)
            {
                g.FillRectangle(Draw2.Brushes.White, rect);
            }
            else
            {
                Row r = FirstChartRow(rpt);
                await _ChartDefn.Style.DrawBorder(rpt, g, r, rect).ConfigureAwait(false);
                await _ChartDefn.Style.DrawBackground(rpt, g, r, rect).ConfigureAwait(false);
            }

            return;
        }

        // What the legend lists: the series, or the categories of a chart coloured by them.
        int LegendEntries => ChartDefn.ColorByCategory ? CategoryCount : SeriesCount;

        async Task<string> LegendLabel(Report rpt, int entry) => ChartDefn.ColorByCategory
            ? LabelText((await GetCategoryLabel(rpt, entry).ConfigureAwait(false)).value)
            : await GetSeriesLabel(rpt, entry).ConfigureAwait(false);

        Task<Draw2.Brush> LegendBrush(Report rpt, int entry) => ChartDefn.ColorByCategory
            ? GetSeriesBrush(rpt, entry, 1) : GetSeriesBrush(rpt, 1, entry);

        // Draws the Legend and then returns the rectangle it drew in
        protected async Task<System.Drawing.Rectangle> DrawLegend(Report rpt, Draw2.Graphics g, bool bMarker, bool bBeforePlotDrawn)
        {
            Legend l = _ChartDefn.Legend;
            if (l == null)
                return System.Drawing.Rectangle.Empty;
            if (!l.Visible)
                return System.Drawing.Rectangle.Empty;
            if (_ChartDefn.SeriesGroupings == null)
                return System.Drawing.Rectangle.Empty;
            if (bBeforePlotDrawn)
            {
                if (this.IsLegendInsidePlotArea())
                    return System.Drawing.Rectangle.Empty;
            }
            else if (!IsLegendInsidePlotArea())         // Only draw legend after if inside the plot
                return System.Drawing.Rectangle.Empty;

            Draw2.Font drawFont = null;
            Draw2.Brush drawBrush = null;
            Draw2.StringFormat drawFormat = null;

            // calculated bounding rectangle of the legend
            System.Drawing.Rectangle rRect;
            Style s = l.Style;
            try     // no matter what we want to dispose of the graphic resources
            {
                if (s == null)
                {
                    drawFont = new Draw2.Font("Arial", 10);
                    drawBrush = new Draw2.SolidBrush(System.Drawing.Color.Black);
                    drawFormat = new Draw2.StringFormat();
                    drawFormat.Alignment = Draw2.StringAlignment.Near;
                }
                else
                {
                    drawFont = await s.GetFont(rpt, null).ConfigureAwait(false);
                    drawBrush = await s.GetBrush(rpt, null).ConfigureAwait(false);
                    drawFormat = await s.GetStringFormat(rpt, null, Draw2.StringAlignment.Near).ConfigureAwait(false);
                }

                int x, y, h;
                int maxTextWidth, maxTextHeight;
                drawFormat.FormatFlags |= Draw2.StringFormatFlags.NoWrap;
                System.Drawing.Size[] sizes;

                (sizes, maxTextWidth, maxTextHeight) = await DrawLegendMeasure(rpt, g, drawFont, drawFormat,
                 new System.Drawing.SizeF(Layout.Width, Layout.Height)).ConfigureAwait(false);
                int boxSize = (int)(maxTextHeight * .8);
                int totalItemWidth = 0;         // width of a legend item
                int totalWidth, totalHeight;    // final height and width of legend

                // calculate the height and width of the rectangle
                switch (l.Layout)
                {
                    case LegendLayoutEnum.Row:
                        // we need to loop thru all the width
                        totalWidth = 0;
                        for (int i = 0; i < LegendEntries; i++)
                        {
                            if (sizes[i].Width != 0)  //14052008WRP when legend valeus are 0 don't add extra boxsize
                                totalWidth += (sizes[i].Width + (boxSize * 2));
                        }
                        totalHeight = (int)(maxTextHeight + (maxTextHeight * .1));
                        h = totalHeight;
                        totalItemWidth = maxTextWidth + (boxSize * 2);
                        drawFormat.Alignment = Draw2.StringAlignment.Near;    // Force alignment to near
                        break;
                    case LegendLayoutEnum.Table:
                        // for table we simplify to have TWO columns (i.e. don't do anything too tricky
                        totalWidth = totalItemWidth = (maxTextWidth + (boxSize * 2)) * 2;     // make width twice as big as longest entry
                        h = (int)(maxTextHeight + (maxTextHeight * .1));
                        totalHeight = h * (LegendEntries + (LegendEntries % 2)) / 2;
                        break;
                    case LegendLayoutEnum.Column:
                    default:
                        totalWidth = totalItemWidth = maxTextWidth + (boxSize * 2);
                        h = (int)(maxTextHeight + (maxTextHeight * .1));
                        totalHeight = h * LegendEntries;
                        break;
                }

                // A legend given its place is framed around its padding: room inside its border,
                // around its entries. Without Bounds the padding stays room outside the frame.
                int padLeft = 0, padTop = 0, padRight = 0, padBottom = 0;
                if (s != null && l.Bounds != null)
                {
                    padLeft = await s.EvalPaddingLeftPx(rpt, null).ConfigureAwait(false);
                    padTop = await s.EvalPaddingTopPx(rpt, null).ConfigureAwait(false);
                    padRight = await s.EvalPaddingRightPx(rpt, null).ConfigureAwait(false);
                    padBottom = await s.EvalPaddingBottomPx(rpt, null).ConfigureAwait(false);
                }

                // A row of entries wider than the chart is broken into rows of as many as fit,
                // each entry in a cell as wide as the widest so the rows line up.
                int rowEntries = int.MaxValue, legendRows = 1;
                int entries = 0;
                foreach (System.Drawing.Size size in sizes)
                    if (size.Width != 0)
                        entries++;

                // A row with Crystal's metrics is measured whole from its font and widest label.
                bool crystal = l.Metrics == LegendMetricsEnum.Crystal && l.Layout == LegendLayoutEnum.Row && entries > 0;
                CrystalLegendRow crystalRow = default;
                if (crystal)
                {
                    crystalRow = CrystalLegendRow.Measure(drawFont.SizeInPoints * 96f / 72f, maxTextWidth, entries, Layout.Width);
                    rowEntries = crystalRow.PerRow;
                    legendRows = crystalRow.Rows;
                    totalWidth = crystalRow.Width;
                    totalHeight = crystalRow.Height;
                    h = crystalRow.RowPitch;
                    drawFormat.Alignment = Draw2.StringAlignment.Near;
                    drawFormat.LineAlignment = Draw2.StringAlignment.Center;
                }
                else if (l.Layout == LegendLayoutEnum.Row)
                {
                    int perRow = LegendRowEntries(totalWidth, totalItemWidth, entries, Layout.Width - padLeft - padRight - 2);
                    if (perRow < entries)
                    {
                        rowEntries = perRow;
                        legendRows = (entries + perRow - 1) / perRow;
                        totalWidth = perRow * totalItemWidth;
                        totalHeight = h * legendRows;
                    }
                }
                totalWidth += padLeft + padRight;
                totalHeight += padTop + padBottom;

                // calculate the location of the legend rectangle
                if (this.IsLegendInsidePlotArea())
                    switch (l.Position)
                    {
                        case LegendPositionEnum.BottomCenter:
                            x = Layout.PlotArea.X + (Layout.PlotArea.Width / 2) - (totalWidth / 2);
                            y = Layout.PlotArea.Y + Layout.PlotArea.Height - totalHeight - 2;
                            break;
                        case LegendPositionEnum.BottomLeft:
                        case LegendPositionEnum.LeftBottom:
                            x = Layout.PlotArea.X + 2;
                            y = Layout.PlotArea.Y + Layout.PlotArea.Height - totalHeight - 2;
                            break;
                        case LegendPositionEnum.BottomRight:
                        case LegendPositionEnum.RightBottom:
                            x = Layout.PlotArea.X + Layout.PlotArea.Width - totalWidth;
                            y = Layout.PlotArea.Y + Layout.PlotArea.Height - totalHeight - 2;
                            break;
                        case LegendPositionEnum.LeftCenter:
                            x = Layout.PlotArea.X + 2;
                            y = Layout.PlotArea.Y + (Layout.PlotArea.Height / 2) - (totalHeight / 2);
                            break;
                        case LegendPositionEnum.LeftTop:
                        case LegendPositionEnum.TopLeft:
                            x = Layout.PlotArea.X + 2;
                            y = Layout.PlotArea.Y + 2;
                            break;
                        case LegendPositionEnum.RightCenter:
                            x = Layout.PlotArea.X + Layout.PlotArea.Width - totalWidth - 2;
                            y = Layout.PlotArea.Y + (Layout.PlotArea.Height / 2) - (totalHeight / 2);
                            break;
                        case LegendPositionEnum.TopCenter:
                            x = Layout.PlotArea.X + (Layout.PlotArea.Width / 2) - (totalWidth / 2);
                            y = Layout.PlotArea.Y + +2;
                            break;
                        case LegendPositionEnum.TopRight:
                        case LegendPositionEnum.RightTop:
                        default:
                            x = Layout.PlotArea.X + Layout.PlotArea.Width - totalWidth - 2;
                            y = Layout.PlotArea.Y + +2;
                            break;
                    }
                else switch (l.Position)
                    {
                        case LegendPositionEnum.BottomCenter:
                            x = (Layout.Width / 2) - (totalWidth / 2);
                            y = Layout.Height - totalHeight - 2;
                            break;
                        case LegendPositionEnum.BottomLeft:
                        case LegendPositionEnum.LeftBottom:
                            if (IsLegendInsidePlotArea())
                                x = Layout.LeftMargin;
                            else
                                x = 0;
                            y = Layout.Height - totalHeight - 2;
                            break;
                        case LegendPositionEnum.BottomRight:
                        case LegendPositionEnum.RightBottom:
                            x = Layout.Width - totalWidth;
                            y = Layout.Height - totalHeight - 2;
                            break;
                        case LegendPositionEnum.LeftCenter:
                            x = 2;
                            y = (Layout.Height / 2) - (totalHeight / 2);
                            break;
                        case LegendPositionEnum.LeftTop:
                        case LegendPositionEnum.TopLeft:
                            x = 2;
                            y = Layout.TopMargin + 2;
                            break;
                        case LegendPositionEnum.RightCenter:
                            x = Layout.Width - totalWidth - 2;
                            y = (Layout.Height / 2) - (totalHeight / 2);
                            break;
                        case LegendPositionEnum.TopCenter:
                            x = (Layout.Width / 2) - (totalWidth / 2);
                            y = Layout.TopMargin + 2;
                            break;
                        case LegendPositionEnum.TopRight:
                        case LegendPositionEnum.RightTop:
                        default:
                            x = Layout.Width - totalWidth - 2;
                            y = Layout.TopMargin + 2;
                            break;
                    }

                // A legend given its place in the chart is centred on it, whatever its Position.
                // The place is one row's: further rows are added away from the edge of the chart
                // the legend is at, and the legend is kept inside the chart where it fits.
                if (l.Bounds is { } area)
                {
                    int rowHeight = totalHeight - (h * (legendRows - 1));
                    x = (int)Math.Round((area[0] + area[2]) / 2 * Layout.Width - totalWidth / 2.0);
                    y = (int)Math.Round((area[1] + area[3]) / 2 * Layout.Height - rowHeight / 2.0);
                    switch (l.Position)
                    {
                        case LegendPositionEnum.BottomLeft:
                        case LegendPositionEnum.BottomCenter:
                        case LegendPositionEnum.BottomRight:
                            y -= totalHeight - rowHeight;
                            break;
                        case LegendPositionEnum.TopLeft:
                        case LegendPositionEnum.TopCenter:
                        case LegendPositionEnum.TopRight:
                            break;
                        default:
                            y -= (totalHeight - rowHeight) / 2;
                            break;
                    }
                    x = Math.Max(1, Math.Min(x, Layout.Width - totalWidth - 1));
                    y = Math.Max(1, Math.Min(y, Layout.Height - totalHeight - 1));
                }

                // We now know enough to calc the bounding rectangle of the legend
                rRect = crystal
                    ? new System.Drawing.Rectangle(x, y, totalWidth, totalHeight)
                    : new System.Drawing.Rectangle(x - 1, y - 1, totalWidth + 2, totalHeight + 2);
                if (s != null)
                {
                    await s.DrawBackground(rpt, g, null, rRect).ConfigureAwait(false);  // draw (or not draw) background 
                    await s.DrawBorder(rpt, g, null, rRect).ConfigureAwait(false);      // draw (or not draw) border depending on style
                }

                x += padLeft;
                y += padTop;
                int saveX = x;
                int rowDrawn = 0;       // entries drawn in the current row of a Row legend
                ChartMarkerEnum cm = this.ChartDefn.Type == ChartTypeEnum.Bubble ? ChartMarkerEnum.Bubble : ChartMarkerEnum.None;
                for (int iCol = 1; iCol <= LegendEntries; iCol++)
                {
                    string c = await LegendLabel(rpt, iCol).ConfigureAwait(false);
                    if (c != "") //14052008WRP Cater for empty strings in the legend
                    {
                        System.Drawing.Rectangle rect;
                        // 20022008 AJM GJL - Draw correct legend icon (Column\Line)
                        Type t = null;
                        t = LegendBrush(rpt, iCol).GetType();
                        /* The following 2 lines have been added to draw the correct legend for column chart with line plot types
                         * 06122007AJM */
                        cm = ChartMarkerEnum.None;
                        bool isLine = GetPlotType(rpt, iCol, 1).ToUpper() == "LINE";

                        if ((bMarker || isLine) || (this.ChartDefn.Type == ChartTypeEnum.Scatter && t == typeof(Drawing2D.HatchBrush)))
                            cm = SeriesMarker[(iCol - 1) % SeriesCount];
                        if (isLine && this.ChartDefn.Type == ChartTypeEnum.Scatter)
                        {
                            cm = ChartMarkerEnum.Line;
                        }

                        bool NoMarker = getNoMarkerVal(rpt, iCol, 1);
                        if (NoMarker) { cm = ChartMarkerEnum.Line; }

                        String LineSize = getLineSize(rpt, iCol, 1);
                        int intLineSize = 2;
                        switch (LineSize)
                        {
                            case "Small":
                                intLineSize = 1;
                                break;
                            case "Regular":
                                intLineSize = 2;
                                break;
                            case "Large":
                                intLineSize = 3;
                                break;
                            case "Extra Large":
                                intLineSize = 4;
                                break;
                            case "Super Size":
                                intLineSize = 5;
                                break;
                        }


                        if (crystal)
                        {
                            Draw2.Brush seriesBrush = await LegendBrush(rpt, iCol).ConfigureAwait(false);
                            if (seriesBrush is Drawing2D.HatchBrush hatch)
                                seriesBrush = new Draw2.SolidBrush(hatch.ForegroundColor);
                            DrawCrystalLegendEntry(g, crystalRow, saveX + ((rowDrawn % rowEntries) * crystalRow.Cell),
                                y + (crystalRow.RowPitch * (rowDrawn / rowEntries)), c, drawFont, drawBrush, drawFormat,
                                seriesBrush, bMarker || isLine, NoMarker ? ChartMarkerEnum.Line : SeriesMarker[(iCol - 1) % SeriesCount]);
                            rowDrawn++;
                            continue;
                        }

                        Draw2.SolidBrush b;
                        switch (l.Layout)
                        {
                            case LegendLayoutEnum.Row:
                                rect = new System.Drawing.Rectangle(x + boxSize + (boxSize / 2), y, totalItemWidth - boxSize - (boxSize / 2), h);
                                if (c != "") //14052008WRP to cater for empty strings in the legend
                                {
                                    g.DrawString(c, drawFont, drawBrush, rect, drawFormat);

                                    if ((cm != ChartMarkerEnum.None || this.ChartDefn.Type == ChartTypeEnum.Scatter) && (t == typeof(Drawing2D.HatchBrush))) //GJL 110208 - Don't draw pattern for lines or Bubbles
                                    {
                                        Drawing2D.HatchBrush hb = (Drawing2D.HatchBrush)await LegendBrush(rpt, iCol).ConfigureAwait(false);
                                        b = new Draw2.SolidBrush(hb.ForegroundColor);

                                        DrawLegendBox(g, b,
                                        cm, x, y + 1, boxSize, intLineSize);
                                    }
                                    else
                                    {
                                        DrawLegendBox(g, await LegendBrush(rpt, iCol).ConfigureAwait(false),
                                            cm, x, y + 1, boxSize, intLineSize);
                                    }


                                    if (rowEntries == int.MaxValue)
                                        x += (sizes[iCol - 1].Width + (boxSize * 2));
                                    else if (++rowDrawn < rowEntries)
                                        x += totalItemWidth;
                                    else
                                    {
                                        rowDrawn = 0;
                                        x = saveX;
                                        y += h;
                                    }
                                }
                                break;
                            case LegendLayoutEnum.Table:
                                rect = new System.Drawing.Rectangle(x + boxSize + (boxSize / 2), y, maxTextWidth, h);
                                g.DrawString(c, drawFont, drawBrush, rect, drawFormat);

                                if (cm != ChartMarkerEnum.None && (t == typeof(Drawing2D.HatchBrush))) //GJL 110208 - Don't draw pattern for lines
                                {
                                    Drawing2D.HatchBrush hb = (Drawing2D.HatchBrush)await LegendBrush(rpt, iCol).ConfigureAwait(false);
                                    b = new Draw2.SolidBrush(hb.ForegroundColor);

                                    DrawLegendBox(g, /*GetSeriesBrushesExcel(iCol - 1)*/ b,
                                    cm, x, y + 1, boxSize, intLineSize);
                                }
                                else
                                { DrawLegendBox(g, await LegendBrush(rpt, iCol).ConfigureAwait(false), cm, x + 1, y, boxSize, intLineSize); }


                                if (iCol % 2 == 0)
                                {
                                    y += h;
                                    x = saveX;
                                }
                                else
                                {
                                    x = saveX + ((rRect.Width - padLeft - padRight) / 2);
                                }
                                break;
                            case LegendLayoutEnum.Column:
                            default:
                                rect = new System.Drawing.Rectangle(x + boxSize + (boxSize / 2), y, maxTextWidth, h);
                                g.DrawString(c, drawFont, drawBrush, rect, drawFormat);


                                if (cm != ChartMarkerEnum.None && (t == typeof(Drawing2D.HatchBrush)))       //GJL 110208 - Don't draw pattern for lines                          
                                {
                                    Drawing2D.HatchBrush hb = (Drawing2D.HatchBrush)await LegendBrush(rpt, iCol).ConfigureAwait(false);
                                    b = new Draw2.SolidBrush(hb.ForegroundColor);

                                    DrawLegendBox(g, /*GetSeriesBrushesExcel(iCol - 1)*/ b,
                                    cm, x, y + 1, boxSize, intLineSize);
                                }
                                else
                                {
                                    DrawLegendBox(g, await LegendBrush(rpt, iCol).ConfigureAwait(false),
                                        cm, x + 1, y, boxSize, intLineSize);
                                }

                                y += h;
                                break;
                        }
                    }
                }
            }
            finally
            {
                if (drawFont != null)
                    drawFont.Dispose();
                if (drawBrush != null)
                    drawBrush.Dispose();
                if (drawFormat != null)
                    drawFormat.Dispose();
            }
            if (s != null && l.Bounds == null)
                rRect = await s.PaddingAdjust(rpt, null, rRect, true).ConfigureAwait(false);
            return rRect;

        }

        /// <summary>
        /// How many entries each row of a Row legend holds: all of them while the row fits the
        /// room it has, otherwise as many cells of the widest entry's width as fit, at least one.
        /// </summary>
        internal static int LegendRowEntries(int rowWidth, int cellWidth, int entries, int available)
        {
            if (rowWidth <= available || entries < 2 || cellWidth <= 0)
                return entries;
            return Math.Max(1, Math.Min(entries - 1, available / cellWidth));
        }

        // One entry of a row with Crystal's metrics, its cell's top left corner at x, y: the
        // series' line with its marker on it (or its colour as a square, for a series that is
        // not a line) centred on the middle of the row, then the label, its middle a part below.
        void DrawCrystalLegendEntry(Draw2.Graphics g, CrystalLegendRow row, int x, int y, string label, Draw2.Font font,
            Draw2.Brush textBrush, Draw2.StringFormat format, Draw2.Brush seriesBrush, bool line, ChartMarkerEnum marker)
        {
            int middle = y + row.RowPitch;
            int square = row.Marker;
            int squareX = x + row.Inset + ((row.Line - square) / 2);
            int squareY = middle - (square / 2);
            using (Draw2.Pen p = new Draw2.Pen(seriesBrush, row.LineWidth))
            {
                if (!line)
                    g.FillRectangle(seriesBrush, squareX, squareY, square, square);
                else
                {
                    g.DrawLine(p, new System.Drawing.Point(x + row.Inset, middle), new System.Drawing.Point(x + row.Inset + row.Line, middle));
                    if (marker < ChartMarkerEnum.Count)
                        DrawLegendMarker(g, seriesBrush, p, marker, squareX, squareY, square);
                }
            }
            g.DrawString(label, font, textBrush,
                new System.Drawing.Rectangle(x + row.TextOffset, middle - row.RowPitch + row.LineWidth, row.Cell - row.TextOffset + row.Trailing, row.RowPitch * 2), format);
        }

        void DrawLegendBox(Draw2.Graphics g, Draw2.Brush b, ChartMarkerEnum marker, int x, int y, int boxSize)
        {
            DrawLegendBox(g, b, marker, x, y, boxSize, 2);
        }

        void DrawLegendBox(Draw2.Graphics g, Draw2.Brush b, ChartMarkerEnum marker, int x, int y, int boxSize, int intLineSize)
        {
            Draw2.Pen p = null;
            int mSize = boxSize / 2;        // Marker size is 1/2 of box size	
            try
            {
                if (marker < ChartMarkerEnum.Count)
                {
                    p = new Draw2.Pen(b, intLineSize);
                    if (this.ChartDefn.Type != ChartTypeEnum.Scatter)
                    {
                        g.DrawLine(p, new System.Drawing.Point(x, y + ((boxSize + 1) / 2)), new System.Drawing.Point(x + boxSize, y + ((boxSize + 1) / 2)));
                    }
                    x = x + ((boxSize - mSize) / 2);
                    y = y + ((boxSize - mSize) / 2);
                    if (mSize % 2 == 0)
                        mSize++;
                }

                if (marker == ChartMarkerEnum.None)
                {
                    g.FillRectangle(b, x, y, boxSize, boxSize);
                }
                else if (marker == ChartMarkerEnum.Bubble)
                {
                    g.FillEllipse(b, x, y, boxSize, boxSize);
                }
                else if (marker == ChartMarkerEnum.Line)
                {
                    // this is only to draw lines for line plot types on scatter charts
                    p = new Draw2.Pen(b, intLineSize);
                    g.DrawLine(p, new System.Drawing.Point(x, y + ((boxSize + 1) / 2)), new System.Drawing.Point(x + boxSize, y + ((boxSize + 1) / 2)));
                }
                else
                {
                    DrawLegendMarker(g, b, p, marker, x, y, mSize);
                }
            }
            finally
            {
                if (p != null)
                    p.Dispose();
            }
        }

        internal void DrawLegendMarker(Draw2.Graphics g, Draw2.Brush b, Draw2.Pen p, ChartMarkerEnum marker, int x, int y, int mSize)
        {
            System.Drawing.PointF[] points;
            switch (marker)
            {
                case ChartMarkerEnum.Bubble:
                case ChartMarkerEnum.Circle:
                    g.FillEllipse(b, x, y, mSize, mSize);
                    break;
                case ChartMarkerEnum.Square:
                    g.FillRectangle(b, x, y, mSize, mSize);
                    break;
                case ChartMarkerEnum.Plus:
                    // 20022008 AJM GJL - Changed to line - plus is hard to see
                    p = new Draw2.Pen(p.Brush, 2);
                    g.DrawLine(p, new System.Drawing.Point(x + ((mSize + 1) / 2), y), new System.Drawing.Point(x + ((mSize + 1) / 2), y + mSize));
                    //g.DrawLine(p, new Point(x + (mSize + 1)/2, y + (mSize+1)/2), new Point(x + mSize, y + (mSize+1)/2));
                    break;
                case ChartMarkerEnum.Diamond:
                    points = new System.Drawing.PointF[5];
                    points[0] = points[4] = new System.Drawing.Point(x + ((mSize + 1) / 2), y);    // starting and ending point
                    points[1] = new System.Drawing.PointF(x, y + ((mSize + 1) / 2));
                    points[2] = new System.Drawing.PointF(x + ((mSize + 1) / 2), y + mSize);
                    points[3] = new System.Drawing.PointF(x + mSize, y + ((mSize + 1) / 2));
                    g.FillPolygon(b, points);
                    break;
                case ChartMarkerEnum.Triangle:
                    points = new System.Drawing.PointF[4];
                    points[0] = points[3] = new System.Drawing.PointF(x + ((mSize + 1) / 2), y);   // starting and ending point
                    points[1] = new System.Drawing.PointF(x, y + mSize);
                    points[2] = new System.Drawing.PointF(x + mSize, y + mSize);
                    g.FillPolygon(b, points);
                    break;
                case ChartMarkerEnum.X:
                    p = new Draw2.Pen(p.Brush, 2);// 20022008 AJM GJL
                    g.DrawLine(p, new System.Drawing.Point(x, y), new System.Drawing.Point(x + mSize, y + mSize));
                    g.DrawLine(p, new System.Drawing.Point(x, y + mSize), new System.Drawing.Point(x + mSize, y));// 20022008 AJM GJL
                    break;
            }
            return;
        }

        // Measures the Legend and then returns the rectangle it drew in
        protected async Task<(System.Drawing.Size[] sizes, int maxWidth, int maxHeight)> DrawLegendMeasure(Report rpt, Draw2.Graphics g, Draw2.Font f, Draw2.StringFormat sf, System.Drawing.SizeF maxSize)
        {
            System.Drawing.Size[] sizes = new System.Drawing.Size[LegendEntries];
            int maxHeight = 0;
            int maxWidth = maxHeight = 0;

            for (int iCol = 1; iCol <= LegendEntries; iCol++)
            {
                string c = await LegendLabel(rpt, iCol).ConfigureAwait(false);
                if (c != "")  //14052008WRP cater for empty strings in legend names
                {
                    System.Drawing.SizeF ms = g.MeasureString(c, f, maxSize, sf);
                    sizes[iCol - 1] = new System.Drawing.Size((int)Math.Ceiling(ms.Width),
                                             (int)Math.Ceiling(ms.Height));
                    if (sizes[iCol - 1].Width > maxWidth)
                        maxWidth = sizes[iCol - 1].Width;
                    if (sizes[iCol - 1].Height > maxHeight)
                        maxHeight = sizes[iCol - 1].Height;
                }

            }
            return (sizes, maxWidth, maxHeight);
        }

        protected async Task DrawPlotAreaStyle(Report rpt, Draw2.Graphics g, System.Drawing.Rectangle crect)
        {
            if (_ChartDefn.PlotArea == null || _ChartDefn.PlotArea.Style == null)
                return;
            System.Drawing.Rectangle rect = Layout.PlotArea;
            Style s = _ChartDefn.PlotArea.Style;

            Row r = FirstChartRow(rpt);

            if (rect.IntersectsWith(crect))
            {
                // This occurs when the legend is drawn inside the plot area
                //    we don't want to draw in the legend
                Draw2.Region rg = null;
                try
                {
                    //				rg = new Region(rect);	// TODO: this doesn't work; nothing draws
                    //				rg.Complement(crect);
                    //				Region saver = g.Clip;
                    //				g.Clip = rg;
                    await s.DrawBackground(rpt, g, r, rect).ConfigureAwait(false);
                    //				g.Clip = saver;
                }
                finally
                {
                    if (rg != null)
                        rg.Dispose();
                }
            }
            else
                await s.DrawBackground(rpt, g, r, rect).ConfigureAwait(false);

            return;
        }

        protected async Task DrawTitle(Report rpt, Draw2.Graphics g, Title t, System.Drawing.Rectangle rect)
        {
            if (t == null)
                return;

            if (t.Caption == null)
                return;

            Row r = FirstChartRow(rpt);
            object title = await t.Caption.Evaluate(rpt, r).ConfigureAwait(false);
            if (t.Bounds is { } place)
            {
                // Centred on its place, and no smaller than its text.
                System.Drawing.Size size = await DrawTitleMeasure(rpt, g, t).ConfigureAwait(false);
                int x = (int)Math.Round((place[0] + place[2]) / 2 * Layout.Width), y = (int)Math.Round((place[1] + place[3]) / 2 * Layout.Height);
                rect = new System.Drawing.Rectangle(x - (size.Width / 2), y - (size.Height / 2), size.Width, size.Height);
            }
            if (t.Style != null)
            {
                await t.Style.DrawString(rpt, g, title, t.Caption.GetTypeCode(), r, rect).ConfigureAwait(false);
                await t.Style.DrawBorder(rpt, g, r, rect).ConfigureAwait(false);
            }
            else
                Style.DrawStringDefaults(g, title, rect);

            return;
        }

        protected async Task<System.Drawing.Size> DrawTitleMeasure(Report rpt, Draw2.Graphics g, Title t)
        {
            System.Drawing.Size size = System.Drawing.Size.Empty;

            if (t == null || t.Caption == null)
                return size;

            Row r = FirstChartRow(rpt);
            object title = await t.Caption.Evaluate(rpt, r).ConfigureAwait(false);
            if (t.Style != null)
                size = await t.Style.MeasureString(rpt, g, title, t.Caption.GetTypeCode(), r, int.MaxValue).ConfigureAwait(false);
            else
                size = await Style.MeasureStringDefaults(rpt, g, title, t.Caption.GetTypeCode(), r, int.MaxValue).ConfigureAwait(false);

            return size;
        }

        //15052008WRP - Draw category month labels
        protected async Task DrawCategoryLabel(Report rpt, Draw2.Graphics g, string t, Style a, System.Drawing.Rectangle rect)
        {

            if (t == null)
                return;

            Row r = FirstChartRow(rpt);

            if (a != null)
            {
                await a.DrawString(rpt, g, t, t.GetTypeCode(), r, rect).ConfigureAwait(false);
                await a.DrawBorder(rpt, g, r, rect).ConfigureAwait(false);
            }
            else
                Style.DrawStringDefaults(g, t, rect);
            return;
        }

        //15052008WRP - Measure category title size
        protected async Task<System.Drawing.Size> DrawCategoryTitleMeasure(Report rpt, Draw2.Graphics g, string t, Style a)
        {
            System.Drawing.Size size = System.Drawing.Size.Empty;
            Row r = FirstChartRow(rpt);

            if (t == null || t == "")
                return size;

            if (a != null)
                size = await a.MeasureString(rpt, g, t, t.GetTypeCode(), r, int.MaxValue).ConfigureAwait(false);
            else
                size = await Style.MeasureStringDefaults(rpt, g, t, t.GetTypeCode(), r, int.MaxValue).ConfigureAwait(false);

            return size;

        }

        /// <summary>The value of a category: that of its innermost level.</summary>
        protected Task<(object value, TypeCode tc)> GetCategoryValue(Report rpt, int row)
        {
            return GetCategoryValue(rpt, row + SeriesHeaderRowCount - 1, CategoryLevelCount - 1);
        }

        /// <summary>The value of the category header at a level (0 the outermost) of a grid row.</summary>
        protected async Task<(object value, TypeCode tc)> GetCategoryValue(Report rpt, int row, int level)
        {
            MatrixCellEntry mce = _Grid[row, level];
            TypeCode tc;
            if (mce == null)
            {
                tc = TypeCode.String;
                return ("", tc);                  // Not sure what this really means TODO:
            }

            Row lrow;
            this._ChartDefn.ChartMatrix.SetMyData(rpt, mce.Data);       // Must set this for evaluation
            if (mce.Data.Data.Count > 0)
                lrow = mce.Data.Data[0];
            else
                lrow = null;
            ChartExpression ce = (ChartExpression)(mce.DisplayItem);

            object v = await ce.Value.Evaluate(rpt, lrow).ConfigureAwait(false);
            tc = ce.Value.GetTypeCode();
            return (v, tc);
        }

        /// <summary>
        /// What a category prints as on its axis: the grouping's Label when it has one, as RDL
        /// defines it ("a label for the category"), otherwise its value. A category grouped on
        /// a date but labelled with its month printed the whole date-time under every column,
        /// while the legend, which reads the series' Label the same way, showed the month.
        /// With several category groupings it is the whole path, outermost level first: the
        /// innermost label alone ("2026") is the same in every outer group.
        /// </summary>
        protected async Task<(object value, TypeCode tc)> GetCategoryLabel(Report rpt, int row)
        {
            int gridRow = row + SeriesHeaderRowCount - 1;
            int levels = CategoryLevelCount;
            if (levels == 1)
                return await GetCategoryLabel(rpt, gridRow, 0).ConfigureAwait(false);

            // The axis formats the text it draws, and a path is text: its Format goes on each level.
            Style axisStyle = _ChartDefn.CategoryAxis?.Axis?.Style;
            var path = new string[levels];
            for (int level = 0; level < levels; level++)
            {
                // An outer level's header is only on the first row of its group
                int headerRow = gridRow;
                while (headerRow > SeriesHeaderRowCount && _Grid[headerRow, level] == null)
                    headerRow--;
                (object v, TypeCode tc) = await GetCategoryLabel(rpt, headerRow, level).ConfigureAwait(false);
                path[level] = await Style.GetFormatedString(rpt, axisStyle, null, v, tc).ConfigureAwait(false);
            }
            return (string.Join(LevelSeparator, path), TypeCode.String);
        }

        // Between the levels of a category or series; the tooltips of TreeMap and Sunburst read the same.
        const string LevelSeparator = " / ";

        /// <summary>What the category header at a level (0 the outermost) of a grid row prints as.</summary>
        protected async Task<(object value, TypeCode tc)> GetCategoryLabel(Report rpt, int row, int level)
        {
            MatrixCellEntry mce = _Grid[row, level];
            if (mce == null || ((ChartExpression)mce.DisplayItem).ChartLabel == null)
                return await GetCategoryValue(rpt, row, level).ConfigureAwait(false);

            this._ChartDefn.ChartMatrix.SetMyData(rpt, mce.Data);       // Must set this for evaluation
            Row lrow = mce.Data.Data.Count > 0 ? mce.Data.Data[0] : null;
            ChartExpression ce = (ChartExpression)mce.DisplayItem;
            return (await ce.ChartLabel.EvaluateString(rpt, lrow).ConfigureAwait(false), TypeCode.String);
        }

        /// <summary>
        /// The category levels of the chart: the grid has a header column per CategoryGrouping,
        /// outermost first, and the data columns start after them.
        /// </summary>
        protected internal int CategoryLevelCount
        {
            get { return Math.Max(1, _ChartDefn.ChartMatrix.RowGroupings.Items.Count); }
        }

        /// <summary>The series header rows at the top of the grid: one per SeriesGrouping.</summary>
        protected internal int SeriesHeaderRowCount
        {
            get { return Math.Max(1, _ChartDefn.ChartMatrix.ColumnGroupings.Items.Count); }
        }

        /// <summary>
        /// The full category path (outermost level first) and value of every data point, for the
        /// hierarchical charts. With <paramref name="seriesAsInnermostLevel"/> each series is a
        /// level inside the innermost category; otherwise the series at a category add up.
        /// </summary>
        protected internal async Task<List<ChartHierarchyPoint>> GetHierarchyPointsAsync(Report rpt, bool seriesAsInnermostLevel = false)
        {
            int headerRows = SeriesHeaderRowCount;
            Func<int, Task<string?>>? seriesLabel = null;
            if (seriesAsInnermostLevel)
                seriesLabel = col => GetSeriesLabelText(rpt, headerRows - 1, col);

            return await ChartHierarchy.ReadGrid(_Grid, headerRows, CategoryLevelCount,
                async (row, level) => LabelText((await GetCategoryLabel(rpt, row, level).ConfigureAwait(false)).value),
                (row, col) => GetDataValue(rpt, row, col),
                seriesLabel).ConfigureAwait(false);
        }

        /// <summary>
        /// The value tree of a TreeMap or Sunburst. Zero and negative values are left out, as SSRS
        /// does, and that is logged once for the chart.
        /// </summary>
        protected internal async Task<ChartHierarchy> GetHierarchyAsync(Report rpt, bool seriesAsInnermostLevel = false)
        {
            ChartHierarchy h = ChartHierarchy.Build(await GetHierarchyPointsAsync(rpt, seriesAsInnermostLevel).ConfigureAwait(false));
            if (h.AnyLeftOut)
                rpt.rl.LogError(4, string.Format("Chart '{0}' leaves out {1} zero or negative value(s): a {2} chart cannot show them.",
                    _ChartDefn.Name?.Nm, h.LeftOutCount, _ChartDefn.Type));
            return h;
        }

        private async Task<string?> GetSeriesLabelText(Report rpt, int row, int col)
        {
            MatrixCellEntry mce = _Grid[row, col];
            if (mce == null)
                return string.Empty;
            this._ChartDefn.ChartMatrix.SetMyData(rpt, mce.Data);       // Must set this for evaluation
            Row? lrow = mce.Data.Data.Count > 0 ? mce.Data.Data[0] : null;
            ChartExpression ce = (ChartExpression)mce.DisplayItem;
            return ce.ChartLabel == null ?
                await ce.Value.EvaluateString(rpt, lrow).ConfigureAwait(false) :
                await ce.ChartLabel.EvaluateString(rpt, lrow).ConfigureAwait(false);
        }

        private static string LabelText(object? v)
        {
            return Convert.ToString(v, System.Globalization.CultureInfo.CurrentCulture) ?? string.Empty;
        }

        /// <summary>
        /// Draws what every chart without axes draws around its plot: the background, the title,
        /// the legend (only when the chart has series groupings) and the plot area's style, and
        /// leaves Layout.PlotArea as the space for the plot. Pie draws the same, plus a category axis.
        /// </summary>
        protected async Task DrawFrameWithoutAxes(Report rpt, Draw2.Graphics g)
        {
            g.InterpolationMode = Draw2.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = Draw2.Drawing2D.SmoothingMode.HighQuality;
            g.PixelOffsetMode = Draw2.Drawing2D.PixelOffsetMode.None;
            g.CompositingQuality = Draw2.Drawing2D.CompositingQuality.HighQuality;

            // Adjust the top margin to depend on the title height
            System.Drawing.Size titleSize = await DrawTitleMeasure(rpt, g, ChartDefn.Title).ConfigureAwait(false);
            Layout.TopMargin = titleSize.Height;

            await DrawChartStyle(rpt, g).ConfigureAwait(false);
            await DrawTitle(rpt, g, ChartDefn.Title, new System.Drawing.Rectangle(0, 0, Layout.Width, Layout.TopMargin)).ConfigureAwait(false);

            System.Drawing.Rectangle lRect = await DrawLegend(rpt, g, false, true).ConfigureAwait(false);
            AdjustMargins(lRect, rpt, g);     // Adjust margins based on legend.
            await DrawPlotAreaStyle(rpt, g, lRect).ConfigureAwait(false);
        }

        /// <summary>
        /// Fills and outlines one slice of a pie. A slice that is the whole pie is drawn as a
        /// circle: an arc swept a full turn ends where it starts, and was drawn as a single line
        /// from the centre. Shared by Pie, Doughnut and Sunburst.
        /// </summary>
        protected static void DrawPieSlice(Draw2.Graphics g, Draw2.Brush brush, System.Drawing.Rectangle rect, float startAngle, float sweepAngle)
        {
            if (sweepAngle >= 360)
            {
                g.FillEllipse(brush, rect);
                g.DrawEllipse(Draw2.Pens.Black, rect);
                return;
            }

            g.FillPie(brush, rect, startAngle, sweepAngle);
            g.DrawPie(Draw2.Pens.Black, rect, startAngle, sweepAngle);
        }

        protected async Task<double> GetDataValue(Report rpt, int row, int col)
        {
            return await GetDataValue(rpt, row, col, 0).ConfigureAwait(false);
        }

        /// <summary>
        /// Whether the series has any rows in the category. A series grouping gives every
        /// series a cell in every category, and a series that has nothing there has no value
        /// to chart: its cell holds no rows.
        /// </summary>
        protected bool HasDataPoint(int row, int col)
        {
            MatrixCellEntry mce = _DataDefn[row, col];
            return mce != null && mce.Data != null && mce.Data.Data != null && mce.Data.Data.Count > 0;
        }

        /* Added this function to return the plot type
		 * 05122007AJM */
        protected string GetPlotType(Report rpt, int row, int col)
        {
            try
            {
                if (this is ChartColumn || this is ChartBubble)
                {
                    return ((ChartExpression)_DataDefn[col, row].DisplayItem).PlotType.Source;
                }
            }
            catch //(Exception e)
            {
                //ignore 
            }
            return "Auto";
        }
        // 20022008 AJM GJL
        // "LastRight" is this engine's own: a series grouping has one ChartSeries for all the series
        // it makes, and reads the last of them on the right axis and the others on the left.
        protected string GetYAxis(Report rpt, int row, int col)
        {
            try
            {
                if (this is ChartColumn)
                {
                    string axis = ((ChartExpression)_DataDefn[col, row].DisplayItem).YAxis.Source;
                    if (string.Equals(axis, "LastRight", StringComparison.OrdinalIgnoreCase))
                        return SeriesCount > 1 && row == SeriesCount ? "Right" : "Left";
                    return axis;
                }
            }
            catch //(Exception e)
            {
                //ignore 
            }
            return "Left";
        }

        protected bool getNoMarkerVal(Report rpt, int row, int col)
        {
            try
            {
                return Boolean.Parse(((ChartExpression)_DataDefn[col, row].DisplayItem).NoMarker.Source);

            }
            catch
            {
            }
            return false;
        }


        protected String getLineSize(Report rpt, int row, int col)
        {
            try
            {
                return ((ChartExpression)_DataDefn[col, row].DisplayItem).LineSize.Source;

            }
            catch
            {
            }
            return "Regular";
        }

        protected String getColour(Report rpt, int row, int col)
        {
            try
            {
                return ((ChartExpression)_DataDefn[row, col].DisplayItem).Colour.Source;
            }
            catch
            {
            }
            return "";
        }
        protected async Task<double> GetDataValue(Report rpt, int row, int col, int xyb)
        {
            MatrixCellEntry mce = _DataDefn[row, col];
            if (mce == null)
                return 0;					// Not sure what this really means TODO:
            if (mce.Value != double.MinValue && xyb == 0)
                return mce.Value;

            // Calculate this value; usually a fairly expensive operation
            //   due to the common use of aggregate values.  We need to
            //   go thru the data more than once if we have to auto scale.
            Row lrow;
            this._ChartDefn.ChartMatrix.SetMyData(rpt, mce.Data);		// Must set this for evaluation
            if (mce.Data.Data.Count > 0)
                lrow = mce.Data.Data[0];
            else
                lrow = null;
            ChartExpression ce = (ChartExpression)(mce.DisplayItem);

            double v = double.MinValue;
            if (xyb == 0)
            {
                v = await ce.Value.EvaluateDouble(rpt, lrow).ConfigureAwait(false);
                mce.Value = v;					// cache so we don't need to calculate again
            }
            else if (xyb == 1)
                v = await ce.Value2.EvaluateDouble(rpt, lrow).ConfigureAwait(false);
            else if (xyb == 2)
                v = await ce.Value3.EvaluateDouble(rpt, lrow).ConfigureAwait(false);

            return v;
        }
        protected async Task<string> GetDataValueString(Report rpt, int row, int col)
        {
            MatrixCellEntry mce = _DataDefn[row, col];
            if (mce == null)
                return null;					// Not sure what this really means TODO:

            // Calculate this value; usually a fairly expensive operation
            //   due to the common use of aggregate values.  We need to
            //   go thru the data more than once if we have to auto scale.
            Row lrow;
            this._ChartDefn.ChartMatrix.SetMyData(rpt, mce.Data);		// Must set this for evaluation
            if (mce.Data.Data.Count > 0)
                lrow = mce.Data.Data[0];
            else
                lrow = null;
            ChartExpression ce = (ChartExpression)(mce.DisplayItem);

            string v = await ce.Value.EvaluateString(rpt, lrow).ConfigureAwait(false);
            return v;
        }

        protected async Task<Draw2.Brush> GetSeriesBrush(Report rpt, int row, int col)
        {
            // this will be the default brush
            Draw2.Brush br = ChartDefn.ColorByCategory
                ? await GetPaletteBrush(rpt, _row, ChartDefn.OwnerReport, row - 1).ConfigureAwait(false)
                : (await SeriesBrush(rpt, _row, ChartDefn.OwnerReport).ConfigureAwait(false))[col - 1];

            //  obtain the rows we're acting upon
            MatrixCellEntry mce = _DataDefn[row, col];
            if (mce == null)
                return br;

            ChartExpression ce = (ChartExpression)(mce.DisplayItem);
            if (ce.DP == null || ce.DP.Style == null || ce.DP.Style.BackgroundColor == null)
                return br;

            this._ChartDefn.ChartMatrix.SetMyData(rpt, mce.Data);		// Must set this for evaluation
            Row lrow = (mce.Data.Data.Count > 0) ? mce.Data.Data[0] : null;

            Style s = ce.DP.Style;
            string sc = await s.BackgroundColor.EvaluateString(rpt, lrow).ConfigureAwait(false);

            System.Drawing.Color rc = XmlUtil.ColorFromHtml(sc, System.Drawing.Color.Empty, rpt);
            if (rc != System.Drawing.Color.Empty)
                br = new Draw2.SolidBrush(rc);

            return br;
        }

        protected async Task DrawDataPoint(Report rpt, Draw2.Graphics g, System.Drawing.Point p, int row, int col)
        {
            await DrawDataPoint(rpt, g, p, System.Drawing.Rectangle.Empty, row, col).ConfigureAwait(false);
        }

        protected async Task DrawDataPoint(Report rpt, Draw2.Graphics g, System.Drawing.Rectangle rect, int row, int col)
        {
            await DrawDataPoint(rpt, g, System.Drawing.Point.Empty, rect, row, col).ConfigureAwait(false);
        }

        /// <summary>The Position a data point's DataLabel asks for; Auto when it has none.</summary>
        protected DataLabelPositionEnum DataLabelPositionAt(int row, int col) =>
            (_DataDefn[row, col]?.DisplayItem as ChartExpression)?.DP?.DataLabel?.Position ?? DataLabelPositionEnum.Auto;

        async Task DrawDataPoint(Report rpt, Draw2.Graphics g, System.Drawing.Point p, System.Drawing.Rectangle rect, int row, int col)
        {
            MatrixCellEntry mce = _DataDefn[row, col];
            if (mce == null)
                return;                 // Not sure what this really means TODO:

            ChartExpression ce = (ChartExpression)(mce.DisplayItem);
            DataPoint dp = ce.DP;

            if (dp.DataLabel == null || !dp.DataLabel.Visible)
                return;

            // Calculate the DataPoint value; usually a fairly expensive operation
            //   due to the common use of aggregate values.  
            Row lrow;
            this._ChartDefn.ChartMatrix.SetMyData(rpt, mce.Data);       // Must set this for evaluation
            if (mce.Data.Data.Count > 0)
                lrow = mce.Data.Data[0];
            else
                lrow = null;

            object v = null;
            TypeCode tc;
            if (dp.DataLabel.Value == null)
            {       // No DataLabel value specified so we use the actual value
                v = await ce.Value.EvaluateDouble(rpt, lrow).ConfigureAwait(false);
                tc = TypeCode.Double;
            }
            else
            {       // Evaluate the DataLable value for the display
                v = await dp.DataLabel.Value.Evaluate(rpt, lrow).ConfigureAwait(false);
                tc = dp.DataLabel.Value.GetTypeCode();
            }

            if (dp.DataLabel.Style == null)
            {
                if (rect == System.Drawing.Rectangle.Empty)
                {
                    System.Drawing.Size size = await Style.MeasureStringDefaults(rpt, g, v, tc, lrow, int.MaxValue).ConfigureAwait(false);
                    rect = new System.Drawing.Rectangle(p, size);
                }
                Style.DrawStringDefaults(g, v, rect);
            }
            else
            {
                if (rect == System.Drawing.Rectangle.Empty)
                {
                    System.Drawing.Size size = await dp.DataLabel.Style.MeasureString(rpt, g, v, tc, lrow, int.MaxValue).ConfigureAwait(false);
                    rect = new System.Drawing.Rectangle(p, size);
                }
                await dp.DataLabel.Style.DrawString(rpt, g, v, tc, lrow, rect).ConfigureAwait(false);
            }

            return;
        }

        /// <summary>
        /// What a series prints as in the legend: with several series groupings the whole path,
        /// outermost level first, as a category does on its axis.
        /// </summary>
        async Task<string> GetSeriesLabel(Report rpt, int iCol)
        {
            int headerRows = SeriesHeaderRowCount;
            if (headerRows == 1)
                return await GetSeriesValue(rpt, iCol).ConfigureAwait(false);

            int firstCol = CategoryLevelCount;
            var path = new string[headerRows];
            for (int row = 0; row < headerRows; row++)
            {
                // An outer level's header is only on the first column of its group
                int headerCol = iCol + firstCol - 1;
                while (headerCol > firstCol && _Grid[row, headerCol] == null)
                    headerCol--;
                path[row] = await GetSeriesLabelText(rpt, row, headerCol).ConfigureAwait(false);
            }
            return string.Join(LevelSeparator, path);
        }

        /// <summary>The label of a series' innermost level: its Label when it has one, otherwise its value.</summary>
        protected async Task<string> GetSeriesValue(Report rpt, int iCol)
        {
            MatrixCellEntry mce = _DataDefn[0, iCol];
            Row lrow;
            if (mce.Data.Data.Count > 0)
                lrow = mce.Data.Data[0];
            else
                lrow = null;
            ChartExpression ce = (ChartExpression)(mce.DisplayItem);

            string v = ce.ChartLabel == null ?
                await ce.Value.EvaluateString(rpt, lrow).ConfigureAwait(false) :
                await ce.ChartLabel.EvaluateString(rpt, lrow).ConfigureAwait(false);

            return v;
        }

        // 20022008 AJM GJL - Should the Second Y axis be shown?
        protected bool ShowRightYAxis(Report rpt)
        {
            for (int iRow = 1; iRow <= CategoryCount; iRow++)
            {
                for (int iCol = 1; iCol <= SeriesCount; iCol++)
                {
                    if (GetYAxis(rpt, iCol, 1).ToUpper() == "RIGHT")
                    {
                        return true;
                    }
                }
            }
            return false;
        }
        protected async Task<(double max, double min)> GetMaxMinDataValue(Report rpt, int xyb, int WhichYAxis)
        {
            if ((ChartSubTypeEnum)Enum.Parse(typeof(ChartSubTypeEnum), await _ChartDefn.Subtype.EvaluateString(rpt, _row).ConfigureAwait(false)) == ChartSubTypeEnum.Stacked)
            {
                var result = await GetMaxMinDataValueStacked(rpt).ConfigureAwait(false);
                return (result.max, result.min);
            }
            double min = double.MaxValue;
            double max = double.MinValue;

            double v = 0;// 20022008 AJM GJL
            for (int iRow = 1; iRow <= CategoryCount; iRow++)
            {
                for (int iCol = 1; iCol <= SeriesCount; iCol++)
                {
                    // 20022008 AJM GJL
                    if (WhichYAxis == 2)
                    {
                        if (GetYAxis(rpt, iCol, 1).ToUpper() == "RIGHT")
                        {
                            v = await GetDataValue(rpt, iRow, iCol, xyb).ConfigureAwait(false);
                            if (v < min)
                                min = v;
                            if (v > max)
                                max = v;

                        }
                    }
                    else
                    {
                        if (GetYAxis(rpt, iCol, 1).ToUpper() != "RIGHT")
                        {
                            v = await GetDataValue(rpt, iRow, iCol, xyb).ConfigureAwait(false);
                            if (v < min)
                                min = v;
                            if (v > max)
                                max = v;

                        }
                    }
                }
            }
            return (max, min);
        }

        async Task<(double max, double min)> GetMaxMinDataValueStacked(Report rpt)
        {
            double min = double.MaxValue;
            double max = double.MinValue;

            double v;
            for (int iRow = 1; iRow <= CategoryCount; iRow++)
            {
                v = 0;
                for (int iCol = 1; iCol <= SeriesCount; iCol++)
                {
                    v += await GetDataValue(rpt, iRow, iCol).ConfigureAwait(false);
                }
                if (v < min)
                    min = v;
                if (v > max)
                    max = v;
            }

            return (max, min);
        }

        protected async Task<Draw2.Brush[]> GetSeriesBrushes(Report rpt, Row row, ReportDefn defn)
        {
            Draw2.Brush[] b = new Draw2.Brush[SeriesCount];

            for (int i = 0; i < SeriesCount; i++)
                b[i] = await GetPaletteBrush(rpt, row, defn, i).ConfigureAwait(false);

            return b;
        }

        /// <summary>
        /// The chart palette's brush at a position: a series index, or (for the hierarchical charts) a
        /// top-level category index. A Custom palette's colour is the series' own, where it has one;
        /// otherwise the chart's CustomPaletteColors in turn, and without those the default palette.
        /// </summary>
        protected async Task<Draw2.Brush> GetPaletteBrush(Report rpt, Row row, ReportDefn defn, int i)
        {
            // TODO: In general all the palettes could use a good going over
            //   both in terms of the colors in the lists and their order
            switch (ChartPalette.GetStyle(await ChartDefn.Palette.EvaluateString(rpt, row).ConfigureAwait(false), defn.rl))
            {
                case ChartPaletteEnum.Default:
                    return GetSeriesBrushesExcel(i);
                case ChartPaletteEnum.EarthTones:
                    return GetSeriesBrushesEarthTones(i);
                case ChartPaletteEnum.Excel:
                    return GetSeriesBrushesExcel(i);
                case ChartPaletteEnum.GrayScale:
                    return GetSeriesBrushesGrayScale(i);
                case ChartPaletteEnum.Light:
                    return GetSeriesBrushesLight(i);
                case ChartPaletteEnum.Pastel:
                    return GetSeriesBrushesPastel(i);
                case ChartPaletteEnum.SemiTransparent:
                    return GetSeriesBrushesExcel(i); // TODO
                // 20022008 AJM GJL - New black & white printer friendly palette (NOT TO RDL SPEC BUT REQUIRED!)
                case ChartPaletteEnum.Patterned:
                    return GetSeriesBrushesPatterned(i);
                case ChartPaletteEnum.PatternedBlack:
                    return GetSeriesBrushesPatternedBlack(i);
                case ChartPaletteEnum.Custom:
                    string own = i < SeriesCount ? getColour(rpt, 1, i + 1) : "";
                    var colours = ChartDefn.CustomPaletteColors;
                    if (string.IsNullOrEmpty(own) && colours.Count > 0)
                        return new Draw2.SolidBrush(colours[i % colours.Count]);
                    if (i >= SeriesCount)
                        return GetSeriesBrushesExcel(i);
                    return new Draw2.SolidBrush(System.Drawing.Color.FromName(own));
                default:
                    return GetSeriesBrushesExcel(i);
            }
        }

        Draw2.Brush GetSeriesBrushesEarthTones(int i)
        {
            switch (i % 22)
            {
                case 0: return Draw2.Brushes.Maroon;
                case 1: return Draw2.Brushes.Brown;
                case 2: return Draw2.Brushes.Chocolate;
                case 3: return Draw2.Brushes.IndianRed;
                case 4: return Draw2.Brushes.Peru;
                case 5: return Draw2.Brushes.BurlyWood;
                case 6: return Draw2.Brushes.AntiqueWhite;
                case 7: return Draw2.Brushes.FloralWhite;
                case 8: return Draw2.Brushes.Ivory;
                case 9: return Draw2.Brushes.LightCoral;
                case 10: return Draw2.Brushes.DarkSalmon;
                case 11: return Draw2.Brushes.LightSalmon;
                case 12: return Draw2.Brushes.PeachPuff;
                case 13: return Draw2.Brushes.NavajoWhite;
                case 14: return Draw2.Brushes.Moccasin;
                case 15: return Draw2.Brushes.PapayaWhip;
                case 16: return Draw2.Brushes.Goldenrod;
                case 17: return Draw2.Brushes.DarkGoldenrod;
                case 18: return Draw2.Brushes.DarkKhaki;
                case 19: return Draw2.Brushes.Khaki;
                case 20: return Draw2.Brushes.Beige;
                case 21: return Draw2.Brushes.Cornsilk;
                default: return Draw2.Brushes.Brown;
            }
        }

        Draw2.Brush GetSeriesBrushesExcel(int i)
        {
            switch (i % 11)             // Just a guess at what these might actually be
            {
                //Gil's Excel 080208 - from excel 2007
                case 0: return Draw2.Brushes.Blue;
                case 1: return Draw2.Brushes.Red;
                case 2: return Draw2.Brushes.Green;
                case 3: return Draw2.Brushes.Purple;
                case 4: return Draw2.Brushes.DeepSkyBlue;
                case 5: return Draw2.Brushes.Orange;
                case 6: return Draw2.Brushes.Magenta;
                case 7: return Draw2.Brushes.Gold;
                case 8: return Draw2.Brushes.Lime;
                case 9: return Draw2.Brushes.Teal;
                case 10: return Draw2.Brushes.Pink;
                default: return Draw2.Brushes.Blue;
            }
        }
        // 20022008 AJM GJL
        Draw2.Brush GetSeriesBrushesPatterned(int i)
        {
            Drawing2D.HatchBrush PatternBrush;
            switch (i % 10)
            {
                case 0:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.LargeConfetti, System.Drawing.Color.Blue, System.Drawing.Color.White);
                    break;
                case 1:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.Cross, System.Drawing.Color.Red, System.Drawing.Color.White); // was weave... but I Especially didn't want to draw that in PDF - GJL
                    break;
                case 2:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.DarkDownwardDiagonal, System.Drawing.Color.Green, System.Drawing.Color.White);
                    break;
                case 3:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.OutlinedDiamond, System.Drawing.Color.Purple, System.Drawing.Color.White);
                    break;
                case 4:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.DarkHorizontal, System.Drawing.Color.DeepSkyBlue, System.Drawing.Color.White);
                    break;
                case 5:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.SmallConfetti, System.Drawing.Color.Orange, System.Drawing.Color.White);
                    break;
                case 6:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.HorizontalBrick, System.Drawing.Color.Magenta, System.Drawing.Color.White);
                    break;
                case 7:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.LargeCheckerBoard, System.Drawing.Color.Gold, System.Drawing.Color.White); // was wave... but I didn't want to draw that in PDF - GJL
                    break;
                case 8:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.Vertical, System.Drawing.Color.Lime, System.Drawing.Color.White);
                    break;
                case 9:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.SolidDiamond, System.Drawing.Color.Teal, System.Drawing.Color.White);
                    break;
                case 10:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.DiagonalBrick, System.Drawing.Color.Pink, System.Drawing.Color.White);
                    break;
                default:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.BackwardDiagonal, System.Drawing.Color.Blue, System.Drawing.Color.White);
                    break;

            }
            return PatternBrush;
        }


        Draw2.Brush GetSeriesBrushesPatternedBlack(int i)
        {
            Drawing2D.HatchBrush PatternBrush;
            switch (i % 10)
            {
                case 0:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.LargeConfetti, System.Drawing.Color.Black, System.Drawing.Color.White);
                    break;
                case 1:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.Weave, System.Drawing.Color.Black, System.Drawing.Color.White);
                    break;
                case 2:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.DarkDownwardDiagonal, System.Drawing.Color.Black, System.Drawing.Color.White);
                    break;
                case 3:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.OutlinedDiamond, System.Drawing.Color.Black, System.Drawing.Color.White);
                    break;
                case 4:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.DarkHorizontal, System.Drawing.Color.Black, System.Drawing.Color.White);
                    break;
                case 5:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.SmallConfetti, System.Drawing.Color.Black, System.Drawing.Color.White);
                    break;
                case 6:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.HorizontalBrick, System.Drawing.Color.Black, System.Drawing.Color.White);
                    break;
                case 7:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.Wave, System.Drawing.Color.Black, System.Drawing.Color.White);
                    break;
                case 8:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.Vertical, System.Drawing.Color.Black, System.Drawing.Color.White);
                    break;
                case 9:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.SolidDiamond, System.Drawing.Color.Black, System.Drawing.Color.White);
                    break;
                case 10:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.DiagonalBrick, System.Drawing.Color.Black, System.Drawing.Color.White);
                    break;
                default:
                    PatternBrush = new Drawing2D.HatchBrush(Drawing2D.HatchStyle.BackwardDiagonal, System.Drawing.Color.Black, System.Drawing.Color.White);
                    break;

            }
            return PatternBrush;
        }

        Draw2.Brush GetSeriesBrushesGrayScale(int i)
        {
            switch (i % 10)
            {
                case 0: return Draw2.Brushes.Gray;
                case 1: return Draw2.Brushes.SlateGray;
                case 2: return Draw2.Brushes.DarkGray;
                case 3: return Draw2.Brushes.LightGray;
                case 4: return Draw2.Brushes.DarkSlateGray;
                case 5: return Draw2.Brushes.DimGray;
                case 6: return Draw2.Brushes.LightSlateGray;
                case 7: return Draw2.Brushes.Black;
                case 8: return Draw2.Brushes.White;
                case 9: return Draw2.Brushes.Gainsboro;
                default: return Draw2.Brushes.Gray;
            }
        }

        Draw2.Brush GetSeriesBrushesLight(int i)
        {
            switch (i % 13)
            {
                case 0: return Draw2.Brushes.LightBlue;
                case 1: return Draw2.Brushes.LightCoral;
                case 2: return Draw2.Brushes.LightCyan;
                case 3: return Draw2.Brushes.LightGoldenrodYellow;
                case 4: return Draw2.Brushes.LightGray;
                case 5: return Draw2.Brushes.LightGreen;
                case 6: return Draw2.Brushes.LightPink;
                case 7: return Draw2.Brushes.LightSalmon;
                case 8: return Draw2.Brushes.LightSeaGreen;
                case 9: return Draw2.Brushes.LightSkyBlue;
                case 10: return Draw2.Brushes.LightSlateGray;
                case 11: return Draw2.Brushes.LightSteelBlue;
                case 12: return Draw2.Brushes.LightYellow;
                default: return Draw2.Brushes.LightBlue;
            }
        }

        Draw2.Brush GetSeriesBrushesPastel(int i)
        {
            switch (i % 26)
            {
                case 0: return Draw2.Brushes.CadetBlue;
                case 1: return Draw2.Brushes.MediumTurquoise;
                case 2: return Draw2.Brushes.Aquamarine;
                case 3: return Draw2.Brushes.LightCyan;
                case 4: return Draw2.Brushes.Azure;
                case 5: return Draw2.Brushes.AliceBlue;
                case 6: return Draw2.Brushes.MintCream;
                case 7: return Draw2.Brushes.DarkSeaGreen;
                case 8: return Draw2.Brushes.PaleGreen;
                case 9: return Draw2.Brushes.LightGreen;
                case 10: return Draw2.Brushes.MediumPurple;
                case 11: return Draw2.Brushes.CornflowerBlue;
                case 12: return Draw2.Brushes.Lavender;
                case 13: return Draw2.Brushes.GhostWhite;
                case 14: return Draw2.Brushes.PaleGoldenrod;
                case 15: return Draw2.Brushes.LightGoldenrodYellow;
                case 16: return Draw2.Brushes.LemonChiffon;
                case 17: return Draw2.Brushes.LightYellow;
                case 18: return Draw2.Brushes.Orchid;
                case 19: return Draw2.Brushes.Plum;
                case 20: return Draw2.Brushes.LightPink;
                case 21: return Draw2.Brushes.Pink;
                case 22: return Draw2.Brushes.LavenderBlush;
                case 23: return Draw2.Brushes.Linen;
                case 24: return Draw2.Brushes.PaleTurquoise;
                case 25: return Draw2.Brushes.OldLace;
                default: return Draw2.Brushes.CadetBlue;
            }
        }

        protected ChartMarkerEnum[] GetSeriesMarkers()
        {
            ChartMarkerEnum[] m = new ChartMarkerEnum[SeriesCount];

            for (int i = 0; i < SeriesCount; i++)
            {
                // a DataPoint's Marker names the shape; without one the shapes are handed out in turn
                m[i] = MarkerShape(SeriesDataPointMarker(i + 1)?.Type ?? MarkerTypeEnum.None)
                    ?? (ChartMarkerEnum)(i % (int)ChartMarkerEnum.Count);
            }

            return m;
        }

        /// <summary>
        /// The shape drawn for a Marker Type, or null for None and Auto, which name no shape.
        /// </summary>
        internal static ChartMarkerEnum? MarkerShape(MarkerTypeEnum type) => type switch
        {
            MarkerTypeEnum.Square => ChartMarkerEnum.Square,
            MarkerTypeEnum.Circle => ChartMarkerEnum.Circle,
            MarkerTypeEnum.Diamond => ChartMarkerEnum.Diamond,
            MarkerTypeEnum.Triangle => ChartMarkerEnum.Triangle,
            MarkerTypeEnum.Cross => ChartMarkerEnum.X,
            _ => null,
        };

        /// <summary>
        /// The width in pixels (96 to the inch) of a marker of a given Size, 10 when it has none.
        /// </summary>
        internal static int MarkerPixels(RSize size) =>
            size == null ? 10 : Math.Max(1, (int)Math.Round(size.Points * 96 / 72));

        /// <summary>
        /// The Marker a series' DataPoint asks for, or null when it has none.
        /// </summary>
        Marker SeriesDataPointMarker(int iCol)
        {
            if (_DataDefn.GetLength(0) < 2 || iCol >= _DataDefn.GetLength(1))
                return null;
            return (_DataDefn[1, iCol]?.DisplayItem as ChartExpression)?.DP?.Marker;
        }

        /// <summary>
        /// The width in pixels of the marker drawn at a series' points: its DataPoint's Marker Size,
        /// or 10 when it gives none.
        /// </summary>
        protected int SeriesMarkerSize(int iCol)
        {
            return MarkerPixels(SeriesDataPointMarker(iCol)?.Size);
        }

        protected async Task<(double max, double min)> GetValueMaxMin(Report rpt,  double max,  double min, int xyb, int WhichYAxis)// 20022008 AJM GJL
        {

            if ((ChartSubTypeEnum)Enum.Parse(typeof(ChartSubTypeEnum), await _ChartDefn.Subtype.EvaluateString(rpt, _row).ConfigureAwait(false)) == ChartSubTypeEnum.PercentStacked)
            {   // Percent stacked is easy; and overrides user provided values
                max = 1;
                min = 0;
                return (max, min);
            }
            Axis ax;
            if (_ChartDefn.Type == ChartTypeEnum.Bubble ||
                _ChartDefn.Type == ChartTypeEnum.Scatter)
            {
                // Axis actually depends on the xyb parameter : 0 is X axis: 1 is Y Axis; 
                if (xyb == 0)
                    ax = _ChartDefn.CategoryAxis != null ? _ChartDefn.CategoryAxis.Axis : null;
                else if (xyb == 1)
                    ax = _ChartDefn.ValueAxis != null ? _ChartDefn.ValueAxis.Axis : null;
                else
                    ax = null;
            }
            else
            {
                ax = _ChartDefn.ValueAxis != null ? _ChartDefn.ValueAxis.Axis : null;
            }


            double vAxisMax;
            double vAxisMin;
            if (ax != null)
            {
                vAxisMax = await ax.MaxEval(rpt, _row).ConfigureAwait(false);
                vAxisMin = await ax.MinEval(rpt, _row).ConfigureAwait(false);
            }
            else
            {
                vAxisMax = vAxisMin = int.MinValue;
            }

            // Check for case where both min and max are provided
            if (vAxisMax != int.MinValue && !vAxisMax.Equals(double.NaN) &&
                vAxisMin != int.MinValue && !vAxisMin.Equals(double.NaN))
            {
                max = vAxisMax;
                min = vAxisMin;
                return (max, min);
            }

            // OK We have to work for it;  Calculate min/max of data
            (max, min) = await GetMaxMinDataValue(rpt, xyb, 1).ConfigureAwait(false);  // 20022008 AJM GJL

            bool noMax = vAxisMax == int.MinValue || vAxisMax.Equals(double.NaN);
            bool noMin = vAxisMin == int.MinValue || vAxisMin.Equals(double.NaN);
            if (ax != null && ax.Scale == AxisScaleEnum.Crystal && noMax && noMin && !ax.LogScale
                && CrystalScale(max, min) is { } scale)
            {
                _gridIncrs = scale.intervals;
                return (scale.max, scale.min);
            }

            if (vAxisMax != int.MinValue && !vAxisMax.Equals(double.NaN))
                max = vAxisMax;
            else
            {
                //
                //int gridIncrs=10;		// assume 10 grid increments for now
                _gridIncrs = 10; //PJR 20071113 - grid incrs set & adjusted in here now

                double incr = max / _gridIncrs; // should be range between max and min?
                double log = Math.Floor(Math.Log10(Math.Abs(incr)));


                double logPow = Math.Pow(10, log) * Math.Sign(max);
                double logDig = (int)((incr / logPow) + .5);

                // promote the MSD to either 1, 2, or 5
                if (logDig > 5.0)
                    logDig = 10.0;
                else if (logDig > 2.0)
                    logDig = 5.0;
                else if (logDig > 1.0)
                    logDig = 2.0;
                //PJR 20071113 - reduce scale for large overscale options by decreasing _gridIncrs
                while (max < logDig * logPow * _gridIncrs)
                {
                    _gridIncrs--;
                }
                //_gridIncrs++;

                //PJR 20071113 - expand scale so that it is able to fit the max value by increasing _gridIncrs
                while (max > logDig * logPow * _gridIncrs)
                {
                    _gridIncrs++;
                }
                // 20022008 AJM GJL
                double tmpMax = max;
                // 04032008 AJM - Fixing Strange Number Choice with small numbers
                max = /*(int)*/ (logDig * logPow * _gridIncrs /*+ 0.5*/);

                if (tmpMax > max - ((max / _gridIncrs) * .5))
                {

                    max += (max / _gridIncrs);
                    _gridIncrs++;
                }
            }

            if (vAxisMin != int.MinValue && !vAxisMin.Equals(double.NaN))
                min = vAxisMin;
            else if (min > 0)
                min = 0;
            else
            {
                min = Math.Floor(min);
            }

            return (max, min);
        }

        /// <summary>
        /// The value axis Crystal Reports draws for data between <paramref name="dataMin"/> and
        /// <paramref name="dataMax"/>. The axis always holds zero. Its interval is 1, 2, 4 or 5
        /// times a power of ten, chosen from the span it covers: with the span scaled into
        /// 8.1 to 81, 1 below 8.1 (the decade under), 2 below 18, 4 below 31, 5 below 46 and
        /// 10 from there. Each end is the first interval at or beyond the data: 240 gives
        /// 0 to 240 by 40, 241 gives 0 to 280, 17 gives 0 to 18 by 2 and 18 gives 0 to 20 by 4.
        /// Null when the data has no span.
        /// </summary>
        internal static (double max, double min, int intervals)? CrystalScale(double dataMax, double dataMin)
        {
            double hi = Math.Max(0, dataMax), lo = Math.Min(0, dataMin);
            double span = hi - lo;
            if (!(span > 0) || double.IsInfinity(span))
                return null;

            double power = Math.Pow(10, Math.Floor(Math.Log10(span)));
            double mantissa = span / power;             // 1 to 10
            if (mantissa >= 8.1 - 1e-9)
            {
                mantissa /= 10;                         // 0.81 to 8.1
                power *= 10;
            }
            const double edge = 1e-9;
            double step = power * (mantissa < 1.8 - edge ? 0.2 : mantissa < 3.1 - edge ? 0.4 : mantissa < 4.6 - edge ? 0.5 : 1);

            double top = Math.Ceiling(hi / step - edge) * step;
            double bottom = Math.Floor(lo / step + edge) * step;
            int intervals = (int)Math.Round((top - bottom) / step);
            return intervals > 0 ? (top, bottom, intervals) : null;
        }

        protected void AdjustMargins(System.Drawing.Rectangle legendRect, Report rpt, Draw2.Graphics g)
        {
            // //110208AJM GJL Making room for second y axis        

            // if (ShowRightYAxis(rpt) && !(IsLegendRight()))
            //{              
            //     Layout.RightMargin = (int)(Layout.LeftMargin * 1.5);
            //}


            // Adjust the margins based on the legend. A position's first word is the side the
            // legend sits on, the second where it is aligned along that side: RightTop is on the
            // right, aligned to the top, and takes only its width from the plot area (#629).
            if (!IsLegendInsidePlotArea())  // When inside plot area we don't adjust plot margins
            {
                if (IsLegendLeft())
                    Layout.LeftMargin += legendRect.Width;
                else if (IsLegendRight())
                    Layout.RightMargin += legendRect.Width;
                else if (IsLegendTop())
                    Layout.TopMargin += legendRect.Height;
                else if (IsLegendBottom())
                    Layout.BottomMargin += legendRect.Height;
            }
            // Force some margins; if any are too small
            int min = new RSize(ChartDefn.OwnerReport, ".2 in").PixelsX;

            if (Layout.RightMargin < min + (this._LastCategoryWidth / 2))
                Layout.RightMargin = min + (this._LastCategoryWidth / 2);
            if (Layout.LeftMargin < min)
                Layout.LeftMargin = min;
            if (Layout.TopMargin < min)
                Layout.TopMargin = min;
            if (Layout.BottomMargin < min)
                Layout.BottomMargin = min;

            // A plot area given its place in the chart takes it, whatever room the title, the
            // axis labels and the legend asked for: they are drawn around it as before.
            if (ChartDefn.PlotArea?.Bounds is { } bounds)
            {
                Layout.LeftMargin = (int)Math.Round(bounds[0] * Layout.Width);
                Layout.TopMargin = (int)Math.Round(bounds[1] * Layout.Height);
                Layout.RightMargin = Layout.Width - (int)Math.Round(bounds[2] * Layout.Width);
                Layout.BottomMargin = Layout.Height - (int)Math.Round(bounds[3] * Layout.Height);
            }
        }

        protected bool IsLegendLeft()
        {
            Legend l = _ChartDefn.Legend;
            if (l == null || !l.Visible)
                return false;

            bool rc;
            switch (l.Position)
            {
                case LegendPositionEnum.LeftBottom:
                case LegendPositionEnum.LeftCenter:
                case LegendPositionEnum.LeftTop:
                    rc = true;
                    break;
                default:
                    rc = false;
                    break;
            }

            return rc;
        }

        protected async Task<(double incr, int interval)> SetIncrementAndInterval(Report rpt, Axis a, double min, double max)
        {
            int interval = _gridIncrs; //PJR 20071113 - gridincrements set by Max value now                 // assume an interval count of 10 to start
            double incr;

            if (a.MajorInterval != null)
            {
                incr = await a.MajorInterval.EvaluateDouble(rpt, ChartRow).ConfigureAwait(false);
                if (incr.CompareTo(double.MinValue) == 0)
                    incr = (max - min) / interval;
                else
                {
                    interval = (int)((int)(Math.Abs(max - min) / incr));
                }
            }
            else
                incr = (max - min) / interval;

            return (incr, interval);
        }

        protected bool IsLegendInsidePlotArea()
        {
            Legend l = _ChartDefn.Legend;
            if (l == null || !l.Visible)
                return false;               // doesn't really matter
            else
                return l.InsidePlotArea;
        }

        protected bool IsLegendRight()
        {
            Legend l = _ChartDefn.Legend;
            if (l == null || !l.Visible)
                return false;

            bool rc;
            switch (l.Position)
            {
                case LegendPositionEnum.RightBottom:
                case LegendPositionEnum.RightCenter:
                case LegendPositionEnum.RightTop:
                    rc = true;
                    break;
                default:
                    rc = false;
                    break;
            }
            return rc;
        }

        protected bool IsLegendTop()
        {
            Legend l = _ChartDefn.Legend;
            if (l == null || !l.Visible)
                return false;

            bool rc;
            switch (l.Position)
            {
                case LegendPositionEnum.TopLeft:
                case LegendPositionEnum.TopCenter:
                case LegendPositionEnum.TopRight:
                    rc = true;
                    break;
                default:
                    rc = false;
                    break;
            }
            return rc;
        }

        protected bool IsLegendBottom()
        {
            Legend l = _ChartDefn.Legend;
            if (l == null || !l.Visible)
                return false;

            bool rc;
            switch (l.Position)
            {
                case LegendPositionEnum.BottomCenter:
                case LegendPositionEnum.BottomLeft:
                case LegendPositionEnum.BottomRight:
                    rc = true;
                    break;
                default:
                    rc = false;
                    break;
            }
            return rc;
        }

        private Row FirstChartRow(Report rpt)
        {
            Rows _Data = _ChartDefn.ChartMatrix.GetMyData(rpt);
            if (_Data != null &&
                _Data.Data.Count > 0)
                return _Data.Data[0];
            else
                return null;

        }
        #region IDisposable Members

        public void Dispose()
        {
            if (_bm != null)
                _bm.Dispose();
        }

        #endregion
    }
}
