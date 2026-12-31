

using System;
using System.Xml;
using System.Collections.Generic;
using System.Threading.Tasks;

using Majorsilence.Forms.Drawing;
using System.Drawing;  // value types (Color, Point, Size, Rectangle, ...) come from System.Drawing.Primitives

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// Represents the report item for a List (i.e. absolute positioning)
	///</summary>
	[Serializable]
	internal class List : DataRegion
	{
		Grouping _Grouping;		//The expressions to group the data by
								// Required if there are any DataRegions
								// contained within this List
		Sorting _Sorting;		// The expressions to sort the repeated list regions by
		Variables _Variables;	// RDL 2008+ variables of the list's details group
		ReportItems _ReportItems;	// The elements of the list layout
		string _DataInstanceName;	// The name to use for the data element for the
								// each instance of this list. Ignored if there is a
								// grouping for the list.
								// Default: "Item"
		DataInstanceElementOutputEnum _DataInstanceElementOutput;
							// Indicates whether the list instances should
							// appear in a data rendering. Ignored if there is
							// a grouping for the list.  Default: output
		bool _CanGrow;			// indicates that row height can increase in size
		List<Textbox> _GrowList;	// list of TextBox's that need to be checked for growth

		internal List(ReportDefn r, ReportLink p, XmlNode xNode):base(r,p,xNode)
		{
			_Grouping=null;
			_Sorting=null;
			_Variables=null;
			_ReportItems=null;
			_DataInstanceName="Item";
			_DataInstanceElementOutput=DataInstanceElementOutputEnum.Output;

			// Loop thru all the child nodes
			foreach(XmlNode xNodeLoop in xNode.ChildNodes)
			{
				if (xNodeLoop.NodeType != XmlNodeType.Element)
					continue;
				switch (xNodeLoop.Name.ToLowerInvariant())
				{
					case "grouping":
						_Grouping = new Grouping(r, this, xNodeLoop);
						break;
					case "sorting":
						_Sorting = new Sorting(r, this, xNodeLoop);
						break;
					case "variables":
						_Variables = new Variables(r, this, xNodeLoop);
						break;
					case "reportitems":
						_ReportItems = new ReportItems(r, this, xNodeLoop);
						break;
					case "datainstancename":
						_DataInstanceName = xNodeLoop.InnerText;
						break;
					case "datainstanceelementoutput":
						_DataInstanceElementOutput = Majorsilence.Reporting.Rdl.DataInstanceElementOutput.GetStyle(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					default:	
						if (DataRegionElement(xNodeLoop))	// try at DataRegion level
							break;
						// don't know this element - log it
						OwnerReport.rl.LogError(4, "Unknown List element '" + xNodeLoop.Name + "' ignored.");
						break;
				}
			}
			DataRegionFinish();			// Tidy up the DataRegion
		}

		async override internal Task FinalPass()
		{
            await base.FinalPass().ConfigureAwait(false);

			if (_Grouping != null)
                await _Grouping.FinalPass().ConfigureAwait(false);
			if (_Sorting != null)
                await _Sorting.FinalPass().ConfigureAwait(false);
			if (_Variables != null)
                await _Variables.FinalPass().ConfigureAwait(false);
			if (_ReportItems != null)
                await _ReportItems.FinalPass().ConfigureAwait(false);

			// determine if the size is dynamic depending on any of its
			//   contained textbox have cangrow true
			if (ReportItems == null)	// no report items in List region
				return;

			foreach (ReportItem ri in this.ReportItems.Items)
			{
				if (!(ri is Textbox tb))
					continue;
				if (tb.CanGrow)
				{
					if (this._GrowList == null)
                        _GrowList = new List<Textbox>();
					_GrowList.Add(tb);
					_CanGrow = true;
				}
			}

			if (_CanGrow)				// shrink down the resulting list
                _GrowList.TrimExcess();

			return;
		}

		async override internal Task Run(IPresent ip, Row row)
		{
			Report r = ip.Report();
			WorkClass wc = GetValue(r);
			wc.Data = await GetFilteredData(r, row).ConfigureAwait(false);

			if (await IsHiddenForRun(r, row).ConfigureAwait(false))
			{
				RemoveValue(r);
				return;
			}

			if (!await AnyRows(ip, wc.Data).ConfigureAwait(false))		// if no rows return
				return;                 //   nothing left to do

            await RunSetGrouping(r, wc).ConfigureAwait(false);

            await base.Run(ip, row).ConfigureAwait(false);

			if (!await ip.ListStart(this, row).ConfigureAwait(false))	
				return;                         // renderer doesn't want to continue

            await RunGroups(ip, wc, wc.Groups).ConfigureAwait(false);

            await ip.ListEnd(this, row).ConfigureAwait(false);
			RemoveValue(r);
		}

		internal override bool IsDocumentMapContainer => true;

		async override internal Task RunPage(Pages pgs, Row row)
		{
			int documentMap = await BeginDocumentMap(pgs.Report, row).ConfigureAwait(false);
			LayoutBlock around = pgs.BeginBlock(LayoutBlock.BlockKind.Items, KeepTogether);
			try
			{
				await RunPageContents(pgs, row).ConfigureAwait(false);
			}
			finally
			{
				pgs.CurrentBlock = around;
				EndDocumentMap(pgs.Report, documentMap);
			}
		}

		internal override Row FirstRowForHidden(Report rpt, Row row)
		{
			WorkClass wc = GetValue(rpt);
			return wc.Data?.Data != null && wc.Data.Data.Count > 0 ? wc.Data.Data[0] : null;
		}

		internal override async Task PrepareForHidden(Report rpt, Row row)
		{
			WorkClass wc = GetValue(rpt);
			if (wc.Data == null)
				wc.Data = await GetFilteredData(rpt, row).ConfigureAwait(false);
		}

		private async Task RunPageContents(Pages pgs, Row row)
		{
			Report r = pgs.Report;
			if (await IsHidden(r, row).ConfigureAwait(false))
			{
				SetPagePositionBegin(pgs);
				SetPagePositionEndHidden(pgs, RelativeY(r));
				RemoveValue(r);
				return;
			}

            if (!(KeepTogether && Parent?.Parent is Body))
            {
                await RunPageOnce(pgs, row).ConfigureAwait(false);
                return;
            }

            // KeepTogether: the List's height is known only once it has run. Run it; if it ran
            // past the bottom of a page that holds something above it, take it off and run it
            // from the top of the next page. A List taller than a page stays where it was.
			SetPagePositionBegin(pgs);
			PagePlace place = MarkPlace(pgs);
			bool lastPage = place.Page == pgs.LastPage;
			var first = await RunPageOnce(pgs, row).ConfigureAwait(false);
			if (!first.Overflowed || first.StartedEmpty)
				return;

			// Only pages this list started can be taken back.
			if (pgs.LastPage != place.Page && !(lastPage && OwnerReport.Body.Columns <= 1))
				return;

			Pages.LayoutSnapshot firstLayout = pgs.SnapshotLayout();
			ReturnToPlace(pgs, place);
			StartNextPageAtTop(pgs);
			SetPlacedAtPageTop(r, true);
			bool overflowedAtTop;
			try
			{
				overflowedAtTop = (await RunPageOnce(pgs, row).ConfigureAwait(false)).Overflowed;
			}
			finally
			{
				SetPlacedAtPageTop(r, false);
			}
			// Taller than a page: the first layout (in its old place) is put back rather
			// than laying the list out a third time.
			if (overflowedAtTop)
				pgs.RestoreLayout(firstLayout);
		}

		private async Task<(bool Overflowed, bool StartedEmpty)> RunPageOnce(Pages pgs, Row row)
		{
            bool overflowed = false;
            bool startedEmpty = false;
			Report r = pgs.Report;
			WorkClass wc = GetValue(r);
			wc.Data = await GetFilteredData(r, row).ConfigureAwait(false);

			if (await IsHidden(r, row).ConfigureAwait(false))
			{
				RemoveValue(r);
				return (false, false);
			}

			if (!IsPlacedAtPageTop(r))
				SetPagePositionBegin(pgs);

			(bool hasRows, bool printedNoRows) = await AnyRowsPageResult(pgs, wc.Data).ConfigureAwait(false);
			if (!hasRows)		// if no rows return
			{
				if (!printedNoRows)
					SetPagePositionEndHidden(pgs, RelativeY(r));
				RemoveValue(r);
				return (false, false);						//   nothing left to do
			}

			await RunPageRegionBegin(pgs).ConfigureAwait(false);
            Page startPage = pgs.CurrentPage;
            startedEmpty = startPage.IsEmpty();

            await RunSetGrouping(pgs.Report, wc).ConfigureAwait(false);

            overflowed = await RunPageGroups(pgs, wc, wc.Groups).ConfigureAwait(false);
            if (pgs.CurrentPage == startPage && startPage.YOffset > pgs.BottomOfPage + 0.5f)
                overflowed = true;

			await RunPageRegionEnd(pgs).ConfigureAwait(false);
			SetPagePositionEnd(pgs, pgs.CurrentPage.YOffset);
			RemoveValue(r);

			return (overflowed, startedEmpty);
		}

		private async Task RunSetGrouping(Report rpt, WorkClass wc)
		{
			GroupEntry[] currentGroups; 

			// We have some data
			List<SortBy> sort = rpt.EffectiveSort(_Sorting, this, _Grouping);
			if (_Grouping != null || 
				sort != null)		// fix up the data
			{
				Rows saveData = wc.Data;
				if (sort != null && _Grouping != null)
				{
					// Number the rows in the detail sort order before the group expressions see them.
					var pre = new Rows(rpt, null, null, sort);
					pre.Data = saveData.Data;
					await pre.SortAsync().ConfigureAwait(false);
				}
				wc.Data = new Rows(rpt, null, _Grouping, sort);
				wc.Data.Data = saveData.Data;
				await wc.Data.SortAsync().ConfigureAwait(false);
                await PrepGroups(rpt, wc).ConfigureAwait(false);
			}
			// If we haven't formed any groups then form one with all rows
			if (wc.Groups == null)
			{
                wc.Groups = new List<GroupEntry>();
				GroupEntry ge = new GroupEntry(null, null, 0);
				if (wc.Data.Data != null)		// Do we have any data?
					ge.EndRow = wc.Data.Data.Count-1;	// yes
				else
					ge.EndRow = -1;					// no
				wc.Groups.Add(ge);			// top group
				currentGroups = new GroupEntry[1];
			}
			else
				currentGroups = new GroupEntry[1];

			wc.Data.CurrentGroups = currentGroups;

			// The rows were sorted by the group's expressions, which forms its instances; a sort on the
			// group orders those, as a table sorts its groups.
			if (_Grouping != null && wc.Groups.Count > 1 && wc.Groups[0].Sort != null)
			{
				await GroupEntrySort.SortAsync(rpt, wc.Data, wc.Groups).ConfigureAwait(false);
				GroupEntrySort.ArrangeRows(wc.Data, wc.Groups);
			}

			if (_Grouping?.Filters != null)
			{
				int index = _Grouping.GetIndex(rpt);
				wc.Groups = await _Grouping.Filters.ApplyToGroups(rpt, wc.Groups, ge =>
				{
					currentGroups[index] = ge;
					return wc.Data.Data[ge.StartRow];
				}).ConfigureAwait(false);
			}

			return;
		}

		private async Task PrepGroups(Report rpt, WorkClass wc)
		{
			if (_Grouping == null)
				return;

			int i=0;
			// 1) Build array of all GroupExpression objects
			List<GroupExpression> gea = _Grouping.GroupExpressions.Items;
			GroupEntry[] currentGroups = new GroupEntry[1];
			_Grouping.SetIndex(rpt, 0);	// set the index of this group (so we can find the GroupEntry)
			currentGroups[0] = new GroupEntry(_Grouping, rpt.EffectiveSort(_Sorting, this, _Grouping), 0);

			// Save the typecodes, and grouping by groupexpression; for later use
			TypeCode[] tcs = new TypeCode[gea.Count];
			Grouping[] grp = new Grouping[gea.Count];
			i=0;
			foreach (GroupExpression ge in gea)
			{
				grp[i] = (Grouping) (ge.Parent.Parent);			// remember the group
				tcs[i++] = ge.Expression.GetTypeCode();	// remember type of expression
			}

			// 2) Loop thru the data, then loop thru the GroupExpression list
			wc.Groups = new List<GroupEntry>();
			object[] savValues=null;
			object[] grpValues=null;
			int rowCurrent = 0;

			foreach (Row row in wc.Data.Data)
			{
				// Get the values for all the group expressions
				if (grpValues == null)
					grpValues = new object[gea.Count];

				i=0;
				foreach (GroupExpression ge in gea)  // Could optimize to only calculate as needed in comparison loop below??
				{
					grpValues[i++] = await ge.Expression.Evaluate(rpt, row).ConfigureAwait(false);
				}

				// For first row we just primed the pump; action starts on next row
				if (rowCurrent == 0)			// always start new group on first row
				{
					rowCurrent++;
					savValues = grpValues;
					grpValues = null;
					continue;
				}

				// compare the values; if change then we have a group break
				for (i = 0; i < savValues.Length; i++)
				{
					if (Filter.CompareGroupValues(tcs[i], savValues[i], grpValues[i]) != 0)
					{
						// start a new group; and force a break on every subgroup
						GroupEntry saveGe=null;	
						for (int j = grp[i].GetIndex(rpt); j < currentGroups.Length; j++)
						{
							currentGroups[j].EndRow = rowCurrent-1;
							if (j == 0)
								wc.Groups.Add(currentGroups[j]);		// top group
							else if (saveGe == null)
								currentGroups[j-1].NestedGroup.Add(currentGroups[j]);
							else 
								saveGe.NestedGroup.Add(currentGroups[j]);

							saveGe = currentGroups[j];	// retain this GroupEntry
							currentGroups[j] = new GroupEntry(currentGroups[j].Group,currentGroups[j].Sort, rowCurrent);
						}
						savValues = grpValues;
						grpValues = null;
						break;		// break out of the value comparison loop
					}
				}
				rowCurrent++;
			}

			// End of all rows force break on end of rows
			for (i = 0; i < currentGroups.Length; i++)
			{
				currentGroups[i].EndRow = rowCurrent-1;
				if (i == 0)
					wc.Groups.Add(currentGroups[i]);		// top group
				else
					currentGroups[i-1].NestedGroup.Add(currentGroups[i]);
			}
			return;
		}

		private async Task RunGroups(IPresent ip, WorkClass wc, List<GroupEntry> groupEntries)
		{
			foreach (GroupEntry ge in groupEntries)
			{
				// set the group entry value
				int index;
				if (ge.Group != null)	// groups?
				{
					ge.Group.ResetHideDuplicates(ip.Report());	// reset duplicate checking
					index = ge.Group.GetIndex(ip.Report());	// yes
				}
				else					// no; must be main dataset
					index = 0;
				wc.Data.CurrentGroups[index] = ge;
				if (ge.NestedGroup.Count > 0)
					RunGroupsSetGroups(ip.Report(), wc, ge.NestedGroup);

				if (ge.Group == null)
				{	// need to run all the rows since no group defined
					for (int r=ge.StartRow; r <= ge.EndRow; r++)
					{
						await ip.ListEntryBegin(this,  wc.Data.Data[r]).ConfigureAwait(false);
                        if (_ReportItems != null)
                            await _ReportItems.Run(ip, wc.Data.Data[r]).ConfigureAwait(false);
						ip.ListEntryEnd(this, wc.Data.Data[r]);
					}
				}
				else
				{	// need to process just whole group as a List entry
					await ip.ListEntryBegin(this,  wc.Data.Data[ge.StartRow]).ConfigureAwait(false);

					// pass the first row of the group
                    if (_ReportItems != null)
                        await _ReportItems.Run(ip, wc.Data.Data[ge.StartRow]).ConfigureAwait(false);

					ip.ListEntryEnd(this, wc.Data.Data[ge.StartRow]);
				}
			}
		}

		private async Task<bool> RunPageGroups(Pages pgs, WorkClass wc, List<GroupEntry> groupEntries)
		{
            bool overflowed = false;
			Report rpt = pgs.Report;
			Page p = pgs.CurrentPage;
			float pagebottom = OwnerReport.BottomOfPage;
//			p.YOffset += (Top == null? 0: this.Top.Points);
            p.YOffset += this.RelativeY(rpt);
            float listoffset = GetOffsetCalc(pgs.Report) + LeftCalc(pgs.Report);

			float height;	
			Row row;

			for (int gi = 0; gi < groupEntries.Count; gi++)
			{
				GroupEntry ge = groupEntries[gi];
				bool last = gi == groupEntries.Count - 1;
				// set the group entry value
				int index;
				if (ge.Group != null)	// groups?
				{
					ge.Group.ResetHideDuplicates(rpt);	// reset duplicate checking
					index = ge.Group.GetIndex(rpt);	// yes
				}
				else					// no; must be main dataset
					index = 0;
				wc.Data.CurrentGroups[index] = ge;
				if (ge.NestedGroup.Count > 0)
					RunGroupsSetGroups(rpt, wc, ge.NestedGroup);

				if (ge.Group == null)
				{	// need to run all the rows since no group defined
					for (int r=ge.StartRow; r <= ge.EndRow; r++)
					{
						row = wc.Data.Data[r];
						height = await HeightOfList(rpt, pgs.G, row).ConfigureAwait(false);
                        
                        if (p.YOffset + height > pagebottom && !p.IsEmpty())		// need another page for this row?
                        {
                            overflowed = true;
                            p = RunPageNew(pgs, p);					// yes; if at end this page is empty
                        }

                        float saveYoffset = p.YOffset;              // this can be affected by other page items
                        PageRectangle border = null;
                        if (Style != null) {
	                        border = new PageRectangle();
                            await SetPagePositionAndStyle(rpt, border, row).ConfigureAwait(false);
	                        p.AddObject(border);
                        }

                        int firstItem = p.Count;
                        if (_ReportItems != null)
                            await _ReportItems.RunPage(pgs, row, listoffset).ConfigureAwait(false);
                        if (p != pgs.CurrentPage)
                            overflowed = true;

                        if (p == pgs.CurrentPage)       // did subitems force new page?
                        {   // no use the height of the list
                            p.YOffset = saveYoffset + GrownHeight(p, firstItem, saveYoffset, height);
                        }
                        else
                        {   // got forced to new page; just add the padding on
                            p = pgs.CurrentPage;        // set to new page
                            p.YOffset = Math.Max(p.YOffset, BottomOfItems(p));  // carry on below what the row put there
                            if (this.Style != null)
                            {
                                p.YOffset += await Style.EvalPaddingBottom(rpt, row).ConfigureAwait(false);
                            }
                        }
                        
                        if(border != null) // fix up the border height
	                        border.H = p.YOffset - border.Y;
					}
				}
				else
				{	// need to process just whole group as a List entry
					if (ge.Group.PageBreakAtStart && !p.IsEmpty())
						p = RunPageNew(pgs, p);

					// pass the first row of the group
					row = wc.Data.Data[ge.StartRow];
					height = await HeightOfList(rpt, pgs.G, row).ConfigureAwait(false);
                    
                    if (p.YOffset + height > pagebottom && !p.IsEmpty())		// need another page for this row?
                    {
                        overflowed = true;
                        p = RunPageNew(pgs, p);					// yes; if at end this page is empty
                    }
                    float saveYoffset = p.YOffset;              // this can be affected by other page items

                    int firstItem = p.Count;
                    if (_ReportItems != null)
                    {
                        int documentMap = await ge.Group.BeginDocumentMap(rpt, row).ConfigureAwait(false);
                        try
                        {
                            await _ReportItems.RunPage(pgs, row, listoffset).ConfigureAwait(false);
                        }
                        finally
                        {
                            rpt.EndDocumentMapScope(documentMap);
                        }
                    }
                    if (p != pgs.CurrentPage)
                        overflowed = true;


                    if (p == pgs.CurrentPage)       // did subitems force new page?
                    {   // no use the height of the list
                        p.YOffset = saveYoffset + GrownHeight(p, firstItem, saveYoffset, height);
                    }
                    else
                    {   // got forced to new page; just add the padding on
                        p = pgs.CurrentPage;        // set to new page
                        p.YOffset = Math.Max(p.YOffset, BottomOfItems(p));  // carry on below what the row put there
                        if (this.Style != null)
                        {
                            p.YOffset += await Style.EvalPaddingBottom(rpt, row).ConfigureAwait(false);
                        }
                    }
					
					bool between = ge.Group.PageBreak?.Between == true;
					if ((ge.Group.PageBreakAtEnd && !p.IsEmpty() && (!between || !last)) ||
							(!last && p.YOffset + height > pagebottom))
					{
                        bool doesNotFit = p.YOffset + height > pagebottom;
                        Page before = p;
						p = RunPageNew(pgs, p);						// yes; if at end empty page will be cleaned up later
                        if (doesNotFit && !ge.Group.PageBreakAtEnd && p != before)
                            overflowed = true;
					}
				}
                RemoveWC(rpt);
			}
            return overflowed;
		}

        internal override void RemoveWC(Report rpt)
        {
            base.RemoveWC(rpt);
            
            if (this._ReportItems == null)
                return;

            foreach (ReportItem ri in this._ReportItems.Items)
            {
                ri.RemoveWC(rpt);
            }
        }

		private void RunGroupsSetGroups(Report rpt, WorkClass wc, List<GroupEntry> groupEntries)
		{
			// set the group entry value
			GroupEntry ge = groupEntries[0];
			wc.Data.CurrentGroups[ge.Group.GetIndex(rpt)] = ge;

			if (ge.NestedGroup.Count > 0)
				RunGroupsSetGroups(rpt, wc, ge.NestedGroup);
		}

		internal Grouping Grouping
		{
			get { return _Grouping; }
			set { _Grouping = value; }
		}

		internal List<GroupEntry> GroupEntriesOf(Grouping group, Report rpt)
		{
			var found = new List<GroupEntry>();
			WorkClass wc = GetValue(rpt);
			CollectGroupEntries(wc.Groups, group, found);
			return found;
		}

		private static void CollectGroupEntries(List<GroupEntry> entries, Grouping group, List<GroupEntry> found)
		{
			if (entries == null)
				return;
			foreach (GroupEntry ge in entries)
			{
				if (ge.Group == group)
					found.Add(ge);
				CollectGroupEntries(ge.NestedGroup, group, found);
			}
		}

		internal Variables Variables
		{
			get { return _Variables; }
			set { _Variables = value; }
		}

		// Bottom of everything on a page. A row that was carried onto a new page (such as a textbox
		// split across pages) leaves the next row to start under it instead of on top of it.
		private static float BottomOfItems(Page p)
		{
			float bottom = 0;
			for (int i = 0; i < p.Count; i++)
				bottom = Math.Max(bottom, BottomOf(p[i]));
			return bottom;
		}

		// A line says where it ends on the page, not how tall it is.
		private static float BottomOf(PageItem pi) => pi is PageLine pl ? Math.Max(pl.Y, pl.Y2) : pi.Y + pi.H;

		// An item without a Height is drawn down to the bottom of what holds it, but a line without
		// one is level. A table or a matrix without one was given the height of its rows (FinalPass).
		private static float DesignedBottomOf(ReportItem ri)
		{
			float top = ri.Top == null ? 0 : ri.Top.Points;
			float height = ri.Height != null ? ri.Height.Points : ri is Line ? 0 : ri.HeightOrOwnerHeight;
			return Math.Max(top, top + height);		// a line may go up from its Top
		}

		// The height one list instance actually took on the page. HeightOfList only knows about CanGrow
		// textboxes, but a subreport or a nested table, list or matrix grows with its data too, and the
		// instance was still closed off at its designed height: the next instance was drawn over the
		// rows that did not fit (a department list whose employees subreport ran into the next
		// department). The instance grows by however far the items it just placed reach below their
		// designed bottom, so the space designed under them is kept. When the report consumes container
		// whitespace, that growth uses the blank space below the items first and the instance keeps its
		// designed height until they pass it.
		private float GrownHeight(Page p, int firstItem, float top, float height)
		{
			if (_ReportItems == null || firstItem >= p.Count)
				return height;

			float designedBottom = 0;
			foreach (ReportItem ri in _ReportItems.Items)
				designedBottom = Math.Max(designedBottom, DesignedBottomOf(ri));

			float actualBottom = top;
			for (int i = firstItem; i < p.Count; i++)
				actualBottom = Math.Max(actualBottom, BottomOf(p[i]));

			float spaceBelow = OwnerReport.ConsumeContainerWhitespace
				? 0
				: Math.Max(0, this.HeightOrOwnerHeight - designedBottom);
			return Math.Max(height, actualBottom - top + spaceBelow);
		}

		internal async Task<float> HeightOfList(Report rpt, Graphics g, Row r)
		{		   
			WorkClass wc = GetValue(rpt);

			float defnHeight = this.HeightOrOwnerHeight;
			if (!_CanGrow)
				return defnHeight;

			float height;
			foreach (Textbox tb in this._GrowList)
			{
				float top = (float) (tb.Top == null? 0.0 : tb.Top.Points);
				height = top + await tb.RunTextCalcHeight(rpt, g, r).ConfigureAwait(false);	// with its padding
				defnHeight = Math.Max(height, defnHeight);
			}
			wc.CalcHeight = defnHeight;
			return defnHeight;
		}

		internal Sorting Sorting
		{
			get { return  _Sorting; }
			set {  _Sorting = value; }
		}

		internal ReportItems ReportItems
		{
			get { return  _ReportItems; }
			set {  _ReportItems = value; }
		}

		internal string DataInstanceName
		{
			get { return  _DataInstanceName == null? "Item": _DataInstanceName; }
			set {  _DataInstanceName = value; }
		}

		internal DataInstanceElementOutputEnum DataInstanceElementOutput
		{
			get { return  _DataInstanceElementOutput; }
			set {  _DataInstanceElementOutput = value; }
		}

		private WorkClass GetValue(Report rpt)
		{
			WorkClass wc = rpt.Cache.Get(this, "wc") as WorkClass;
			if (wc == null)
			{
				wc = new WorkClass(this);
				rpt.Cache.Add(this, "wc", wc);
			}
			return wc;
		}

		private void RemoveValue(Report rpt)
		{
			rpt.Cache.Remove(this, "wc");
		}

		class WorkClass
		{
			internal float CalcHeight;		// dynamic when CanGrow true
			internal Rows Data;	// Runtime data; either original query if no groups
						// or sorting or a copied version that is grouped/sorted
            internal List<GroupEntry> Groups;			// Runtime groups; array of GroupEntry
			internal WorkClass(List l)
			{
				CalcHeight = l.Height == null? 0: l.Height.Points;
				Data=null;
				Groups=null;
			}
		}
	}
}
