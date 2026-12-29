using System;
using System.IO;
using System.Collections.Generic;
using System.Threading.Tasks;
using Majorsilence.Spreadsheet;
using Majorsilence.Forms.Drawing.Imaging;
using RdlEngine.Render.ExcelConverter;

namespace Majorsilence.Reporting.Rdl
{
    ///<summary>
    /// Renders a report to Excel 2007 (.xlsx), or to Excel 97-2003 (.xls) when legacyXls is set.
    /// This handles some page formatting but does not do true page formatting.
    ///</summary>
    internal class RenderExcel2007 : IPresent
    {
        Report report;
        IStreamGen _sg;

        ExcelCellsBuilder excelBuilder = new ExcelCellsBuilder();
        IExcelWorkbook workbook;
        double k = 5.637142013; // points per Excel character width

        public RenderExcel2007(Report rep, IStreamGen sg, bool legacyXls = false)
        {
            report = rep;
            _sg = sg;

            excelBuilder.Report = report;
            string sheetName = string.IsNullOrEmpty(rep.Name) ? "NewSheet" : rep.Name;
            workbook = legacyXls
                ? new XlsWorkbook(sheetName, message => rep.rl.LogError(4, message))
                : new XlsxWorkbook(sheetName);

            double leftIn = rep.LeftMarginPoints / 72.0;
            double topIn = rep.TopMarginPoints / 72.0;
            double rightIn = rep.RightMarginPoints / 72.0;
            double bottomIn = rep.BottomMarginPoints / 72.0;
            workbook.SetPrintSetup(leftIn, topIn, rightIn, bottomIn, landscape: true);
        }

        protected IStreamGen StreamGen { get => _sg; set => _sg = value; }

        public void Dispose() => excelBuilder.Dispose();

        public Report Report() => report;

        public bool IsPagingNeeded() => false;

        public void Start() { }

        public virtual Task End()
        {
            excelBuilder.CellsCorrection();

            for (int i = 0; i < excelBuilder.Columns.Count; i++)
            {
                if (i + 1 < excelBuilder.Columns.Count)
                {
                    double widthInPoints = excelBuilder.Columns[i + 1].XPosition - excelBuilder.Columns[i].XPosition;
                    double widthInChars = widthInPoints / k;
                    workbook.SetColumnWidth(i, widthInChars);
                }
            }

            for (int i = 0; i < excelBuilder.Rows.Count - 1; i++)
            {
                double rowHeight = excelBuilder.Rows[i + 1].YPosition - excelBuilder.Rows[i].YPosition;
                workbook.SetRowHeight(i, rowHeight);
            }

            var cellWriter = new ExcelCellWriter(workbook, styled: true);
            var merges = new List<(int, int, int, int)>();
            var mergedCells = excelBuilder.MergedCells();
            for (int i = 0; i < excelBuilder.Rows.Count - 1; i++)
            {
                var builderRow = excelBuilder.Rows[i];

                for (int j = 0; j < builderRow.Cells.Count; j++)
                {
                    var builderCell = builderRow.Cells[j];
                    var columnIndex = excelBuilder.Columns.IndexOf(builderCell.Column);

                    if (builderCell.ReportItem != null)
                    {
                        var rowIndex = excelBuilder.Rows.IndexOf(builderCell.Row);
                        var colIndex = excelBuilder.Columns.IndexOf(builderCell.Column);

                        if (mergedCells.TryGetValue(builderCell, out var over))
                        {
                            workbook.AddMerge(rowIndex, colIndex, rowIndex + over.Bottom, colIndex + over.Right);
                            merges.Add((rowIndex, colIndex, rowIndex + over.Bottom, colIndex + over.Right));
                        }

                        cellWriter.Write(rowIndex, colIndex, builderCell);
                    }
                }
            }

            ExcelTableFeatures.Apply(workbook, excelBuilder, merges);

            // Images
            foreach (var image in excelBuilder.Images)
            {
                long posX = (long)(image.AbsoluteLeft * XlsxUnits.EmuPerPoint);
                long posY = (long)(image.AbsoluteTop * XlsxUnits.EmuPerPoint);
                long cx = (long)(image.ImageWidth * XlsxUnits.EmuPerPoint);
                long cy = (long)(image.ImageHeight * XlsxUnits.EmuPerPoint);
                workbook.AddImage(image.Data, posX, posY, cx, cy);
            }

            // Lines
            foreach (var line in excelBuilder.Lines)
            {
                long x1 = (long)(line.AbsoluteLeft * XlsxUnits.EmuPerPoint);
                long y1 = (long)(line.AbsoluteTop * XlsxUnits.EmuPerPoint);
                long x2 = (long)(line.Right * XlsxUnits.EmuPerPoint);
                long y2 = (long)(line.Bottom * XlsxUnits.EmuPerPoint);
                workbook.AddLine(x1, y1, x2, y2, line.BorderWidth);
            }

            workbook.Write(_sg.GetStream());
            excelBuilder.Dispose();
            return Task.CompletedTask;
        }

        public void BodyStart(Body b) { }
        public void BodyEnd(Body b) { }
        public void PageHeaderStart(PageHeader ph) { }
        public void PageHeaderEnd(PageHeader ph) { }
        public void PageFooterStart(PageFooter pf) { }
        public void PageFooterEnd(PageFooter pf) { }

        public async Task Textbox(Textbox tb, string t, Row row)
        {
            if (!await tb.IsHidden(report, row).ConfigureAwait(false))
                await excelBuilder.AddTextbox(tb, t, row).ConfigureAwait(false);
        }

        public Task DataRegionNoRows(DataRegion d, string noRowsMsg) => Task.CompletedTask;

        public async Task<bool> ListStart(List l, Row r) => !await l.IsHidden(report, r).ConfigureAwait(false);
        public Task ListEnd(List l, Row r) => Task.CompletedTask;
        public Task ListEntryBegin(List l, Row r) => Task.CompletedTask;
        public void ListEntryEnd(List l, Row r) { }

        public async Task<bool> TableStart(Table t, Row row)
        {
            if (t.Visibility == null || !await t.Visibility.IsHidden(report, row).ConfigureAwait(false))
            {
                excelBuilder.AddTable(t);
                return true;
            }
            return false;
        }

        public bool IsTableSortable(Table t) => false;
        public Task TableEnd(Table t, Row row)
        {
            excelBuilder.EndTable();
            return Task.CompletedTask;
        }
        public void TableBodyStart(Table t, Row row) { }
        public void TableBodyEnd(Table t, Row row) { }
        public void TableFooterStart(Footer f, Row row) { }
        public void TableFooterEnd(Footer f, Row row) { }
        public void TableHeaderStart(Header h, Row row) { }
        public void TableHeaderEnd(Header h, Row row) { }

        public async Task TableRowStart(TableRow tr, Row row)
            => await excelBuilder.AddRow(tr, row).ConfigureAwait(false);

        public void TableRowEnd(TableRow tr, Row row) { }
        public Task TableCellStart(TableCell t, Row row) => excelBuilder.BeginCell(t, row);
        public void TableCellEnd(TableCell t, Row row) => excelBuilder.EndCell(t);

        public Task<bool> MatrixStart(Matrix m, MatrixCellEntry[,] matrix, Row r, int headerRows, int maxRows, int maxCols)
            => Task.FromResult(true);

        public void MatrixColumns(Matrix m, MatrixColumns mc) { }
        public Task MatrixCellStart(Matrix m, ReportItem ri, int row, int column, Row r, float h, float w, int colSpan) => Task.CompletedTask;
        public Task MatrixCellEnd(Matrix m, ReportItem ri, int row, int column, Row r) => Task.CompletedTask;
        public void MatrixRowStart(Matrix m, int row, Row r) { }
        public void MatrixRowEnd(Matrix m, int row, Row r) { }
        public Task MatrixEnd(Matrix m, Row r) => Task.CompletedTask;
        public async Task Chart(Chart c, Row row, ChartBase cb)
        {
            if (c.Visibility != null && await c.Visibility.IsHidden(report, row).ConfigureAwait(false))
                return;
            using var ms = new MemoryStream();
            await cb.SaveAsync(report, ms, ImageFormat.Png).ConfigureAwait(false);
            await excelBuilder.AddImage(c, ms.ToArray(), row).ConfigureAwait(false);
        }

        public async Task Image(Image i, Row r, string mimeType, Stream ioin)
        {
            if (i.Visibility == null || !await i.Visibility.IsHidden(report, r).ConfigureAwait(false))
            {
                byte[] data;
                using (var ms = new MemoryStream())
                {
                    await ioin.CopyToAsync(ms).ConfigureAwait(false);
                    data = ms.ToArray();
                }
                await excelBuilder.AddImage(i, data, r).ConfigureAwait(false);
            }
        }

        public async Task Line(Line l, Row row)
        {
            float borderWidth = 1;
            if (l.Style.BorderWidth != null)
                borderWidth = await l.Style.BorderWidth.EvalDefault(report, row).ConfigureAwait(false);
            else if (l.Style.BorderStyle != null)
                borderWidth = (float)await l.Style.BorderStyle.EvalDefault(report, row).ConfigureAwait(false);
            excelBuilder.AddLine(l, borderWidth);
        }

        public async Task<bool> RectangleStart(Rdl.Rectangle rect, Row r) => !await rect.IsHidden(report, r).ConfigureAwait(false);
        public Task RectangleEnd(Rdl.Rectangle rect, Row r) => Task.CompletedTask;

        // The subreport's body goes on the same sheet, where the subreport stands
        public async Task Subreport(Subreport s, Row r)
        {
            if (await s.IsHidden(report, r).ConfigureAwait(false))
                return;
            excelBuilder.BeginSubreport(s);
            await s.ReportDefn.Body.Run(this, null).ConfigureAwait(false);
            excelBuilder.EndSubreport(s);
        }

        public void GroupingStart(Grouping g) { }
        public void GroupingInstanceStart(Grouping g) { }
        public void GroupingInstanceEnd(Grouping g) { }
        public void GroupingEnd(Grouping g) { }
        public Task RunPages(Pages pgs) => Task.CompletedTask;
    }
}
