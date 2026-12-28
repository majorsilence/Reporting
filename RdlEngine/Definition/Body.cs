

using System;
using System.Xml;
using System.IO;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// Body definition and processing.  Contains the elements of the report body.
	///</summary>
	[Serializable]
	internal class Body : ReportLink
	{
		ReportItems _ReportItems;		// The region that contains the elements of the report body
		RSize _Height;		// Height of the body
		int _Columns;		// Number of columns for the report
							// Default: 1. Min: 1. Max: 1000
		RSize _ColumnSpacing; // Size Spacing between each column in multi-column
							// output 	Default: 0.5 in
		Style _Style;		// Default style information for the body	
		
		internal Body(ReportDefn r, ReportLink p, XmlNode xNode) : base(r, p)
		{
			_ReportItems = null;
			_Height = null;
			_Columns = 1;
			_ColumnSpacing=null;
			_Style=null;

			// Loop thru all the child nodes
			foreach(XmlNode xNodeLoop in xNode.ChildNodes)
			{
				if (xNodeLoop.NodeType != XmlNodeType.Element)
					continue;
				switch (xNodeLoop.Name.ToLowerInvariant())
				{
					case "reportitems":
						_ReportItems = new ReportItems(r, this, xNodeLoop);	// need a class for this
						break;
					case "height":
						_Height = new RSize(r, xNodeLoop);
						break;
					case "columns":
						_Columns = XmlUtil.Integer(xNodeLoop.InnerText);
						break;
					case "columnspacing":
						_ColumnSpacing = new RSize(r, xNodeLoop);
						break;
					case "style":
						_Style = new Style(r, this, xNodeLoop);
						break;
					default:	
						// don't know this element - log it
						OwnerReport.rl.LogError(4, "Unknown Body element '" + xNodeLoop.Name + "' ignored.");
						break;
				}
			}
			if (_Height == null)
				OwnerReport.rl.LogError(8, "Body Height not specified.");
		}
		
		async override internal Task FinalPass()
		{
			if (_ReportItems != null)
				await _ReportItems.FinalPass().ConfigureAwait(false);
			if (_Style != null)
                await _Style.FinalPass().ConfigureAwait(false);
			return;
		}

		internal async Task Run(IPresent ip, Row row)
		{
			ip.BodyStart(this);

			if (_ReportItems != null)
                await _ReportItems.Run(ip, null).ConfigureAwait(false);	// not sure about the row here?

			ip.BodyEnd(this);
			return ;
		}

		internal async Task RunPage(Pages pgs)
		{
			if (OwnerReport.Subreport == null)
			{	// Only set bottom of pages when on top level report
				pgs.BottomOfPage = OwnerReport.BottomOfPage;
				pgs.CurrentPage.YOffset = OwnerReport.TopOfPage;
			}
			this.SetCurrentColumn(pgs.Report, 0);

			if (_ReportItems == null)
				return;

			if (_Style == null)
			{
                await _ReportItems.RunPage(pgs, null, OwnerReport.LeftMargin.Points).ConfigureAwait(false);
				return;
			}

			// SSRS draws the body's Style (BackgroundColor, Border) behind its items, as a
			// rectangle sized to the body's actual rendered extent - its design Height grown
			// to fit its contents, and split across pages when they run past the first one.
			// Rectangle.RunPage does the same for a report item that holds a Rectangle; here
			// it is reused for the top-level report's Body on every page, and (through
			// Subreport.RunPage calling this same method) for a subreport's.
			Page startPage = pgs.CurrentPage;
			int pageIndex = Rectangle.IndexOf(pgs, startPage);

			PageRectangle pr = new PageRectangle();
			pr.X = OwnerReport.LeftMargin.Points;
			pr.W = OwnerReport.Width.Points;
			pr.Y = 0;
			pr.H = _Height == null ? 0 : _Height.Points;
			pr.SI = await _Style.GetStyleInfoShared(pgs.Report, null).ConfigureAwait(false);

			startPage.AddObject(pr);

			var itemsBefore = new System.Collections.Generic.List<int>();
			for (int i = pageIndex; i < pgs.Count; i++)
				itemsBefore.Add(pgs[i].Count);

            await _ReportItems.RunPage(pgs, null, OwnerReport.LeftMargin.Points).ConfigureAwait(false);

			if (pgs.CurrentPage == startPage)
			{
				Rectangle.GrowToContents(startPage, itemsBefore[0], pr);
				ShrinkToContents(startPage, itemsBefore[0], pr);
			}
			else
				Rectangle.SplitAcrossPages(pgs, pageIndex, itemsBefore, pr);

			return ;
		}

		// SSRS keeps the space the design leaves below the body's lowest item, not the body's
		// designed Height (#628). When the items render shorter than designed - a hidden item,
		// a table with hidden rows - the body ends that much higher, and its border and
		// background with it. Hidden items still count for the designed bottom, as they do in
		// the design. Only ever shrinks: GrowToContents has already grown it to its items.
		private void ShrinkToContents(Page p, int firstContained, PageRectangle pr)
		{
			if (_Height == null)
				return;

			float designedLowest = 0;
			foreach (ReportItem ri in _ReportItems.Items)
			{
				float top = ri.Top == null ? 0 : ri.Top.Points;
				float height = ri.Height == null ? 0 : ri.Height.Points;
				designedLowest = Math.Max(designedLowest, Math.Max(top, top + height));
			}
			float spaceBelow = Math.Max(0, _Height.Points - designedLowest);

			float renderedBottom = pr.Y;
			for (int i = firstContained; i < p.Count; i++)
			{
				PageItem pi = p[i];
				if (pi == pr || p.IsBeneath(pi))
					continue;
				float itemBottom = pi is PageLine pl ? Math.Max(pl.Y, pl.Y2) : pi.Y + pi.H;
				renderedBottom = Math.Max(renderedBottom, itemBottom);
			}

			float bottom = renderedBottom + spaceBelow;
			if (bottom >= pr.Y + pr.H)
				return;
			pr.H = bottom - pr.Y;
			if (pr.SI.BackgroundImage != null)
				pr.SI.BackgroundImage.H = pr.H;
		}

		// The space the design leaves to the right of the body's items. SSRS keeps it, and not the
		// report's designed Width, as it does the space below them (ShrinkToContents): with columns
		// hidden or a list without rows the body is that much narrower, and a matrix that grows
		// pushes the space on ahead of it.
		internal float SpaceRightOfItems
		{
			get
			{
				if (OwnerReport.WidthAssumed)
					return 0;
				float width = OwnerReport.Width.Points;
				float right = 0;
				foreach (ReportItem ri in _ReportItems?.Items ?? new System.Collections.Generic.List<ReportItem>())
				{
					float left = ri.Left == null ? 0 : ri.Left.Points;
					if (ri is Table t)
					{
						foreach (TableColumn tc in t.TableColumns)
							left += tc.Width.Points;
						right = Math.Max(right, left);
					}
					else	// without a Width it takes the rest of the body's
						right = Math.Max(right, ri.Width == null ? width : left + ri.Width.Points);
				}
				return Math.Max(0, width - right);
			}
		}

		internal ReportItems ReportItems
		{
			get { return  _ReportItems; }
		}

		internal RSize Height
		{
			get { return  _Height; }
			set {  _Height = value; }
		}

		internal int Columns
		{
			get { return  _Columns; }
			set {  _Columns = value; }
		}

		/// <summary>
		/// The body's columns are filled across then down (ReportDefn.ColumnsAcrossThenDown): a table's
		/// detail records go one to a column along a line, and a full page starts a new page, not a new
		/// column.
		/// </summary>
		internal bool AcrossThenDown => _Columns > 1 && OwnerReport.ColumnsAcrossThenDown;

		internal int GetCurrentColumn(Report rpt)
		{
			OInt cc = rpt.Cache.Get(this, "currentcolumn") as OInt;
			return cc == null? 0: cc.i;
		}

		internal int IncrCurrentColumn(Report rpt)
		{
			OInt cc = rpt.Cache.Get(this, "currentcolumn") as OInt;
			if (cc == null)
			{
				SetCurrentColumn(rpt, 0);
				cc = rpt.Cache.Get(this, "currentcolumn") as OInt;
			}
			cc.i++;
			return cc.i;
		}

		internal void SetCurrentColumn(Report rpt, int col)
		{
			OInt cc = rpt.Cache.Get(this, "currentcolumn") as OInt;
			if (cc == null)
				rpt.Cache.AddReplace(this, "currentcolumn", new OInt(col));
			else
				cc.i = col;
		}

		internal RSize ColumnSpacing
		{
			get 
			{
				if (_ColumnSpacing == null)
					_ColumnSpacing = new RSize(this.OwnerReport, ".5 in");

				return  _ColumnSpacing; 
			}
			set {  _ColumnSpacing = value; }
		}

		internal Style Style
		{
			get { return  _Style; }
			set {  _Style = value; }
		}

        internal void RemoveWC(Report rpt)
        {
            if (_ReportItems == null)
                return;

            foreach (ReportItem ri in this._ReportItems.Items)
            {
                ri.RemoveWC(rpt);
            }
        }
    }
}
