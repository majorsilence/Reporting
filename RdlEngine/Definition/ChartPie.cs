
using System;
using System.Collections;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

using Draw2 = Majorsilence.Forms.Drawing;


namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// Pie chart definition and processing.
	///</summary>
	internal class ChartPie: ChartBase
	{

        internal ChartPie(Report r, Row row, Chart c, MatrixCellEntry[,] m, Expression showTooltips, Expression showTooltipsX,Expression _ToolTipYFormat, Expression _ToolTipXFormat)
            : base(r, row, c, m, showTooltips, showTooltipsX, _ToolTipYFormat, _ToolTipXFormat)
		{
		}

		override internal async Task Draw(Report rpt)
		{
			CreateSizedBitmap();

            using (Draw2.Graphics g = CreateGraphics())
            {
                // 06122007AJM Used to Force Higher Quality
                g.InterpolationMode = Draw2.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = Draw2.Drawing2D.SmoothingMode.HighQuality;
                g.PixelOffsetMode = Draw2.Drawing2D.PixelOffsetMode.None;
                g.CompositingQuality = Draw2.Drawing2D.CompositingQuality.HighQuality;
			
				// Adjust the top margin to depend on the title height
				System.Drawing.Size titleSize = await DrawTitleMeasure(rpt, g, ChartDefn.Title).ConfigureAwait(false);
				Layout.TopMargin = titleSize.Height;

                await DrawChartStyle(rpt, g).ConfigureAwait(false);

                // Draw title; routine determines if necessary
                await DrawTitle(rpt, g, ChartDefn.Title, new System.Drawing.Rectangle(0, 0, Layout.Width, Layout.TopMargin)).ConfigureAwait(false);

				// Draw legend
				System.Drawing.Rectangle lRect = await DrawLegend(rpt, g, false, true).ConfigureAwait(false);

				// Adjust the bottom margin to depend on the Category Axis
				System.Drawing.Size caSize = await CategoryAxisSize(rpt, g).ConfigureAwait(false);
				Layout.BottomMargin = caSize.Height;

				// 20022008 AJM GJL - Added required info
				AdjustMargins(lRect,rpt,g);     // Adjust margins based on legend.

                // Draw Plot area
                await DrawPlotAreaStyle(rpt, g, lRect).ConfigureAwait(false);

				// Draw Category Axis
				if (caSize.Height > 0)
                    await DrawCategoryAxis(rpt, g,  
						new System.Drawing.Rectangle(Layout.LeftMargin, Layout.Height-Layout.BottomMargin, Layout.Width - Layout.LeftMargin - Layout.RightMargin, caSize.Height)).ConfigureAwait(false);

				if (ChartDefn.Type == ChartTypeEnum.Doughnut)
                    await DrawPlotAreaDoughnut(rpt, g).ConfigureAwait(false);
				else
                    await DrawPlotAreaPie(rpt, g, lRect).ConfigureAwait(false);

                await DrawLegend(rpt, g, false, false).ConfigureAwait(false);
			}
		}

		async Task DrawPlotAreaDoughnut(Report rpt, Draw2.Graphics g)
		{
			// Draw Plot area data
			int widthPie = Layout.PlotArea.Width;
			int maxHeight = Layout.PlotArea.Height;	
			int maxPieSize = Math.Min(widthPie, maxHeight);
			int doughWidth = maxPieSize / 4 / CategoryCount;
			if (doughWidth < 2)
				doughWidth = 2;			// enforce minimum width

			float startAngle;
			float endAngle;
			int pieLocX;
			int pieLocY;
			int pieSize;

			// Go and draw the pies
			int left = Layout.PlotArea.Left + (maxPieSize == widthPie? 0: (widthPie - maxPieSize) / 2);
			int top =   Layout.PlotArea.Top + (maxPieSize == maxHeight? 0: (maxHeight - maxPieSize) / 2);
			for (int iRow=1; iRow <= CategoryCount; iRow++)
			{
				pieLocX= left + ((iRow-1) * doughWidth);
				pieLocY= top + ((iRow-1) * doughWidth);

				double total=0;		// sum up for this category
				for (int iCol=1; iCol <= SeriesCount; iCol++)
				{
					total += await GetDataValue(rpt, iRow, iCol).ConfigureAwait(false);
				}

				// Pie size decreases as we go in
				startAngle=0.0f;
				pieSize = maxPieSize - ((iRow - 1) * doughWidth * 2);
				for (int iCol=1; iCol <= SeriesCount; iCol++)
				{
					double v = await GetDataValue(rpt, iRow, iCol).ConfigureAwait(false);
					endAngle = (float) (startAngle + (v / total * 360));

                    await DrawPie(g, rpt, await GetSeriesBrush(rpt, iRow, iCol).ConfigureAwait(false), 
						new System.Drawing.Rectangle(pieLocX, pieLocY, pieSize, pieSize), iRow, iCol, startAngle, endAngle).ConfigureAwait(false);

					startAngle = endAngle;
				}
			}
			// Now draw the center hole with the plot area style
			if (ChartDefn.PlotArea == null || ChartDefn.PlotArea.Style == null)
				return;
			pieLocX= left + (CategoryCount * doughWidth);
			pieLocY= top + (CategoryCount * doughWidth);
			pieSize = maxPieSize - (CategoryCount * doughWidth * 2);
			System.Drawing.Rectangle rect = new System.Drawing.Rectangle(pieLocX, pieLocY, pieSize, pieSize);
			Style s = ChartDefn.PlotArea.Style;

			Rows cData = ChartDefn.ChartMatrix.GetMyData(rpt);
			Row r = cData.Data[0];
            await s.DrawBackgroundCircle(rpt, g, r, rect).ConfigureAwait(false);
		}

		/// <summary>
		/// The room the pies are drawn in: the plot area, less any part of it the legend covers.
		/// Without Bounds the margins already keep the plot area clear of the legend; a plot
		/// area given its place can run under it, and the pies then end a little short of it.
		/// </summary>
		System.Drawing.Rectangle PieRoom(System.Drawing.Rectangle legendRect)
		{
			System.Drawing.Rectangle room = Layout.PlotArea;
			if (ChartDefn.PlotArea?.Bounds == null || legendRect.IsEmpty || !legendRect.IntersectsWith(room))
				return room;
			int gap = new RSize(ChartDefn.OwnerReport, "5pt").PixelsX;
			int roomCentre = room.Left + room.Width / 2;
			if (legendRect.Left >= roomCentre)
				room.Width = Math.Max(1, legendRect.Left - gap - room.Left);
			else if (legendRect.Right <= roomCentre)
			{
				int right = room.Right;
				room.X = Math.Min(right - 1, legendRect.Right + gap);
				room.Width = right - room.X;
			}
			return room;
		}

		async Task DrawPlotAreaPie(Report rpt, Draw2.Graphics g, System.Drawing.Rectangle legendRect)
		{
			System.Drawing.Rectangle room = PieRoom(legendRect);
			ThreeDProperties tilt = ChartDefn.ThreeDProperties;
			if (tilt != null && tilt.Enabled)
			{
				await DrawPlotAreaTiltedPie(rpt, g, room, tilt).ConfigureAwait(false);
				return;
			}

			int piesNeeded = CategoryCount;
			int gapsNeeded = CategoryCount + 1;
			int gapSize=13;

			// Draw Plot area data
			int widthPie = (int) ((room.Width - (gapsNeeded*gapSize)) / piesNeeded);
			int maxHeight = (int) (room.Height);
			int maxPieSize = PieDiameter(Math.Min(widthPie, maxHeight));
			int pieLocY = room.Top + ((maxHeight - maxPieSize) / 2);

			float startAngle;
			float endAngle;

			// calculate the size of the largest category
			//   all pie sizes will be relative to that maximum
			double maxCategory=0;
			for (int iRow=1; iRow <= CategoryCount; iRow++)
			{
				double total=0;
				for (int iCol=1; iCol <= SeriesCount; iCol++)
				{
					total += await GetDataValue(rpt, iRow, iCol).ConfigureAwait(false);
				}
				if (total > maxCategory)
					maxCategory = total;
			}

			// Go and draw the pies
			for (int iRow=1; iRow <= CategoryCount; iRow++)
			{
				double slotWidth = (double) (room.Width) / CategoryCount;
				double total=0;
				for (int iCol=1; iCol <= SeriesCount; iCol++)
				{
					total += await GetDataValue(rpt, iRow, iCol).ConfigureAwait(false);
				}

				// Pie size is a ratio of the area of the pies (not the diameter)
				startAngle=0.0f;
				int pieSize = (int) (2 * Math.Sqrt(Math.PI * ((maxPieSize/2) * (maxPieSize/2) * total/maxCategory) / Math.PI));
				// Each pie is centred in its category's share of the plot area, as it is centred
				// in its height; it was drawn at the share's left edge.
				int pieLocX=(int) (room.Left + ((iRow-1) * slotWidth) + (slotWidth - pieSize) / 2);
				for (int iCol=1; iCol <= SeriesCount; iCol++)
				{
					double v = await GetDataValue(rpt, iRow, iCol).ConfigureAwait(false);
					endAngle = (float) (startAngle + (v / total * 360));

                    await DrawPie(g, rpt, await GetSeriesBrush(rpt, iRow, iCol).ConfigureAwait(false), 
						new System.Drawing.Rectangle(pieLocX, pieLocY, pieSize, pieSize), iRow, iCol, startAngle, endAngle).ConfigureAwait(false);

					startAngle = endAngle;
				}
			}
		}

		// A pie's PointWidth, when it has one, is its diameter as a percentage of the room it has.
		int PieDiameter(int room) =>
			ChartDefn.PointWidth > 0 && ChartDefn.PointWidth < 100 ? (int) Math.Round(room * ChartDefn.PointWidth / 100.0) : room;

		/// <summary>
		/// A pie drawn as a disc seen at an angle, when its ThreeDProperties are Enabled.
		/// Inclination is the tilt in degrees: 0 looks straight down on a circle, 90 is edge on,
		/// and the top is drawn as an ellipse whose height is its width times (1 - Inclination / 90).
		/// DepthRatio is the disc's thickness as a percentage of the chart's width, drawn below the
		/// front half of the top in each slice's colour darkened. Rotation is where the first slice
		/// starts, in degrees anticlockwise from three o'clock; the slices follow clockwise. The pie
		/// is as wide as a flat one would be, the disc (top and side) is centred in the room, and no
		/// slice is outlined.
		/// </summary>
		async Task DrawPlotAreaTiltedPie(Report rpt, Draw2.Graphics g, System.Drawing.Rectangle room, ThreeDProperties tilt)
		{
			double flatten = 1 - Math.Max(0, Math.Min(90, tilt.Inclination)) / 90.0;
			float depth = (float) (Math.Max(0, tilt.DepthRatio) / 100.0 * Layout.Width);
			double slotWidth = (double) room.Width / CategoryCount;
			int diameter = PieDiameter((int) Math.Min(slotWidth, room.Height));
			float a = diameter / 2f, b = (float) (a * flatten);
			float cy = (float) (room.Top + (room.Height - (2 * b + depth)) / 2.0 + b);
			double firstAngle = ((-tilt.Rotation % 360) + 360) % 360;

			for (int iRow = 1; iRow <= CategoryCount; iRow++)
			{
				double total = 0;
				for (int iCol = 1; iCol <= SeriesCount; iCol++)
					total += await GetDataValue(rpt, iRow, iCol).ConfigureAwait(false);
				if (!(total > 0))
					continue;

				float cx = (float) (room.Left + (iRow - 0.5) * slotWidth);
				var brushes = new Draw2.Brush[SeriesCount];
				var starts = new double[SeriesCount];
				var ends = new double[SeriesCount];
				double angle = firstAngle;
				for (int iCol = 1; iCol <= SeriesCount; iCol++)
				{
					double v = await GetDataValue(rpt, iRow, iCol).ConfigureAwait(false);
					brushes[iCol - 1] = await GetSeriesBrush(rpt, iRow, iCol).ConfigureAwait(false);
					starts[iCol - 1] = angle;
					angle += Math.Max(0, v) / total * 360;
					ends[iCol - 1] = angle;
				}

				// The side shows below the front half of the top, angles 0 to 180 going clockwise
				// from three o'clock; it is drawn first, the top over it.
				if (depth > 0)
				{
					for (int i = 0; i < SeriesCount; i++)
					{
						for (int turn = 0; turn <= 1; turn++)
						{
							double lo = Math.Max(starts[i], 360 * turn), hi = Math.Min(ends[i], 360 * turn + 180);
							if (hi > lo)
								g.FillPolygon(Darker(brushes[i]), SidePoints(cx, cy, a, b, depth, lo, hi));
						}
					}
				}
				for (int i = 0; i < SeriesCount; i++)
				{
					if (ends[i] > starts[i])
						g.FillPolygon(brushes[i], TopPoints(cx, cy, a, b, starts[i], ends[i]));
				}
			}
		}

		// The point at an angle round an ellipse, in degrees clockwise from three o'clock: the
		// angle is the slice's own, round the disc, before the disc is tilted.
		static System.Drawing.PointF Round(float cx, float cy, float a, float b, double degrees) =>
			new System.Drawing.PointF(cx + (float) (a * Math.Cos(degrees * Math.PI / 180)), cy + (float) (b * Math.Sin(degrees * Math.PI / 180)));

		static System.Drawing.PointF[] Arc(float cx, float cy, float a, float b, double from, double to)
		{
			int steps = Math.Max(2, (int) Math.Ceiling(Math.Abs(to - from) / 2));
			var points = new System.Drawing.PointF[steps + 1];
			for (int i = 0; i <= steps; i++)
				points[i] = Round(cx, cy, a, b, from + (to - from) * i / steps);
			return points;
		}

		static System.Drawing.PointF[] TopPoints(float cx, float cy, float a, float b, double from, double to)
		{
			var arc = Arc(cx, cy, a, b, from, to);
			var points = new System.Drawing.PointF[arc.Length + 1];
			points[0] = new System.Drawing.PointF(cx, cy);
			Array.Copy(arc, 0, points, 1, arc.Length);
			return points;
		}

		static System.Drawing.PointF[] SidePoints(float cx, float cy, float a, float b, float depth, double from, double to)
		{
			var top = Arc(cx, cy, a, b, from, to);
			var bottom = Arc(cx, cy + depth, a, b, to, from);
			var points = new System.Drawing.PointF[top.Length + bottom.Length];
			top.CopyTo(points, 0);
			bottom.CopyTo(points, top.Length);
			return points;
		}

		// A slice's side is its colour at 78%.
		static Draw2.Brush Darker(Draw2.Brush brush) =>
			brush is Draw2.SolidBrush solid
				? new Draw2.SolidBrush(System.Drawing.Color.FromArgb(solid.Color.A, (int) (solid.Color.R * 0.78), (int) (solid.Color.G * 0.78), (int) (solid.Color.B * 0.78)))
				: brush;

		// Calculate the size of the category axis
		protected async Task<System.Drawing.Size> CategoryAxisSize(Report rpt, Draw2.Graphics g)
		{
			System.Drawing.Size size=System.Drawing.Size.Empty;
			if (this.ChartDefn.CategoryAxis == null || 
				this.ChartDefn.Type == ChartTypeEnum.Doughnut)	// doughnut doesn't get this
				return size;
			Axis a = this.ChartDefn.CategoryAxis.Axis;
			if (a == null)
				return size;
			Style s = a.Style;

			// Measure the title
			size = await DrawTitleMeasure(rpt, g, a.Title).ConfigureAwait(false);

			if (!a.Visible)		// don't need to calculate the height
				return size;

			// Calculate the tallest category name
			TypeCode tc;
			int maxHeight=0;
			for (int iRow=1; iRow <= CategoryCount; iRow++)
			{
				(object v, tc) = await GetCategoryLabel(rpt, iRow).ConfigureAwait(false);
				System.Drawing.Size tSize;
				if (s == null)
					tSize = await Style.MeasureStringDefaults(rpt, g, v, tc, null, int.MaxValue).ConfigureAwait(false);

				else
					tSize = await s.MeasureString(rpt, g, v, tc, null, int.MaxValue).ConfigureAwait(false);

				if (tSize.Height > maxHeight)
					maxHeight = tSize.Height;
			}

			// Add on the tallest category name
			size.Height += maxHeight;
			return size;
		}

		// DrawCategoryAxis 
		protected async Task DrawCategoryAxis(Report rpt, Draw2.Graphics g, System.Drawing.Rectangle rect)
		{
			if (this.ChartDefn.CategoryAxis == null)
				return;
			Axis a = this.ChartDefn.CategoryAxis.Axis;
			if (a == null)
				return;
			Style s = a.Style;

			System.Drawing.Size tSize = await DrawTitleMeasure(rpt, g, a.Title).ConfigureAwait(false);
            await DrawTitle(rpt, g, a.Title, new System.Drawing.Rectangle(rect.Left, rect.Bottom-tSize.Height, rect.Width, tSize.Height)).ConfigureAwait(false);

			int drawWidth = rect.Width / CategoryCount;
			TypeCode tc;
			for (int iRow=1; iRow <= CategoryCount; iRow++)
			{
				(object v, tc) = await GetCategoryLabel(rpt, iRow).ConfigureAwait(false);

				int drawLoc=(int) (rect.Left + ((iRow-1) * ((double) rect.Width / CategoryCount)));

				// Draw the category text
				if (a.Visible)
				{
					System.Drawing.Rectangle drawRect = new System.Drawing.Rectangle(drawLoc, rect.Top, drawWidth, rect.Height-tSize.Height);
					if (s == null)
						Style.DrawStringDefaults(g, v, drawRect);
					else
                        await s.DrawString(rpt, g, v, tc, null, drawRect).ConfigureAwait(false);
				}
			}

			return;
		}

		async Task DrawPie(Draw2.Graphics g, Report rpt, Draw2.Brush brush, System.Drawing.Rectangle rect, int iRow, int iCol, float startAngle, float endAngle)
		{
            if ((ChartSubTypeEnum)Enum.Parse(typeof(ChartSubTypeEnum), await _ChartDefn.Subtype.EvaluateString(rpt, _row).ConfigureAwait(false)) == ChartSubTypeEnum.Exploded)
			{
				// Need to adjust the rectangle 
				int side = (int) (rect.Width * .75);	// side needs to be smaller to account for exploded pies
				int offset = (int) (side * .1);			//  we add a little to the left and top
				int adjX, adjY;
				adjX = adjY = (int) (side * .1);

				float midAngle = startAngle + ((endAngle - startAngle)/2);

				if (midAngle < 90)
				{
				}
				else if (midAngle < 180)
				{
					adjX = -adjX;
				}
				else if (midAngle < 270)
				{
					adjX = adjY = -adjX;
				}
				else
				{
					adjY = - adjY;
				}
				rect = new System.Drawing.Rectangle(rect.Left + adjX + offset, rect.Top + adjY + offset, side, side);
			}

			DrawPieSlice(g, brush, rect, startAngle, endAngle - startAngle);

			return;
		}
	}
}
