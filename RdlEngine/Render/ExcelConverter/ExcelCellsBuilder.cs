using System;
using System.Linq;
using System.Collections.Generic;
using Majorsilence.Reporting.Rdl;
using System.Threading.Tasks;

using Majorsilence.Forms.Drawing;
using System.Drawing;  // value types (Color, Point, Size, Rectangle, ...) come from System.Drawing.Primitives
using Majorsilence.Forms.Drawing.Drawing2D;

namespace RdlEngine.Render.ExcelConverter
{
	internal class ExcelCellsBuilder : IDisposable
	{
		// A drawing surface for measuring text, made the first time a row or cell can grow and disposed with the
		// builder. It used to be made for every render, used by few, and never disposed (native memory held until finalizers ran).
		Bitmap _measureBitmap;
		Graphics _g;
		Graphics g
		{
			get
			{
				if (_g == null)
				{
					_measureBitmap = new Bitmap(10, 10);
					_g = Graphics.FromImage(_measureBitmap);
				}
				return _g;
			}
		}

		public void Dispose()
		{
			_g?.Dispose();
			_g = null;
			_measureBitmap?.Dispose();
			_measureBitmap = null;
		}

		public Report Report { get; set; }
		public static float Tolerance = 2f;

		public List<ExcelRow> Rows { get; private set; }
		public List<ExcelColumn> Columns { get; private set; }
		public List<ExcelCell> Cells { get; private set; }
		public List<ExcelImage> Images { get; private set; }
		public List<ExcelLine> Lines { get; private set; }
		public List<ExcelTable> Tables { get; private set; }

		// The tables being written, a table in another's cell or in a subreport there last.
		private readonly Stack<ExcelTable> openTables = new Stack<ExcelTable>();
		private ExcelTable CurrentExcelTable => openTables.Count == 0 ? null : openTables.Peek();

		// What an item's position is measured from: the report's body, a table's cell that holds
		// something other than a textbox, or a subreport. The innermost is last.
		private sealed class Container
		{
			public float Top, Left;		// where it starts on the sheet
			public bool IsCell;
			public float RowBottom;		// a cell's: where its row ends, which moves down as what the cell holds needs it
			public float DesignedBottom;	// a subreport's: where it ends in what it is in, as designed
			public readonly List<Block> Blocks = new List<Block>();
		}

		// Something written in a container, for placing what comes below it: where it ends as
		// designed, and where it came to end on the sheet.
		private sealed class Block
		{
			public float DesignedBottom, Bottom;
			public bool IsRegion;		// a table or subreport, which shares no rows with what comes after it
		}

		private readonly List<Container> containers = new List<Container> { new Container() };
		private Container Current => containers[containers.Count - 1];
		private readonly Dictionary<ExcelTable, Block> tableBlocks = new Dictionary<ExcelTable, Block>();

		public ExcelCellsBuilder()
		{
			Tables = new List<ExcelTable>();
			Rows = new List<ExcelRow>();
			AddRow(0, 1);
			Columns = new List<ExcelColumn>();
			AddColumn(0, 1);
			Cells = new List<ExcelCell>();
			Images = new List<ExcelImage>();
			Lines = new List<ExcelLine>();
		}

		public async Task AddImage(ReportItem image, byte[] data, Row row)
		{
			var img = new ExcelImage(image, data);
			float top = image.Top?.Points ?? 0;
			float left = image.Left?.Points ?? 0;
			FillAbsolutePosition(image, ref top, ref left);

			top = PositionOnSheet(top);

			img.AbsoluteTop = top;
			img.AbsoluteLeft = Current.Left + left;
			(img.ImageWidth, img.ImageHeight) = await PictureSize(image, row).ConfigureAwait(false);
			Images.Add(img);
		}

		// A picture without a Width or Height has the one it is laid out at on a page: that of the
		// table or matrix cell it fills, or what is left of what it is in.
		private async Task<(float Width, float Height)> PictureSize(ReportItem image, Row row)
		{
			// a custom report item or a map is drawn as an image in it, and is itself what fills the cell
			ReportItem item = image.Parent is CustomReportItem || image.Parent is Map ? (ReportItem)image.Parent : image;

			float width = image.Width?.Points ?? Math.Max(0, item.WidthPoints(Report));
			if(image.Height != null)
				return (width, image.Height.Points);
			if(item.TC != null)
				return (width, await CellHeight(item.TC, row).ConfigureAwait(false));
			return (width, Math.Max(0, item.GetMC(Report)?.Height ?? item.HeightOrOwnerHeight));
		}

		// The rows a cell spans are those below its own in the same section, for the same record.
		private async Task<float> CellHeight(TableCell cell, Row row)
		{
			List<TableRow> rows = ((TableRows)cell.Row.Parent).Items;
			float height = 0;
			foreach(TableRow tr in rows.Skip(rows.IndexOf(cell.Row)).Take(cell.RowSpan))
				height += await tr.HeightOfRow(Report, g, row).ConfigureAwait(false);
			return height;
		}

		public void AddLine(Majorsilence.Reporting.Rdl.Line line, float borderWidth)
		{
			var l = new ExcelLine(line);
			float top = line.Top?.Points ?? 0;
			float right = line.GetX2(Report);
			float bottom = line.Y2;
			float left = line.Left?.Points ?? 0;
			FillAbsolutePosition(line, ref top, ref left);
			FillAbsolutePosition(line, ref bottom, ref right);

			top = PositionOnSheet(top);
			bottom = top + (line.Height?.Points ?? 0);

			l.AbsoluteTop = top;
			l.AbsoluteLeft = Current.Left + left;
			l.Right = Current.Left + right;
			l.Bottom = bottom;
			l.BorderWidth = borderWidth;
			Lines.Add(l);
		}

		public void AddTable(Table table)
		{
			var excelTable = new ExcelTable();
			var tableTop = table.Top?.Points ?? 0;
			var tableLeft = table.Left?.Points ?? 0;

			FillAbsolutePosition(table, ref tableTop, ref tableLeft);

			var block = new Block { DesignedBottom = tableTop, IsRegion = true };
			if(table.Header != null) {
				block.DesignedBottom += table.Header.TableRows.Items.Sum(x => x.Height.Points);
			}
			if(table.Details != null) {
				block.DesignedBottom += table.Details.TableRows.Items.Sum(x => x.Height.Points);
			}
			if(table.Footer != null) {
				block.DesignedBottom += table.Footer.TableRows.Items.Sum(x => x.Height.Points);
			}

			excelTable.RowPosition = PositionOnSheet(tableTop, true);
			excelTable.Left = Current.Left + tableLeft;
			excelTable.Table = table;
			tableBlocks[excelTable] = block;
			Tables.Add(excelTable);
			openTables.Push(excelTable);
		}

		public void EndTable()
		{
			tableBlocks.Remove(openTables.Pop());
		}

		/// <summary>
		/// Starts a table's cell. A textbox in it is written with its row; a rectangle, image, table
		/// or subreport places what it holds from the cell's corner.
		/// </summary>
		public async Task BeginCell(TableCell cell, Row row)
		{
			if(HoldsTextbox(cell))
				return;
			var table = CurrentExcelTable;
			containers.Add(new Container {
				Top = table.RowTop,
				Left = await ColumnLeft(table, cell.ColIndex, row).ConfigureAwait(false),
				IsCell = true,
				RowBottom = table.RowPosition
			});
		}

		public void EndCell(TableCell cell)
		{
			if(HoldsTextbox(cell))
				return;
			var container = Current;
			containers.RemoveAt(containers.Count - 1);
			// the next row starts below what the cell came to hold
			var table = CurrentExcelTable;
			table.RowPosition = Math.Max(table.RowPosition, container.RowBottom);
			BlockOf(table).Bottom = table.RowPosition;
		}

		private static bool HoldsTextbox(TableCell cell) => cell.ReportItems.Items.FirstOrDefault() is Textbox;

		public void BeginSubreport(Subreport subreport)
		{
			float top = subreport.Top?.Points ?? 0;
			float left = subreport.Left?.Points ?? 0;
			FillAbsolutePosition(subreport, ref top, ref left);
			containers.Add(new Container {
				Top = PositionOnSheet(top, true),
				Left = Current.Left + left,
				DesignedBottom = top + (subreport.Height?.Points ?? 0)
			});
		}

		public void EndSubreport(Subreport subreport)
		{
			var container = Current;
			containers.RemoveAt(containers.Count - 1);
			float bottom = container.Top + (subreport.Height?.Points ?? 0);
			foreach(var block in container.Blocks)
				bottom = Math.Max(bottom, block.Bottom);
			MakeRoom(bottom);
			Current.Blocks.Add(new Block { DesignedBottom = container.DesignedBottom, Bottom = bottom, IsRegion = true });
		}

		// A table's block is in its container from its first row on: one with no rows takes no room.
		private Block BlockOf(ExcelTable table)
		{
			var block = tableBlocks[table];
			if(!Current.Blocks.Contains(block))
				Current.Blocks.Add(block);
			return block;
		}

		// What is written in a table's cell stands beside that row's other cells, so it moves
		// nothing down until it needs more room than the row has. Then the row grows by what is
		// missing, and with it the rows it is nested in.
		private bool MakeRoom(float bottom)
		{
			int cell = containers.FindLastIndex(c => c.IsCell);
			if(cell < 0)
				return false;
			float missing = bottom - containers[cell].RowBottom;
			if(missing > 0) {
				float rowBottom = containers[cell].RowBottom;
				ShiftBottomRows(Rows.Where(x => x.YPosition >= rowBottom).ToList(), missing);
				for(int i = 0; i <= cell; i++) {
					if(containers[i].IsCell)
						containers[i].RowBottom += missing;
				}
			}
			return true;
		}

		private async Task<float> ColumnLeft(ExcelTable table, int colIndex, Row row)
		{
			float left = table.Left;
			for(int i = 0; i < colIndex; i++) {
				var columnBefore = table.Table.TableColumns.Items[i];
				if(!await columnBefore.IsHidden(Report, row).ConfigureAwait(false))
					left += columnBefore.Width.Points;
			}
			return left;
		}

		private static List<ExcelRow> SectionRowsOf(TableRow tr, ExcelTable table)
		{
			for(ReportLink rl = tr.Parent; rl != null; rl = rl.Parent) {
				if(rl is Header h)
					return h.Parent is Table ? table.HeaderRows : table.DetailRows;
				if(rl is Footer f)
					return f.Parent is Table ? table.FooterRows : table.DetailRows;
				if(rl is Details || rl is Table)
					break;
			}
			return table.DetailRows;
		}

		public async Task AddRow(TableRow tr, Row row)
		{
			var table = CurrentExcelTable;
			var spanning = table.Spanning;
			float rowPosition = table.RowPosition;
			float rowHeight = (tr.CanGrow || tr.CanShrink) ? await tr.HeightOfRow(Report, g, row).ConfigureAwait(false) : tr.Height.Points;

			if(!MakeRoom(rowPosition + rowHeight)) {
				var shiftingRows = Rows.Where(x => x.YPosition >= rowPosition);
				ShiftBottomRows(shiftingRows, rowHeight);
			}

			var currentRow = AddRow(rowPosition, rowHeight);
			SectionRowsOf(tr, table).Add(currentRow);

			// A cell spanning rows reaches down over each row it covers; it is merged over the
			// rows its height takes in, as a cell spanning columns is over the columns.
			for(int i = spanning.Count - 1; i >= 0; i--) {
				var (spanCell, span) = spanning[i];
				if(tr.CoveringCells == null || !tr.CoveringCells.Contains(span)) {
					spanning.RemoveAt(i);	// the rows it spans are done
					continue;
				}
				spanCell.OriginalHeight += rowHeight;
				if(tr.SpanEnds != null && tr.SpanEnds.Contains(span))
					spanning.RemoveAt(i);
			}
			foreach(var cell in tr.TableCells.Items) {
				var column = table.Table.TableColumns.Items[cell.ColIndex];
				if(await column.IsHidden(Report, row).ConfigureAwait(false))
					continue;
				var xPosition = await ColumnLeft(table, cell.ColIndex, row).ConfigureAwait(false);
				var currentColumn = AddColumn(xPosition, column.Width.Points);
				var cellTextBox = cell.ReportItems.Items.FirstOrDefault();
				if(cellTextBox == null || (cellTextBox as Textbox) == null) {
					continue;
				}
				bool hidden = await cellTextBox.IsHidden(Report, row).ConfigureAwait(false);
				string value = hidden ? "" : await (cellTextBox as Textbox).RunText(Report, row).ConfigureAwait(false);
				ExcelCell currentCell = new ExcelCell(cellTextBox, value, currentRow, currentColumn);
				currentCell.ExcelTable = table;
				currentCell.OriginalWidth = column.Width.Points;
				currentCell.OriginalHeight = rowHeight;

				if(cell.ColSpan > 1) {
					float spanWidth = 0f;
					for(int i = cell.ColIndex; i < cell.ColIndex + cell.ColSpan; i++) {
						spanWidth += table.Table.TableColumns.Items[i].Width.Points;
					}
					currentCell.OriginalWidth = spanWidth;
				}
				if(cell.RowSpan > 1)
					spanning.Add((currentCell, cell));
                await SetCellStyle(currentCell, cellTextBox, row).ConfigureAwait(false);
				await SetTypedValue(currentCell, (Textbox)cellTextBox, row).ConfigureAwait(false);
				Cells.Add(currentCell);
			}

			table.RowTop = rowPosition;
			table.RowPosition = rowPosition + rowHeight;
			BlockOf(table).Bottom = table.RowPosition;
		}

		// Adds what an item is in to its position, up to the container it is measured from
		private void FillAbsolutePosition(ReportItem reportItem, ref float top, ref float left)
		{
			for(ReportLink rl = reportItem.Parent; rl != null; rl = rl.Parent) {
				if(rl is PageHeader || rl is PageFooter || rl is Body || rl is TableCell) {
					break;
				}
				if((rl is DataRegion || rl is Majorsilence.Reporting.Rdl.Rectangle) && !(rl is CustomReportItem)) {
					top += (rl as ReportItem)?.Top?.Points ?? 0;
					left += (rl as ReportItem)?.Left?.Points ?? 0;
				}
			}
		}

		public async Task AddTextbox(Textbox reportItem, string value, Row row)
		{
			if(reportItem.InPageHeaderOrFooter()) {
				return;
			}

			if(reportItem.IsTableOrMatrixCell(Report) || 
			   reportItem.Height == null || reportItem.Width == null) {
				return;
			}

			// A missing Top or Left is 0, as RDL has it: designers leave them out for an item at the
			// top or left of its container, and such a textbox is in the sheet like any other.
			float topPosition = reportItem.Top?.Points ?? 0;
			float leftPosition = reportItem.Left?.Points ?? 0;
			float height = reportItem.CanGrow ? await reportItem.RunTextCalcHeight(Report, g, row).ConfigureAwait(false) : reportItem.Height.Points;
			float width = reportItem.Width.Points;

			FillAbsolutePosition(reportItem, ref topPosition, ref leftPosition);
			float designedBottom = topPosition + reportItem.Height.Points;

			topPosition = PositionOnSheet(topPosition);

			MakeRoom(topPosition + height);
			var currentRow = AddRow(topPosition, height);
			var currentColumn = AddColumn(Current.Left + leftPosition, width);

			ExcelCell currentCell = new ExcelCell(reportItem, value, currentRow, currentColumn);
            await SetCellStyle(currentCell, reportItem, row).ConfigureAwait(false);
			await SetTypedValue(currentCell, reportItem, row).ConfigureAwait(false);
			Cells.Add(currentCell);
			currentCell.OriginalHeight = height;
			Current.Blocks.Add(new Block { DesignedBottom = designedBottom, Bottom = topPosition + height });
		}

		private async Task SetTypedValue(ExcelCell excelCell, Textbox textbox, Row row)
		{
			if (excelCell.Value == null || excelCell.Value.Length == 0)
				return;
			if (textbox.TryIsHtml(out bool isHtml) ? isHtml : await textbox.IsHtml(Report, row).ConfigureAwait(false))
				return;

			object value = await textbox.Evaluate(Report, row).ConfigureAwait(false);
			if (value == null || value is string)
				return;

			string format = null, language = null;
			if (textbox.Style?.Format != null)
			{
				format = await textbox.Style.Format.EvaluateString(Report, row).ConfigureAwait(false);
				if (!string.IsNullOrEmpty(format))
					language = await textbox.Style.EvalLanguage(Report, row).ConfigureAwait(false);
			}

			if (ExcelValueConverter.TryConvert(value, format, language, out object typed, out string code))
			{
				excelCell.TypedValue = typed;
				excelCell.NumberFormatCode = code;
			}
		}

		private async Task SetCellStyle(ExcelCell excelCell, ReportItem reportItem, Row row)
		{
			StyleInfo si = null;
			if(reportItem.Style != null) {
				si = await reportItem.Style.GetStyleInfoShared(Report, row).ConfigureAwait(false);   // read only
			}
			excelCell.Style = si ?? new StyleInfo();
		}

		// Where something at this position in the current container goes on the sheet: as far below
		// what stands above it as designed, wherever that came to end.
		private float PositionOnSheet(float top, bool isRegion = false)
		{
			// what is above (its bottom before top) and ends lowest; the first of equals
			Block above = null;
			foreach (Block x in Current.Blocks)
			{
				if ((x.IsRegion ? isRegion || top > 0 : x.DesignedBottom < top) && (above == null || x.Bottom > above.Bottom))
					above = x;
			}
			if(above == null) {
				return Current.Top + top;
			}
			return above.Bottom + Math.Max(0f, top - above.DesignedBottom);
		}

		public ExcelRow AddRow(float top, float height)
		{
			//Insert row at Top position
			var currentRow = GetRowAtPosition(top);
			int rowIndex;
			if(currentRow == null) {
				rowIndex = InsertRow(top);
				currentRow = Rows[rowIndex];
			} else {
				rowIndex = Rows.IndexOf(currentRow);
			}
			//Insert row at Bottom position
			float bottomPosition = top + height;
			var bottomRow = GetRowAtPosition(bottomPosition);
			if(bottomRow == null) {
				int bottomRowIndex = InsertRow(bottomPosition);
				bottomRow = Rows[bottomRowIndex];
			}

			return currentRow;
		}

		private ExcelColumn AddColumn(float left, float width){
			//Insert column at Left position
			var currentColumn = GetColumnAtPosition(left);
			int columnIndex;
			if(currentColumn == null) {
				columnIndex = InsertColumn(left);
				currentColumn = Columns[columnIndex];
			} else {
				columnIndex = Columns.IndexOf(currentColumn);
			}
			//Insert column at Right position
			float rightPosition = left + width;
			var rightColumn = GetColumnAtPosition(rightPosition);
			if(rightColumn == null) {
				int rightColumnIndex = InsertColumn(rightPosition);
				rightColumn = Columns[rightColumnIndex];
			}
			return currentColumn;
		}

		public ExcelColumn GetRightAttachColumn(ExcelCell cell)
		{
			var c = Columns.LastOrDefault(x => x.XPosition < (cell.Column.XPosition + cell.ActualWidth) - Tolerance);

			return c;
		}

		public int GetRightAttachCells(ExcelCell cell)
		{
			int result = 0;
			if(cell.RightAttachCol != null) {
				var ri = Columns.IndexOf(cell.RightAttachCol);
				var li = Columns.IndexOf(cell.Column);
				result = (ri - li) - 1;
				return result < 0 ? 0 : result;
			}

			result = Columns.Count(x => x.XPosition > cell.Column.XPosition
			                       && x.XPosition < (cell.Column.XPosition + cell.ActualWidth) - Tolerance);
			return result < 0 ? 0 : result;
		}

		public int GetBottomAttachCells(ExcelCell cell)
		{
			int result = 0;
			if(cell.BottomAttachRow != null) {
				var bi = Rows.IndexOf(cell.BottomAttachRow);
				var ti = Rows.IndexOf(cell.Row);
				result = (bi - ti) - 1;
				return result < 0 ? 0 : result;
			}

			return Rows.Count(y => y.YPosition > cell.Row.YPosition
			                  && y.YPosition < (cell.Row.YPosition + cell.ActualHeight) - Tolerance);
		}

		public ExcelRow GetBottomAttachRow(ExcelCell cell)
		{
			var c = Rows.LastOrDefault(x => x.YPosition < (cell.Row.YPosition + cell.ActualHeight) - Tolerance);

			return c;
		}

		/// <summary>
		/// How many columns to the right and rows down each item's cell is merged over. Excel shows
		/// nothing of a cell that another is merged over, and takes a file whose merged cells
		/// overlap for a damaged one. So a box stops before a cell that has something to show, and
		/// before what another box is merged over; the boxes with something to show go first.
		/// </summary>
		public Dictionary<ExcelCell, (int Right, int Bottom)> MergedCells()
		{
			var merged = new Dictionary<ExcelCell, (int Right, int Bottom)>();
			// the boxes that reach over other cells, and the rows they reach; most tables have none
			var boxes = new List<(ExcelCell Cell, int Row, int Width, int Height)>();
			var reached = new bool[Rows.Count];
			for(int i = 0; i < Rows.Count; i++) {
				foreach(var cell in Rows[i].Cells) {
					int width = GetRightAttachCells(cell), height = GetBottomAttachCells(cell);
					if(width == 0 && height == 0)
						continue;
					boxes.Add((cell, i, width, height));
					for(int r = i; r <= i + height && r < reached.Length; r++)
						reached[r] = true;
				}
			}
			if(boxes.Count == 0)
				return merged;

			var columnIndexes = new Dictionary<ExcelColumn, int>();
			for(int i = 0; i < Columns.Count; i++)
				columnIndexes[Columns[i]] = i;
			var taken = new HashSet<(int Row, int Column)>();
			for(int i = 0; i < Rows.Count; i++) {
				if(!reached[i])
					continue;
				foreach(var cell in Rows[i].Cells) {
					if(HasValue(cell))
						taken.Add((i, columnIndexes[cell.Column]));
				}
			}

			foreach(var (cell, row, width, height) in boxes.OrderByDescending(x => HasValue(x.Cell))) {
				int column = columnIndexes[cell.Column];
				if(!HasValue(cell) && taken.Contains((row, column)))
					continue;	// another box is merged over it
				int right = 0, bottom = 0;
				while(right < width && !taken.Contains((row, column + right + 1)))
					right++;
				while(bottom < height && !Enumerable.Range(column, right + 1).Any(x => taken.Contains((row + bottom + 1, x))))
					bottom++;
				if(right == 0 && bottom == 0)
					continue;
				merged[cell] = (right, bottom);
				for(int r = row; r <= row + bottom; r++) {
					for(int c = column; c <= column + right; c++)
						taken.Add((r, c));
				}
			}
			return merged;
		}

		private ExcelRow GetRowAtPosition(float yPositionPoints)
		{
			return Rows.FirstOrDefault(y => Math.Abs(y.YPosition - yPositionPoints) <= Tolerance);
		}

		private ExcelColumn GetColumnAtPosition(float xPositionPoints)
		{
			return Columns.FirstOrDefault(x => Math.Abs(x.XPosition - xPositionPoints) <= Tolerance);
		}

		private int InsertRow(float yPositionPoints)
		{
			var nextRow = Rows.Where(x => x.YPosition > yPositionPoints).OrderBy(x => x.YPosition).FirstOrDefault();

			if(nextRow == null) {
				//add new row to end of list
				var newIndex = Rows.Count;
				Rows.Insert(newIndex, new ExcelRow(yPositionPoints));
				return newIndex;
			}

			var nextRowIndex = Rows.IndexOf(nextRow);
			Rows.Insert(nextRowIndex, new ExcelRow(yPositionPoints));
			return nextRowIndex;
		}

		private int InsertColumn(float xPositionPoints)
		{
			var nextColumn = Columns.Where(x => x.XPosition > xPositionPoints).OrderBy(x => x.XPosition).FirstOrDefault();

			if(nextColumn == null) {
				//add new column to end of list
				var newIndex = Columns.Count;
				Columns.Insert(newIndex, new ExcelColumn(xPositionPoints));
				return newIndex;
			}

			var nextColumnIndex = Columns.IndexOf(nextColumn);
			Columns.Insert(nextColumnIndex, new ExcelColumn(xPositionPoints));
			return nextColumnIndex;
		}
	
		private bool ResolveIntersectionConflict(ExcelCell A, ExcelCell B)
		{
			var BLeft = B.Column.XPosition;
			var BRight = B.Column.XPosition + B.OriginalWidth;
			var BTop = B.Row.YPosition;
			var BBottom = B.Row.YPosition + B.OriginalHeight;

			return ResolveIntersectionConflict(A, BLeft, BRight, BTop, BBottom, B);
		}

		private bool ResolveIntersectionConflict(ExcelCell A, float BLeft, float BRight, float BTop, float BBottom, ExcelCell B)
		{
			if(A == null) {
				return false;
			}
			var ALeft = A.Column.XPosition;
			var ARight = A.Column.XPosition + A.OriginalWidth;
			var ATop = A.Row.YPosition;
			var ABottom = A.Row.YPosition + A.OriginalHeight;

			bool leftEqualPosition = Math.Abs(ALeft - BLeft) <= Tolerance;
			bool topEqualPosition = Math.Abs(ATop - BTop) <= Tolerance;
			bool rightEqualPosition = Math.Abs(ARight - BRight) <= Tolerance;
			bool bottomEqualPosition = Math.Abs(ABottom - BBottom) <= Tolerance;

			bool Cross_ALeft_BTop = 	Intersection(ALeft, ATop, ALeft, ABottom, BLeft, BTop, BRight, BTop);
			bool Cross_ALeft_BBottom = 	Intersection(ALeft, ATop, ALeft, ABottom, BLeft, BBottom, BRight, BBottom);
			bool Cross_ARight_BTop = 	Intersection(ARight, ATop, ARight, ABottom, BLeft, BTop, BRight, BTop);
			bool Cross_ARight_BBottom = Intersection(ARight, ATop, ARight, ABottom, BLeft, BBottom, BRight, BBottom);

			//currently not used
			bool Cross_ATop_BLeft = 	Intersection(ALeft, ATop, ARight, ATop, BLeft, BTop, BLeft, BBottom);
			bool Cross_ATop_BRight = 	Intersection(ALeft, ATop, ARight, ATop, BRight, BTop, BRight, BBottom);
			bool Cross_ABottom_BLeft = 	Intersection(ALeft, ABottom, ARight, ABottom, BLeft, BTop, BLeft, BBottom);
			bool Cross_ABottom_BRight = Intersection(ALeft, ABottom, ARight, ABottom, BRight, BTop, BRight, BBottom);

			bool isCrossed = !(ABottom < BTop || BBottom < ATop || ARight < BLeft || BRight < ALeft);

			if(!isCrossed && !leftEqualPosition && !topEqualPosition && !rightEqualPosition && !bottomEqualPosition) {
				return true;
			}
			 
			if(!topEqualPosition && !bottomEqualPosition) {
				//Cut Upper cell to top position of a Lower cell

				//if A is upper
				if(ATop < BTop && ABottom < BBottom && isCrossed) {
					CutCellHeight(A, BTop);
					return true;
				}
				//Cut A cell to top position of a B cell
				//    ┌───┐
				//    │  A│
				// ┌──┼───┼─┐    
				// │B │   │ │
				// └──┼───┼─┘
				//    └───┘
				//            
				if(Cross_ALeft_BTop && Cross_ALeft_BBottom && BLeft < ALeft && BRight > ARight) {
					CutCellHeight(A, BTop);
					return true;
				}

				//Cut A cell to left position of a B cell
				//   ┌───┐ 
				//   │  B│ 
				//┌──┼─┐ │    
				//│A │ │ │ 
				//└──┼─┘ │
				//   └───┘ 
				//            
				if(Cross_ATop_BLeft && Cross_ABottom_BLeft && ALeft < BLeft && ARight < BRight) {
					CutCellWidthFromRight(A, BLeft);
					return true;
				}
			}

			//Cut Left cell to left position of a Right cell

			// ┌──┬───┬─┐  ┌──┬─┬─┐  
			// │A │   │ │  │A │ │ │ 
			// └──┼───┼─┘  └──┼─┘ │
			//    │  B│       │  B│
			//    └───┘       └───┘

			if(topEqualPosition && ABottom < BBottom && ALeft < BLeft && isCrossed) {
				CutCellWidthFromRight(A, BLeft);
				return true;
			}

			//Cut Left cell to left position of a Right cell
			if(ALeft < BLeft && ARight < BRight && ARight > BLeft &&
			   	(
					//┌───┬─┬───┐
					//│A  │ │  B│
					//└───┴─┴───┘
				  	(topEqualPosition && bottomEqualPosition)
					//┌────┐
					//│  ┌─┼──┐  
					//│A │ │ B│
					//│  └─┼──┘   
					//└────┘
				   	|| (!topEqualPosition && !bottomEqualPosition && Cross_ARight_BTop && Cross_ARight_BBottom)
					//┌──┬─┬──┐
					//│A │ │ B│
					//│  └─┼──┘
					//└────┘
				   	|| (topEqualPosition && !bottomEqualPosition && Cross_ARight_BBottom)
					//┌────┐
					//│  ┌─┼──┐
					//│A │ │ B│
					//└──┴─┴──┘
				   	|| (!topEqualPosition && bottomEqualPosition && Cross_ARight_BTop)
				)){
				CutCellWidthFromRight(A, BLeft);
				return true;
			}

			//Cut A cell to right position of a Left cell
			//┌──┬──┐
			//│  │ A│
			//├──┼──┘
			//│B │
			//└──┘
			if(topEqualPosition && leftEqualPosition && !bottomEqualPosition && !rightEqualPosition
			   && Cross_ABottom_BRight){
				CutCellWidthFromLeft(A, BRight);
				return true;
			}

			//B region full contain A
			if((BTop < ATop || topEqualPosition) 
			   && (BLeft < ALeft || leftEqualPosition) 
			   && (BRight > ARight || rightEqualPosition)
			   && (BBottom > ABottom || bottomEqualPosition)) {
				if(HasValue(A)) {
					//A has something to show, so B gives way: all of it when it is empty, or else what is below or right of A's corner
					if(!HasValue(B))
						DeleteCell(B);
					else if(!topEqualPosition)
						CutCellHeight(B, ATop);
					else if(!leftEqualPosition)
						CutCellWidthFromRight(B, ALeft);
					return true;	//at the same corner they become one cell, see JoinCellsInOnePlace
				}
				DeleteCell(A);
				return true;
			}

			return false;
		}

		private static bool HasValue(ExcelCell cell) => !string.IsNullOrEmpty(cell.Value);

		private void DeleteCell(ExcelCell cell)
		{
			RemoveCell(cell);
			if(!cell.Column.Cells.Any()) {
				Columns.Remove(cell.Column);
			}
		}

		// Items at the same corner, or in columns too narrow to tell apart, fall in one cell of the
		// sheet, which can be written once: with what each of them shows.
		private void JoinCellsInOnePlace()
		{
			var places = new Dictionary<ExcelColumn, ExcelCell>();
			foreach(var row in Rows) {
				places.Clear();
				for(int i = 0; i < row.Cells.Count; i++) {
					var cell = row.Cells[i];
					if(places.TryAdd(cell.Column, cell))
						continue;
					var first = places[cell.Column];
					if(!HasValue(first)) {
						RemoveCell(first);
						places[cell.Column] = cell;
					} else {
						if(HasValue(cell) && cell.Value != first.Value) {
							first.Value += " " + cell.Value;
							first.TypedValue = null;
						}
						RemoveCell(cell);
					}
					i--;	// one of the row's cells is gone
				}
			}
		}

		private void CutCellWidthFromLeft(ExcelCell cell, float toPos)
		{
			var LeftPosition = cell.Column.XPosition;
			var RightPosition = LeftPosition + cell.OriginalWidth;
			if(!(toPos > LeftPosition && toPos < RightPosition)) {
				return;
			}
			ExcelColumn StartColumn = GetColumnAtPosition(LeftPosition);
			ExcelColumn newStartColumn = GetColumnAtPosition(toPos);
			if(newStartColumn == null) {
				var index = InsertColumn(toPos);
				newStartColumn = Columns[index];
				Columns.Remove(newStartColumn);
			}
			var newCell = new ExcelCell(cell.ReportItem, cell.Value, cell.Row, newStartColumn);
			ExcelCell existCell = newStartColumn.Cells.FirstOrDefault(x => x.Row == cell.Row);
			if(existCell != null) {
				ResolveIntersectionConflict(cell, existCell);
			}
			newCell.Style = cell.Style;
			Cells.Add(newCell);
			newCell.Row.Cells.Add(newCell);
			newStartColumn.Cells.Add(newCell);
			RemoveCell(cell);

			LeftPosition = newStartColumn.XPosition;
			RightPosition = LeftPosition + cell.OriginalWidth;
			cell.RightAttachCol = GetColumnAtPosition(RightPosition);
			cell.CorrectedWidth = RightPosition - LeftPosition;
		}

		private void CutCellWidthFromRight(ExcelCell cell, float toPos)
		{
			var LeftPosition = cell.Column.XPosition;
			var RightPosition = LeftPosition + cell.OriginalWidth;
			if(!(toPos > LeftPosition && toPos < RightPosition)) {
				return;
			}
			cell.RightAttachCol = GetColumnAtPosition(toPos);
			ExcelColumn endColumn = GetColumnAtPosition(RightPosition);
			if(endColumn != null && endColumn.IsEmpty) {
				Columns.Remove(endColumn);
			}
			cell.CorrectedWidth = toPos - LeftPosition;
		}

		private void CutCellHeight(ExcelCell cell, float toPos)
		{
			var TopPosition = cell.Row.YPosition;
			var BottomPosition = TopPosition + cell.OriginalHeight;
			if(!(toPos > TopPosition && toPos < BottomPosition)) {
				return;
			}
			cell.BottomAttachRow = GetRowAtPosition(toPos);
			ExcelRow endRow = GetRowAtPosition(BottomPosition);
			if(endRow != null && endRow.IsEmpty) {
				Rows.Remove(endRow);
			}
			cell.CorrectedHeight = toPos - TopPosition;
		}

		private void RemoveCell(ExcelCell cell)
		{
			Cells.Remove(cell);
			cell.Column.Cells.Remove(cell);
			cell.Row.Cells.Remove(cell);
		}

		private bool Intersection(double ax1, double ay1, double ax2, double ay2, double bx1, double by1, double bx2, double by2)
		{
			double v1, v2, v3, v4;
			v1 = ((bx2 - bx1) * (ay1 - by1)) - ((by2 - by1) * (ax1 - bx1));
			v2 = ((bx2 - bx1) * (ay2 - by1)) - ((by2 - by1) * (ax2 - bx1));
			v3 = ((ax2 - ax1) * (by1 - ay1)) - ((ay2 - ay1) * (bx1 - ax1));
			v4 = ((ax2 - ax1) * (by2 - ay1)) - ((ay2 - ay1) * (bx2 - ax1));
			bool res = (v1 * v2 < 0) && (v3 * v4 < 0);
			return res;
		}

		public void CellsCorrection()
		{
			for(int i = 0; i < Cells.Count; i++) {
				var count = Cells.Count;

				var cell = Cells[i];
				if(cell.ExcelTable != null) {
					continue;
				}

				var unresolvedCells = Cells
					//didn't apply correction to table cells
					.Where(x => x.ExcelTable == null)
					//simple check intersection, for select only intersection available cells
					.Where(x => 
					       !((x.OriginalHeight + x.Row.YPosition) < cell.Row.YPosition ||
					       (cell.OriginalHeight + cell.Row.YPosition) < x.Row.YPosition ||
					       (x.OriginalWidth + x.Column.XPosition) < cell.Column.XPosition ||
					       (cell.OriginalWidth + cell.Column.XPosition) < x.Column.XPosition))
					.ToList();

				/*foreach(var table in Tables) {
					float tableLeft = table.Table.Left.Points;
					float tableTop = table.Table.Top.Points;
					FillAbsolutePosition(table.Table, ref tableTop, ref tableLeft);

					float tableRight = tableLeft + table.TableWidth;
					float tableBottom = table.GrowedBottomPosition;
					ResolveIntersectionConflict(cell, tableLeft, tableRight, tableTop, tableBottom);
				}*/

				while(unresolvedCells.Count > 0) {
					var uc = unresolvedCells[unresolvedCells.Count - 1];
					if(uc != cell) {
						ResolveIntersectionConflict(cell, uc);
					}
					unresolvedCells.Remove(uc);
				}

				var dCount = i - (count - Cells.Count);
				i = dCount < 0 ? 0 : dCount;
			}
			JoinCellsInOnePlace();
		}

		private void ShiftBottomRows(IEnumerable<ExcelRow> rows, float yOffset)
		{
			foreach(var row in rows) {
				row.yOffset += yOffset;
				row.YPosition += yOffset;
			}
		}

	}
}
