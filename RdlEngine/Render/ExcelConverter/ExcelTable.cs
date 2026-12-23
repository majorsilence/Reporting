using System;
using System.Linq;
using Majorsilence.Reporting.Rdl;
namespace RdlEngine.Render.ExcelConverter
{
	internal class ExcelTable
	{
		public Table Table { get; set; }
		public float Left { get; set; }
		public float RowTop { get; set; }		// where the row being written starts
		public float RowPosition { get; set; }	// where the next row goes

		// Cells spanning rows, made in a row above, that grow down through the rows they span.
		public System.Collections.Generic.List<(ExcelCell Cell, TableCell Span)> Spanning { get; } = new System.Collections.Generic.List<(ExcelCell, TableCell)>();

		// Detail rows include group header/footer rows; header and footer are the table's own.
		public System.Collections.Generic.List<ExcelRow> HeaderRows { get; } = new System.Collections.Generic.List<ExcelRow>();
		public System.Collections.Generic.List<ExcelRow> DetailRows { get; } = new System.Collections.Generic.List<ExcelRow>();
		public System.Collections.Generic.List<ExcelRow> FooterRows { get; } = new System.Collections.Generic.List<ExcelRow>();

		public float TableWidth {
			get{
				return Table.TableColumns.Items.Sum(x => x.Width.Points);
			}
		}
	}
}
