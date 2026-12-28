

using System;
using System.Xml;
using System.IO;
using Majorsilence.Forms.Drawing;
using System.Drawing;  // value types (Color, Point, Size, Rectangle, ...) come from System.Drawing.Primitives
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;


namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// Base class of all display items in a report.  e.g. Textbox, Matrix, Table, ...
	///</summary>
	[Serializable]
	internal class ReportItem : ReportLink, IComparable
	{
		Name _Name;			// Name of the report item
		Style _Style;		// Style information for the element
		Action _Action;		// An action (e.g. a hyperlink) associated with
							// the ReportItem
		RSize _Top;			// The distance of the item from the top of the
							// containing object.
							// Defaults to 0 if omitted.
		RSize _Left;		// The distance of the item from the left of the
							// containing object.  Defaults to 0 if omitted.
		RSize _Height;		// Height of the item. Negative sizes allowed
							// only for lines (The height/width gives the
							// offset of the endpoint of the line from the start
							// point).
							//Defaults to the height of the containing object
							//minus Top if omitted.
		RSize _Width;		// Width of the item. Negative sizes allowed
							// only for lines.
							// Defaults to the width of the containing object
							// minus Left if omitted.
		int _ZIndex;		// Drawing order of the report item within the
							// containing object. Items with lower indices
							// are drawn first (appearing behind items with
							// higher indices). Items with equal indices
							// have an unspecified order.
							// Default: 0 Min: 0 Max: 2147483647
		Visibility _Visibility;	// Indicates if the item should be hidden.
		Expression _ToolTip;	// (string) A textual label for the report item. Used for
							// such things as including TITLE and ALT
							// attributes in HTML reports.
		Expression _Label;	// A label to identify an instance of a report item
		Expression _PageName;	// RDL 2008 R2+: the name of the pages this item starts
							// (Variant) within the client UI (to provide a user-friendly
							// label for searching)
							//Hierarchical listing of report item and group
							//labels within the UI (the Document Map)
							//should reflect the object containment
							//hierarchy in the report definition. Peer items
							//should be listed in left-to-right top-to-bottom
							//order.
							//If the expression returns null, no item is added
							//to the Document Map. Not used for report
							//items in the page header or footer.
		string _LinkToChild;	// The name of a report item contained directly
							//within this report item that is the target
							//location for the Document Map label (if any).
							//Ignored if Label is not present. Used only for
							//Rectangle.
		Expression _Bookmark; // (string)A bookmark that can be linked to via a
							// Bookmark action
		string _RepeatWith;	// The name of a data region that this report item
							// should be repeated with if that data region
							// spans multiple pages.
							//The data region must be in the same
							//ReportItems collection as this ReportItem
							//(Since data regions are not allowed in page
							//headers/footers, this means RepeatWith will
							//be unusable in page headers/footers).
							//Not allowed if this report item is a data
							//region, subreport or rectangle that contains a
							//data region or subreport.
		Custom _Custom;		// Custom information to be handed to a report
							//  output component.
		string _DataElementName;	//The name to use for the data element/attribute
							// for this report item.
							// Default: Name of the report item
		DataElementOutputEnum _DataElementOutput;	// should item appear in data rendering?

		TableCell _TC;		// TableCell- if part of a Table
		List<ReportItem> _YParents;	// calculated: when calculating the y position these are the items above it
		bool _InMatrix;		// true if reportitem is in a matrix
		internal ReportItem(ReportDefn r, ReportLink p, XmlNode xNode) : base(r, p)
		{
			_Name=null;
			_Style=null;
			_Action=null;
			_Top=null;
			_Left=null;
			_Height=null;
			_Width=null;
			_ZIndex=0;
			_Visibility=null;
			_ToolTip=null;
			_Label=null;
			_LinkToChild=null;
			_Bookmark=null;
			_RepeatWith=null;
			_Custom=null;
			_DataElementName=null;
			_DataElementOutput=DataElementOutputEnum.Auto;
			// Run thru the attributes
			foreach(XmlAttribute xAttr in xNode.Attributes)
			{
				switch (xAttr.Name.ToLowerInvariant())
				{
					case "name":
						_Name = new Name(xAttr.Value);
						break;
				}
			}
		}

		internal bool ReportItemElement(XmlNode xNodeLoop)
		{
			switch (xNodeLoop.Name.ToLowerInvariant())
			{
				case "style":
					_Style = new Style(OwnerReport, this, xNodeLoop);
					break;
				case "action":
					_Action = new Action(OwnerReport, this, xNodeLoop);
					break;
				case "actioninfo":		// RDL 2008+: ActionInfo/Actions/Action; the first is the one a click follows
					if (FirstAction(xNodeLoop) is XmlNode first)
						_Action = new Action(OwnerReport, this, first);
					break;
				case "top":
					_Top = new RSize(OwnerReport, xNodeLoop);
					break;
				case "left":
					_Left = new RSize(OwnerReport, xNodeLoop);
					break;
				case "height":
					_Height = new RSize(OwnerReport, xNodeLoop);
					break;
				case "width":
					_Width = new RSize(OwnerReport, xNodeLoop);
					break;
				case "zindex":
					_ZIndex = XmlUtil.Integer(xNodeLoop.InnerText);
					break;
				case "visibility":
					_Visibility = new Visibility(OwnerReport, this, xNodeLoop);
					break;
				case "tooltip":
					_ToolTip = new Expression(OwnerReport, this, xNodeLoop, ExpressionType.String);
					break;
				case "pagename":
					_PageName = new Expression(OwnerReport, this, xNodeLoop, ExpressionType.String);
					break;
				case "label":
				case "documentmaplabel":	// RDL 2008+ name for Label
					_Label = new Expression(OwnerReport, this, xNodeLoop, ExpressionType.Variant);
					break;
				case "linktochild":
					_LinkToChild = xNodeLoop.InnerText;
					break;
				case "bookmark":
					_Bookmark = new Expression(OwnerReport, this, xNodeLoop, ExpressionType.String);
					break;
				case "repeatwith":
					_RepeatWith = xNodeLoop.InnerText;
					break;
				case "custom":
					_Custom = new Custom(OwnerReport, this, xNodeLoop);
					break;
				case "dataelementname":
					_DataElementName = xNodeLoop.InnerText;
					break;
				case "dataelementoutput":
					_DataElementOutput = Majorsilence.Reporting.Rdl.DataElementOutput.GetStyle(xNodeLoop.InnerText, OwnerReport.rl);
					break;
                case "rd:defaultname":
                    break;      // MS tag: we don't use but don't want to generate a warning
				default:  
					return false;	// Not a report item element
			}
			return true;
		}

		// Handle parsing of function in final pass
		async override internal Task FinalPass()
		{
			if (_Style != null)
                await _Style.FinalPass().ConfigureAwait(false);
			if (_Action != null)
                await _Action.FinalPass().ConfigureAwait(false);
			if (_Visibility != null)
                await _Visibility.FinalPass().ConfigureAwait(false);
			HiddenByPageLater = _Visibility != null && _Visibility.ReadsPageGlobals && !InPageHeaderOrFooter();
			if (_ToolTip != null)
                await _ToolTip.FinalPass().ConfigureAwait(false);
			if (_Label != null)
                await _Label.FinalPass().ConfigureAwait(false);
			if (_PageName != null)
				await _PageName.FinalPass().ConfigureAwait(false);
			if (_Bookmark != null)
                await _Bookmark.FinalPass().ConfigureAwait(false);
			if (_Custom != null)
                await _Custom.FinalPass().ConfigureAwait(false);

			if (Parent.Parent is TableCell)	// This is part of a table
			{
				_TC = Parent.Parent as TableCell;
			}
			else
			{
				_TC = null;
			}

			// Determine if ReportItem is defined inside of a Matrix
			_InMatrix = false;
			for (ReportLink rl = this.Parent; rl != null; rl = rl.Parent)
			{
				if (rl is Matrix)
				{
					_InMatrix = true;
					break;
				}
				if (rl is Table || rl is List || rl is Chart)
					break;
			}

			return;
		}

		internal void PositioningFinalPass(int i, List<ReportItem> items)
		{
			if (items.Count == 1 || i==0)		// Nothing to do if only one item in list or 1st item in list
				return;

		    int x = this.Left == null? 0: this.Left.Size;
			int w = PositioningWidth(this);
			int right = x + w;
			int y = (this.Top == null? 0: this.Top.Size);
            if (this is Line)
            {   // normalize the width
                if (w < 0)
                {
                    x -= w;
                    w = -w;
                }
            }

            this._YParents = new List<ReportItem>();
            int maxParents = 100;               // heuristic to limit size of parents; otherwise processing in
                                                //   extreme cases can blow up
            for (int ti = i-1; ti >= 0 && maxParents > 0; ti--)
			{
                ReportItem ri = items[ti];

				int xw = ri.Left == null? 0: ri.Left.Size;
				int w2 = PositioningWidth(ri);
                if (ri is Line)
                {   // normalize the width
                    if (w2 < 0)
                    {
                        xw -= w2;
                        w2 = -w2;
                    }
                }
                if (ri.Height == null) // if height not specified don't use to reposition
                    continue;
                // A missing Top is 0, as RDL has it: designers leave it out for an item at the top,
                // and such an item still pushes down what is below it when it grows.
                int riTop = ri.Top == null ? 0 : ri.Top.Size;
                if (y < riTop + ri.Height.Size)
                    continue;
                _YParents.Add(ri);		// X coordinate overlap
                maxParents--;
                if (xw <= x && xw + w2 >= x + w &&       // if item above completely covers the report item then it will be pushed down first
                    maxParents > 30)                      //   and we haven't already set the maxParents.   
                    maxParents=30;                        //   just add a few more if necessary 
            }
            //foreach (ReportItem ri in items)
            //{
            //    if (ri == this)
            //        break;

            //    int xw = ri.Left == null ? 0 : ri.Left.Size;
            //    int w2 = PositioningWidth(ri);
            //    if (ri is Line)
            //    {   // normalize the width
            //        if (w2 < 0)
            //        {
            //            xw -= w2;
            //            w2 = -w2;
            //        }
            //    }
            //    //if (xw > right || x > xw + w2)                    // this allows items to be repositioned only based on what's above them
            //    //    continue;
            //    if (ri.Height == null || ri.Top == null)          // if position/height not specified don't use to reposition
            //        continue;
            //    if (y < ri.Top.Size + ri.Height.Size)
            //        continue;
            //    _YParents.Add(ri);		// X coordinate overlap
            //}

			// Reduce the overhead
			if (this._YParents.Count == 0)
				this._YParents = null;
			else
                this._YParents.TrimExcess();

			return;
		}

		int PositioningWidth(ReportItem ri)
		{
			int w;
			if (ri.Width == null)
			{
				if (ri is Table)
				{
					Table t = ri as Table;
					w = t.WidthInUnits;
				}
				else
					w = int.MaxValue/2;	// MaxValue/2 is just meant to be a large number (but won't overflow when adding in the x)
			}
			else
				w = ri.Width.Size;

			return w;
		}

        internal virtual Task Run(IPresent ip, Row row)
        {
            return Task.CompletedTask;
        }

        virtual internal Task RunPage(Pages pgs, Row row)
        {
            return Task.CompletedTask;
        }

        internal bool IsTableOrMatrixCell(Report rpt)
		{
			WorkClass wc = GetWC(rpt);
			return (_TC != null || wc.MC != null || this._InMatrix);
		}

		internal Name Name
		{
			get { return  _Name; }
			set {  _Name = value; }
		}

		internal Style Style
		{
			get { return  _Style; }
			set {  _Style = value; }
		}

		internal Action Action
		{
			get { return  _Action; }
			set {  _Action = value; }
		}

		internal RSize Top
		{
			get { return  _Top; }
			set {  _Top = value; }
		}

		internal RSize Left
		{
			get { return  _Left; }
			set {  _Left = value; }
		}

		internal float LeftCalc(Report rpt)
		{
			WorkClass wc = GetWC(rpt);
			if (_TC != null || wc.MC != null || _Left == null)
				return 0;
			else
				return _Left.Points;
		}

		internal float GetOffsetCalc(Report rpt)
		{
			WorkClass wc = GetWC(rpt);
			float x;
			if (this._TC != null)		
			{	// must be part of a table
				Table t = _TC.OwnerTable;
				int colindex = _TC.ColIndex;

				TableColumn tc;
				tc = (TableColumn) (t.TableColumns.Items[colindex]);
				x = tc.GetXPosition(rpt);
			}
			else if (wc.MC != null)
			{	// must be part of a matrix
				x = wc.MC.XPosition;
			}
			else
			{
				ReportItems ris = this.Parent as ReportItems;
				x = ris.GetXOffset(rpt);
			}
			
			return x;
		}

		internal RSize Height
		{
			get { return  _Height; }
			set {  _Height = value; }
		}

		// routine returns the height; If not specified go up the owner chain
		//   to find an appropriate containing object
		internal float HeightOrOwnerHeight
		{
			get
			{
				if (_Height != null)
					return _Height.Points;

				float yloc = this.Top == null? 0: this.Top.Points;

				for (ReportLink rl = this.Parent; rl != null; rl = rl.Parent)
				{
					if (rl is ReportItem)
					{
						ReportItem ri = rl as ReportItem;
						if (ri.Height != null)
							return ri.Height.Points - yloc;
						continue;
					}
					if (rl is PageHeader)
					{
						PageHeader ph = rl as PageHeader;
						if (ph.Height != null)
							return ph.Height.Points - yloc;
						continue;
					}
					if (rl is PageFooter)
					{
						PageFooter pf = rl as PageFooter;
						if (pf.Height != null)
							return pf.Height.Points - yloc;
						continue;
					}
					if (rl is TableRow)
					{
						TableRow tr = rl as TableRow;
						if (tr.Height != null)
							return tr.Height.Points - yloc;
						continue;
					}
					if (rl is MatrixRow)
					{
						MatrixRow mr = rl as MatrixRow;
						if (mr.Height != null)
							return mr.Height.Points - yloc;
						continue;
					}
					if (rl is Body)
					{
						Body b = rl as Body;
						if (b.Height != null)
							return b.Height.Points - yloc;
						continue;
					}
				}
				return OwnerReport.PageHeight.Points;
			}
		}
		
		/// <summary>
		/// A body item whose Hidden reads the page number or the page count ("on the last page
		/// only", say). Neither is known while the body is laid out, so the item is drawn where
		/// it belongs and taken off its page afterwards if it is hidden there
		/// (Pages.RunHiddenByPage). It keeps its room either way.
		/// </summary>
		internal bool HiddenByPageLater { get; private set; }

		internal async Task<bool> IsHidden(Report rpt, Row r)
		{
			if (this._Visibility == null)
				return false;
			return await _Visibility.IsHidden(rpt, r).ConfigureAwait(false);
		}

		// True when a Run()-based render (HTML, XML, CSV) should leave the item out. Its own
		// Hidden says so, except when it names a ToggleItem: those renders cannot open a toggle,
		// so the item stays and is written out as it stands.
		internal async Task<bool> IsHiddenForRun(Report rpt, Row r)
		{
			if (!await IsHidden(rpt, r).ConfigureAwait(false))
				return false;
			return Visibility?.ToggleItem == null;
		}

		// The row a data region's own Visibility is evaluated with: the first of the rows it
		// shows, so CountRows() and RowNumber() in Hidden see the region's filtered rows.
		internal virtual Row FirstRowForHidden(Report rpt, Row row)
		{
			return row;
		}

		// Load a data region's rows when its Visibility is evaluated before its own layout
		// (a toggle textbox toggling a region that comes later on the page).
		internal virtual Task PrepareForHidden(Report rpt, Row row)
		{
			return Task.CompletedTask;
		}

		internal void SetPageLeft(Report rpt)
		{
			if (this._TC != null)		
			{	// must be part of a table
				Table t = _TC.OwnerTable;
				int colindex = _TC.ColIndex;
				TableColumn tc = (TableColumn) (t.TableColumns.Items[colindex]);
				Left = new RSize(OwnerReport, tc.GetXPosition(rpt).ToString() + "pt");
			}
			else if (Left == null)
				Left = new RSize(OwnerReport, "0pt");
		}

		internal async Task SetPagePositionAndStyle(Report rpt, PageItem pi, Row row)
		{
			WorkClass wc = GetWC(rpt);
			pi.X = GetOffsetCalc(rpt) + LeftCalc(rpt);
			if (this._TC != null)		
			{	// must be part of a table
				Table t = _TC.OwnerTable;
				int colindex = _TC.ColIndex;

				// Calculate width: add up all columns within the column span
				float width=0;
				TableColumn tc;
				for (int ci=colindex; ci < colindex + _TC.ColSpan; ci++)
				{
					tc = (TableColumn) (t.TableColumns.Items[ci]);
					width += tc.Width.Points;
				}
				pi.W = width;
				pi.Y = 0;

				pi.H = _TC.HeightCalc(rpt);	// cached; note tr.HeightOfRow must already be called on the row(s)
			}
			else if (wc.MC != null)
			{	// must be part of a matrix
				pi.W = wc.MC.Width;
				pi.Y = 0;
				pi.H = wc.MC.Height;
			}
            else if (pi is PageLine)
            {   // don't really handle if line is part of table???  TODO
                PageLine pl = (PageLine) pi;
                if (Top != null)
                    pl.Y = this.Gap(rpt);		 //  y will get adjusted when pageitem added to page
                float y2 = pl.Y;
                if (Height != null)
                    y2 += Height.Points;
                pl.Y2 = y2;
                pl.X2 = pl.X;
                if (Width != null)
                    pl.X2 += Width.Points;
            }
            else
            {	// not part of a table or matrix
                if (Top != null)
                    pi.Y = this.Gap(rpt);		 //  y will get adjusted when pageitem added to page
                if (Height != null)
                    pi.H = Height.Points;
                else
                    pi.H = this.HeightOrOwnerHeight;
                if (Width != null)
                    pi.W = Width.Points;
                else
                    pi.W = this.WidthOrOwnerWidth(rpt);
            }
			if (Style != null)
				pi.SI = await Style.GetStyleInfoShared(rpt, row).ConfigureAwait(false);   // shared when constant: copy before changing it
			else
			{
				// An item with no Style gets the defaults for everything: one instance per item and report, shared
				// by its rows (nothing changes it in place; see Textbox.RunPage and Chart.RunPage_Bitmap).
				WorkClass defaultWc = GetWC(rpt);
				pi.SI = defaultWc.DefaultStyle ??= new StyleInfo();
			}

            pi.ZIndex = DrawnZIndex(rpt);

			// Catch any action needed
			if (this._Action != null)
			{
				pi.BookmarkLink = await _Action.BookmarkLinkValue(rpt, row).ConfigureAwait(false);
				pi.HyperLink = await _Action.HyperLinkValue(rpt, row).ConfigureAwait(false);
				if (_Action.Drill != null)
					pi.DrillthroughLink = await _Action.Drill.LinkValue(rpt, row, false).ConfigureAwait(false);
			}

            if (this._Bookmark != null)
                pi.Bookmark = await _Bookmark.EvaluateString(rpt, row).ConfigureAwait(false);

			if (this._ToolTip != null)
				pi.Tooltip = await _ToolTip.EvaluateString(rpt, row).ConfigureAwait(false);

			// A container's label is the start of what it holds (BeginDocumentMap), not of its own box.
			if (_Label != null && !IsDocumentMapContainer && !InPageHeaderOrFooter())
				pi.AddDocumentMapLabel(await _Label.EvaluateString(rpt, row).ConfigureAwait(false), rpt.DocumentMapDepth);
		}

		// Whether the item holds others that nest beneath its document-map label: a rectangle,
		// list, table, matrix or subreport. Its label points at the first item drawn inside it.
		internal virtual bool IsDocumentMapContainer => false;

		// Starts a container's document-map scope; pass what it returns to EndDocumentMap once
		// the items inside it are laid out.
		internal async Task<int> BeginDocumentMap(Report rpt, Row row)
		{
			if (_Label == null || InPageHeaderOrFooter())
				return -1;
			return rpt.BeginDocumentMapScope(await _Label.EvaluateString(rpt, row).ConfigureAwait(false));
		}

		internal static void EndDocumentMap(Report rpt, int token) => rpt.EndDocumentMapScope(token);

		internal MatrixCellEntry GetMC(Report rpt)
		{
			WorkClass wc = GetWC(rpt);
			return wc.MC;
		}

		internal void SetMC(Report rpt, MatrixCellEntry mce)
		{
			WorkClass wc = GetWC(rpt);
			wc.MC = mce;
		}

		internal RSize Width
		{
			get { return  _Width; }
			set {  _Width = value; }
		}

		internal float WidthOrOwnerWidth(Report rpt)
		{
			if (_Width != null)
				return _Width.Points;
			float xloc = this.LeftCalc(rpt);

			for (ReportLink rl = this.Parent; rl != null; rl = rl.Parent)
			{
				if (rl is ReportItem)
				{
					ReportItem ri = rl as ReportItem;
					if (ri.Width != null)
						return ri.Width.Points - xloc;
					continue;
				}
				if (rl is PageHeader ||
					rl is PageFooter)
				{
					float bodyWidth = OwnerReport.Width.Points - xloc;
					if (bodyWidth > 0)
						return bodyWidth;
					float pageWidth = OwnerReport.PageWidth.Points - OwnerReport.LeftMargin.Points
						- OwnerReport.RightMargin.Points - xloc;
					return Math.Max(0, pageWidth);
				}
				if (rl is Body)
				{
					return OwnerReport.Width.Points - xloc;
				}
			}

			return OwnerReport.Width.Points - xloc;
		}

		// The width in points the item is laid out at, as SetPagePositionAndStyle sets it.
		internal float WidthPoints(Report rpt)
		{
			if (this._TC != null)
			{	// part of a table: its columns' width
				Table t = _TC.OwnerTable;
				float width = 0;
				for (int ci = _TC.ColIndex; ci < _TC.ColIndex + _TC.ColSpan; ci++)
					width += ((TableColumn) t.TableColumns.Items[ci]).Width.Points;
				return width;
			}
			WorkClass wc = GetWC(rpt);
			if (wc.MC != null)
				return wc.MC.Width;
			return Width != null ? Width.Points : WidthOrOwnerWidth(rpt);
		}

		internal int WidthCalc(Report rpt, Graphics g)
		{
			WorkClass wc = GetWC(rpt);
			int width;
			if (this._TC != null)
			{	// must be part of a table
				Table t = _TC.OwnerTable;
				int colindex = _TC.ColIndex;

				// Calculate width: add up all columns within the column span
				width=0;
				TableColumn tc;
				for (int ci=colindex; ci < colindex + _TC.ColSpan; ci++)
				{
					tc = (TableColumn) (t.TableColumns.Items[ci]);
					width += tc.Width.PixelsX;
				}
			}
			else if (wc.MC != null)
			{	// must be part of a matrix
				width = g==null? RSize.PixelsFromPoints(wc.MC.Width): RSize.PixelsFromPoints(g, wc.MC.Width);
			}
			else
			{	// not part of a table or matrix
				if (Width != null)
					width = Width.PixelsX;
				else
					width = RSize.PixelsFromPoints(WidthOrOwnerWidth(rpt));
			}
			return width;
		}

		internal Page RunPageNew(Pages pgs, Page p)
		{
			if (p.IsEmpty())			// if the page is empty it won't help to create another one
				return p;

			// Do we need a new page or have should we fill out more body columns
			Body b = OwnerReport.Body;
			int ccol = b.IncrCurrentColumn(pgs.Report);	// bump to next column

			float top = OwnerReport.TopOfPage;	// calc top of page

			if (ccol < b.Columns && !b.AcrossThenDown)
			{		// Stay on same page but move to new column
				p.XOffset = 
					((OwnerReport.Width.Points + b.ColumnSpacing.Points) * ccol);
				// Level with the first column where the table started on this page, below what is
				// above it in the body, when the report asks for it (ReportDefn.ColumnsStartLevel).
				p.YOffset = OwnerReport.ColumnsStartLevel && !float.IsNaN(p.ColumnTop) ? p.ColumnTop : top;
				p.SetEmpty();			// consider this page empty
			}
			else
			{		// Go to new page
				b.SetCurrentColumn(pgs.Report, 0);
				pgs.NextOrNew();
				p = pgs.CurrentPage;
				p.YOffset = top;
				p.XOffset = 0;
			}

			return p;
		}
		
		/// <summary>
		/// Updates the current page and location based on the ReportItems 
		/// that are above it in the report.
		/// </summary>
		/// <param name="pgs"></param>
		internal void SetPagePositionBegin(Pages pgs)
		{
			if (IsPlacedAtPageTop(pgs.Report))
				return;
			// Update the current page
			if (this._YParents != null)
			{	
				ReportItem saveri=GetReportItemAbove(pgs.Report);
				if (saveri != null)
				{
					WorkClass wc = saveri.GetWC(pgs.Report);
					pgs.CurrentPage = wc.CurrentPage;
					pgs.CurrentPage.YOffset = wc.BottomPosition;
				}
			}
			else if (this.Parent.Parent is PageHeader)
			{
				pgs.CurrentPage.YOffset = OwnerReport.TopMargin.Points;

			}
			else if (this.Parent.Parent is PageFooter)
			{
				pgs.CurrentPage.YOffset = OwnerReport.PageHeight.Points 
					- OwnerReport.BottomMargin.Points
					- OwnerReport.PageFooter.Height.Points;
			}
			else if (!(this.Parent.Parent is Body))
			{	// if not body then we don't need to do anything
			}
			else if (this.OwnerReport.Subreport != null)
			{
				//				pgs.CurrentPage = this.OwnerReport.Subreport.FirstPage;
				//				pgs.CurrentPage.YOffset = top;
			}
			else
			{
				pgs.CurrentPage =  pgs.FirstPage;	// if nothing above it (in body) then it goes on first page
				pgs.CurrentPage.YOffset = OwnerReport.TopOfPage;
			}

			return;
		}

		// Carries where this item ended over to another page, for what is placed below it there.
		internal void MovePosition(Report rpt, Page page, float shift)
		{
			WorkClass wc = GetWC(rpt);
			if (wc == null || float.IsNaN(wc.BottomPosition))
				return;
			wc.CurrentPage = page;
			wc.BottomPosition += shift;
		}

		internal void SetPagePositionEnd(Pages pgs, float pos)
		{
			if (_TC != null || _InMatrix)			// don't mess with page if part of a table or in a matrix
				return;
			WorkClass wc = GetWC(pgs.Report);
			wc.CurrentPage = pgs.CurrentPage;
			wc.BottomPosition = pos;
		}

		// The page and bottom this item ended at, when it recorded them.
		internal bool TryGetPagePlacement(Report rpt, out Page page, out float bottom)
		{
			WorkClass wc = rpt == null ? null : rpt.Cache.Get(this, "riwc") as WorkClass;
			if (wc == null || wc.CurrentPage == null || float.IsNaN(wc.BottomPosition))
			{
				page = null;
				bottom = 0;
				return false;
			}
			page = wc.CurrentPage;
			bottom = wc.BottomPosition;
			return true;
		}

		// A hidden item keeps its place: the items below it are placed from the bottom it would
		// have had. Its position is relative to the page's offset, which only adding an item to
		// the page applies, so the offset is added here. Without it the items placed below a
		// hidden one lost the offset - the page's top margin, or the top of the rectangle or list
		// row holding them - and printed that much too high.
		internal void SetPagePositionEndHidden(Pages pgs, float pos)
		{
			SetPagePositionEnd(pgs, pgs.CurrentPage.YOffset + pos);
		}

		/// <summary>
		/// Calculates the runtime y position of the object based on the height of objects 
		/// above it vertically.
		/// </summary>
		internal float Gap(Report rpt)
		{
			if (IsPlacedAtPageTop(rpt))
				return 0;
			float top = _Top == null? 0: _Top.Points;
			ReportItem saveri=GetReportItemAbove(rpt);
			if (saveri == null)
				return top;

			float gap = top;
            float s_top = saveri.Top == null ? 0 : saveri.Top.Points;
            float s_h = saveri.Height == null ? 0 : saveri.Height.Points;

            gap -= s_top;                   // the item above may have no Top: it is at 0
            if (top < s_top + s_h)          // do we have an overlap;
                gap = top - (s_top + s_h);    // yes; force overlap even when moving report item down
            else
                gap -= s_h;                   // no; move report item down just the gap between the items

			return gap;
		}

		/// <summary>
		/// Calculates the runtime y position of the object based on the height of objects 
		/// above it vertically.
		/// </summary>
		internal float RelativeY(Report rpt)
		{
			if (IsPlacedAtPageTop(rpt))
				return 0;
			float top = _Top == null? 0: _Top.Points;
			ReportItem saveri=GetReportItemAbove(rpt);
			if (saveri == null)
				return top;

			float gap = top;
			if (saveri.Top != null)
				gap -= saveri.Top.Points;
			if (saveri.Height != null)
				gap -= saveri.Height.Points;

			return gap;
		}

		private ReportItem GetReportItemAbove(Report rpt)
		{
			if (this._YParents == null)
				return null;

			float maxy=float.MinValue;
			ReportItem saveri=null;
			int pgno=0;

			foreach (ReportItem ri in this._YParents)
			{
				// ZIndex is drawing (paint) order only -- it says nothing about vertical layout,
				// so an item with a higher ZIndex than this one can still sit above it and push
				// it down when it grows. Filtering candidates by ZIndex here used to leave a
				// grower's follower at its design-time Top whenever the grower's ZIndex happened
				// to be the larger of the two.
				WorkClass wc = ri.GetWC(rpt);
				if (wc.BottomPosition.CompareTo(float.NaN) == 0 ||
					wc.CurrentPage == null ||
					pgno > wc.CurrentPage.PageNumber)
					continue;
				if (maxy < wc.BottomPosition || pgno < wc.CurrentPage.PageNumber)
				{
					pgno = wc.CurrentPage.PageNumber;
					maxy = wc.BottomPosition;
					saveri = ri;
				}
			}
			return saveri;
		}

		internal int ZIndex
		{
			get { return  _ZIndex; }
			set {  _ZIndex = value; }
		}

		// The ZIndex the item is drawn at. It is the only one in a table or matrix cell, so there it
		// has nothing to be in front of; a negative one puts it beneath the page (DrawingContainer).
		internal int DrawnZIndex(Report rpt)
			=> _ZIndex > 0 && (_TC != null || GetWC(rpt).MC != null) ? 0 : _ZIndex;

		internal Visibility Visibility
		{
			get { return  _Visibility; }
			set {  _Visibility = value; }
		}

		internal Expression ToolTip
		{
			get { return  _ToolTip; }
			set {  _ToolTip = value; }
		}

		internal async Task<string> ToolTipValue(Report rpt, Row r)
		{
			if (_ToolTip == null)
				return null;

			return await _ToolTip.EvaluateString(rpt, r).ConfigureAwait(false);
		}

		/// <summary>The first Action of a 2008 ActionInfo, or null.</summary>
		internal static XmlNode FirstAction(XmlNode actionInfo)
		{
			foreach (XmlNode actions in actionInfo.ChildNodes)
				if (actions.NodeType == XmlNodeType.Element && actions.LocalName == "Actions")
					foreach (XmlNode action in actions.ChildNodes)
						if (action.NodeType == XmlNodeType.Element && action.LocalName == "Action")
							return action;
			return null;
		}

		/// <summary>Names the page this item starts on, and those after it (PageName).</summary>
		internal async Task RunPageName(Pages pgs, Row row)
		{
			if (_PageName != null)
				pgs.SetPageName(await _PageName.EvaluateString(pgs.Report, row).ConfigureAwait(false));
		}

		internal Expression Label
		{
			get { return  _Label; }
			set {  _Label = value; }
		}

		internal string LinkToChild
		{
			get { return  _LinkToChild; }
			set {  _LinkToChild = value; }
		}

		internal Expression Bookmark
		{
			get { return  _Bookmark; }
			set {  _Bookmark = value; }
		}

		internal async Task<string> BookmarkValue(Report rpt, Row r)
		{
			if (_Bookmark == null)
				return null;

			return await _Bookmark.EvaluateString(rpt, r).ConfigureAwait(false);
		}

		internal TableCell TC
		{
			get {return _TC;}
		}

		internal string RepeatWith
		{
			get { return  _RepeatWith; }
			set {  _RepeatWith = value; }
		}

		internal Custom Custom
		{
			get { return  _Custom; }
			set {  _Custom = value; }
		}

		internal string DataElementName
		{
			get 
			{
				if (_DataElementName != null)
					return  _DataElementName; 
				else if (_Name != null)
					return _Name.Nm;
				else
					return null;
			}
			set {  _DataElementName = value; }
		}

        internal List<ReportItem> YParents
		{
			get { return this._YParents; }
		}

		// Whether a Textbox's value is a constant decides its Auto data element output. Finding that out is
		// async, so Textbox.FinalPass works it out once and the getter below reads the answer.
		internal bool ValueIsConstant;

		virtual internal DataElementOutputEnum DataElementOutput
		{
			get 
			{
				if (_DataElementOutput == DataElementOutputEnum.Auto)
				{
					if (this is Textbox)
					{
                        if (ValueIsConstant)
							return DataElementOutputEnum.NoOutput;
						else
							return DataElementOutputEnum.Output;
					}
					if (this is Rectangle)
						return DataElementOutputEnum.ContentsOnly;

					return DataElementOutputEnum.Output;
				}
				else
					return  _DataElementOutput; 
			}
			set {  _DataElementOutput = value; }
		}

        // In the body's own flow: directly in the body, or in rectangles that are (#709). Such an
        // item is paged by itself, as the body's items are; a rectangle there does not move to
        // the next page with what it holds, so an item in it that stayed behind when the item
        // below it moved printed past the bottom of the page, under the footer. A rectangle in
        // a table cell, a list or a page header or footer is paged by what holds it, and the
        // items in it are not.
        internal bool IsInBody
        {
            get
            {
                object container = this.Parent.Parent;
                while (container is Rectangle rect)
                    container = rect.Parent.Parent;
                return container is Body;
            }
        }

        // Where an item began on its page, and what the page held then, so that a layout that ran
        // past the bottom can be taken off again and run at the top of the next page (KeepTogether).
        internal sealed class PagePlace
        {
            internal Page Page;
            internal float X, Y;
            internal Page.Contents Contents;
            internal string PageName, ReportPageName;
            internal int DocumentMapDepth;
            internal List<DocumentMapLabel> PendingDocumentMap;
        }

        internal static PagePlace MarkPlace(Pages pgs)
        {
            Page p = pgs.CurrentPage;
            var documentMap = pgs.Report.SnapshotDocumentMap();
            return new PagePlace
            {
                Page = p, X = p.XOffset, Y = p.YOffset, Contents = p.MarkContents(),
                PageName = p.PageName, ReportPageName = pgs.Report.PageName,
                DocumentMapDepth = documentMap.Depth, PendingDocumentMap = documentMap.Pending
            };
        }

        internal static void ReturnToPlace(Pages pgs, PagePlace place)
        {
            while (pgs.LastPage != place.Page)
                pgs.RemoveLastPage();
            pgs.CurrentPage = place.Page;
            place.Page.RemoveContentsAfter(place.Contents);
            place.Page.XOffset = place.X;
            place.Page.YOffset = place.Y;
            place.Page.PageName = place.PageName;
			pgs.Report.PageName = place.ReportPageName;
			pgs.Report.RestoreDocumentMap(place.DocumentMapDepth, place.PendingDocumentMap);
			pgs.Report.ResetTextboxValues();
        }

        // Whether an item that ran on a page starts its own next page at the top: taken back and
        // moved for KeepTogether.
        internal void StartNextPageAtTop(Pages pgs)
        {
            if (OwnerReport?.Body != null)
                OwnerReport.Body.SetCurrentColumn(pgs.Report, 0);
            pgs.NextOrNew();
            pgs.CurrentPage.YOffset = OwnerReport.TopOfPage;
            pgs.CurrentPage.XOffset = 0;
        }

        // A kept-together item that was taken back to its first page is run again at the top of
        // the next one: its own Top is ignored, it starts at the page's top (KeepTogether).
        // Held per report so concurrent renders of one parsed definition do not see each other.
        internal bool IsPlacedAtPageTop(Report rpt)
        {
            return rpt != null && GetWC(rpt).PlacedAtPageTop;
        }

        internal void SetPlacedAtPageTop(Report rpt, bool value)
        {
            if (rpt != null)
                GetWC(rpt).PlacedAtPageTop = value;
        }

        // Whether an item in the body's flow that runs past the bottom of the page moves to the
        // next one. Not from an empty page, where it would print no higher. Nor, in a rectangle,
        // when it already prints where the next page would put it: in a rectangle that starts
        // the page, which put its own box there first, so the page is not empty.
        internal bool BreaksPageToFit(Pages pgs, float y, float h)
        {
            Page p = pgs.CurrentPage;
            if (!IsInBody || p.YOffset + y + h < pgs.BottomOfPage || p.IsEmpty())
                return false;
            if (this.Parent.Parent is Body)
                return true;
            float topOnNextPage = OwnerReport.TopOfPage + (this._YParents != null ? 0 : y);
            return p.YOffset + y > topOnNextPage;
        }

		private WorkClass GetWC(Report rpt)
		{
			if (rpt == null)	
				return new WorkClass();

			WorkClass wc = rpt.Cache.Get(this, "riwc") as WorkClass;
			if (wc == null)
			{
				wc = new WorkClass();
				rpt.Cache.Add(this, "riwc", wc);
			}
			return wc;
		}

		internal virtual void RemoveWC(Report rpt)
		{
			rpt.Cache.Remove(this, "riwc");
		}

		internal class WorkClass
		{
			internal MatrixCellEntry MC;	// matrix cell entry
			internal float BottomPosition;	// used when calculating position of objects below this one.
											// this must be initialized by the inheriting class.
			internal Page CurrentPage;		// the page this reportitem was last put on; 
			internal bool PlacedAtPageTop;	 // this report's keep-together item placed at the page top
			internal StyleInfo DefaultStyle;	// the style of every row when the item has no Style
			internal WorkClass()
			{
				MC=null;
				BottomPosition=float.NaN;
				CurrentPage=null;
			}
		}
		#region IComparable Members

		// Sort report items based on top down, left to right
		public int CompareTo(object obj)
		{
			ReportItem ri = obj as ReportItem;

			int t1 = this.Top == null? 0: this.Top.Size;
			int t2 = ri.Top == null? 0: ri.Top.Size;

			int rc = t1 - t2;
			if (rc != 0)
				return rc;

			int l1 = this.Left == null? 0: this.Left.Size;
			int l2 = ri.Left == null? 0: ri.Left.Size;

			return l1 - l2;
		}

		#endregion
	}
}
