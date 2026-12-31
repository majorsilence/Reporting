
using System;
using System.Xml;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using Majorsilence.Reporting.RdlEngine.Resources;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// Table definition and processing.  Inherits from DataRegion which inherits from ReportItem.
	///</summary>
	[Serializable]
	internal class Table : DataRegion
	{
		TableColumns _TableColumns;	// The columns in the table
		Header _Header;			// The table header rows
		TableGroups _TableGroups;	// The groups (group expressions/headers/footers) for the table
		Details _Details;		// The details rows for the table
								//	The table must have at least one of:
								//	Details, Header or Footer
		Footer _Footer;			// The table footer rows
		bool _FillPage;			// Indicates the table should expand to
								//	fill the page, pushing items below it
								//	to the bottom of the page.
		string _DetailDataElementName;	//The name to use for the data element
									// for instances of this group. Ignored if
									// there is a grouping defined for the details.
									// Default: �Details�
		string _DetailDataCollectionName;	// The name to use for the data element
											// for the collection of all instances of this group.
											// Default: �Details_Collection�
		DataElementOutputEnum _DetailDataElementOutput;	// Indicates whether the details should appear in a data rendering.
        bool _IsGrid;
	
		internal Table(ReportDefn r, ReportLink p, XmlNode xNode):base(r,p,xNode)
		{
			_TableColumns=null;
			_Header=null;
			_TableGroups=null;
			_Details=null;
			_Footer=null;
			_FillPage=true;
			_DetailDataElementName="Details";
			_DetailDataCollectionName="Details_Collection";
			_DetailDataElementOutput=DataElementOutputEnum.Output;
            _IsGrid = xNode.Name != "Table";                 // a grid is a restricted table to no data behind it

			// Loop thru all the child nodes
			foreach(XmlNode xNodeLoop in xNode.ChildNodes)
			{
				if (xNodeLoop.NodeType != XmlNodeType.Element)
					continue;
				switch (xNodeLoop.Name.ToLowerInvariant())
				{
					case "tablecolumns":
						_TableColumns = new TableColumns(r, this, xNodeLoop);
						break;
					case "header":
						_Header = new Header(r, this, xNodeLoop);
						break;
					case "tablegroups":
						_TableGroups = new TableGroups(r, this, xNodeLoop);
						break;
					case "details":
						_Details = new Details(r, this, xNodeLoop);
						break;
					case "footer":
						_Footer = new Footer(r, this, xNodeLoop);
						break;
					case "fillpage":
						_FillPage = XmlUtil.Boolean(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					case "detaildataelementname":
						_DetailDataElementName = xNodeLoop.InnerText;
						break;
					case "detaildatacollectionname":
						_DetailDataCollectionName = xNodeLoop.InnerText;
						break;
					case "detaildataelementoutput":
						_DetailDataElementOutput = Majorsilence.Reporting.Rdl.DataElementOutput.GetStyle(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					default:	
						if (DataRegionElement(xNodeLoop))	// try at DataRegion level
							break;
						// don't know this element - log it
                        OwnerReport.rl.LogError(4, "Unknown " + xNode.Name + " element '" + xNodeLoop.Name + "' ignored.");
						break;
				}
			}
			FinishTable(xNode.Name);
		}

		/// <summary>A Tablix run as a table: it builds the columns and sections itself.</summary>
		protected Table(ReportDefn r, ReportLink p, XmlNode xNode, bool tablix) : base(r, p, xNode)
		{
			_FillPage = true;
			_DetailDataElementName = "Details";
			_DetailDataCollectionName = "Details_Collection";
			_DetailDataElementOutput = DataElementOutputEnum.Output;
			_IsGrid = false;
		}

		/// <summary>What follows reading the table's elements: the checks on what they made.</summary>
		protected void FinishTable(string elementName)
		{
			DataRegionFinish();			// Tidy up the DataRegion
			if (_TableColumns == null)
			{
				OwnerReport.rl.LogError(8, "TableColumns element must be specified for a "+elementName+".");
				return;
			}
			if (_Footer != null && _Footer.TableRows != null && Custom != null)
				_Footer.BottomRows = FooterRowsAtBottomOfPage(Custom, _Footer.TableRows.Items.Count);
			if (Custom != null)
				KeepsGroupFootersWithLastRow = KeepGroupFootersWithLastRow(Custom);
			if (Custom != null)
				(KeepsDetailRowsTogether, KeepsGrownDetailRowsTogether) = KeepDetailRowsTogether(Custom);
			if (Custom != null)
				KeepsFooterRowsTogether = KeepFooterRowsTogether(Custom);
			if (Custom != null)
				KeepsGroupHeaderRowsTogether = KeepGroupHeaderRowsTogether(Custom);
			if (Custom != null)
				KeepsLastGroupWithFooter = KeepLastGroupWithFooter(Custom);
			if (Custom != null)
				RepeatsGroupHeaderAboveFooter = RepeatGroupHeaderAboveFooter(Custom);

            // Verify Grid restrictions
            if (_IsGrid)
            {
                if (_TableGroups != null)
                    OwnerReport.rl.LogError(8, "TableGroups not allowed in Grid element '" + elementName + "'.");
            }

			if (OwnerReport.rl.MaxSeverity < 8)
				VerifyCC();			// Verify column count
		}

		// <Custom><FooterRowsAtBottomOfPage>n</FooterRowsAtBottomOfPage></Custom> makes the last n
		// rows of the table's Footer a footer for every page the table is on: they print at the foot
		// of each page, and the rows of the table stop above them. The Footer's other rows still
		// print once, after the last row.
		private static int FooterRowsAtBottomOfPage(Custom custom, int rowCount)
		{
			foreach (XmlNode xNode in custom.CustomXmlNode.ChildNodes)
			{
				if (xNode.Name == "FooterRowsAtBottomOfPage" &&
					int.TryParse(xNode.InnerText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int rows))
					return Math.Max(0, Math.Min(rows, rowCount));
			}
			return 0;
		}

		// A group's last detail row is kept on the page with the footers that follow it: the group's
		// own and, where the group is the last in the one around it, that one's as well. When they
		// do not all fit under the row, the row starts the next page with them.
		// <Custom><KeepGroupFootersWithLastRow>false</KeepGroupFootersWithLastRow></Custom> leaves
		// the row where it fits, and each footer then moves to the next page on its own when it
		// does not fit.
		internal bool KeepsGroupFootersWithLastRow { get; private set; } = true;

		private static bool KeepGroupFootersWithLastRow(Custom custom)
		{
			foreach (XmlNode xNode in custom.CustomXmlNode.ChildNodes)
			{
				if (xNode.Name == "KeepGroupFootersWithLastRow")
					return !string.Equals(xNode.InnerText.Trim(), "false", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}

		// The Details rows of one record are kept on a page together: when they do not all fit in
		// what is left of the page, the record starts the next one.
		// <Custom><KeepDetailRowsTogether>false</KeepDetailRowsTogether></Custom> prints each of
		// the record's rows where it fits: the first that does not fit starts the next page, with
		// the rows after it. Rows that a cell spans still move together.
		// With true, what the rows grow to counts too: a subreport's height is not known until it has
		// run, so a record that ran past the bottom is taken off the page and starts the next one,
		// and with a group's first record go the headers right above it.
		internal bool KeepsDetailRowsTogether { get; private set; } = true;
		internal bool KeepsGrownDetailRowsTogether { get; private set; }

		private static (bool Together, bool Grown) KeepDetailRowsTogether(Custom custom)
		{
			foreach (XmlNode xNode in custom.CustomXmlNode.ChildNodes)
			{
				if (xNode.Name == "KeepDetailRowsTogether")
				{
					string together = xNode.InnerText.Trim();
					return (!string.Equals(together, "false", StringComparison.OrdinalIgnoreCase),
						string.Equals(together, "true", StringComparison.OrdinalIgnoreCase));
				}
			}
			return (true, false);
		}

		// The rows of a footer, a group's or the table's, are kept on a page together: when they do
		// not all fit in what is left of the page, the footer starts the next one.
		// <Custom><KeepFooterRowsTogether>false</KeepFooterRowsTogether></Custom> prints each of the
		// footer's rows where it fits: the first that does not fit starts the next page, with the
		// rows after it, as the rows of a footer taller than a page already do.
		internal bool KeepsFooterRowsTogether { get; private set; } = true;

		private static bool KeepFooterRowsTogether(Custom custom)
		{
			foreach (XmlNode xNode in custom.CustomXmlNode.ChildNodes)
			{
				if (xNode.Name == "KeepFooterRowsTogether")
					return !string.Equals(xNode.InnerText.Trim(), "false", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}

		// A group kept together (TableGroup KeepTogether) needs room on its page for itself alone.
		// <Custom><KeepLastGroupWithFooter>true</KeepLastGroupWithFooter></Custom> asks room for the
		// table's Footer as well where the group ends on the table's last row: the last group then
		// starts the next page when it fits what is left of the page but the footer, at the height
		// it grows to, does not fit under it, and the two fit on the next page. The footer's rows
		// count up to the first that holds a subreport; none count from a row that starts a new
		// page, nor the bottom rows (FooterRowsAtBottomOfPage).
		internal bool KeepsLastGroupWithFooter { get; private set; }

		private static bool KeepLastGroupWithFooter(Custom custom)
		{
			foreach (XmlNode xNode in custom.CustomXmlNode.ChildNodes)
			{
				if (xNode.Name == "KeepLastGroupWithFooter")
					return string.Equals(xNode.InnerText.Trim(), "true", StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}

		// The rows of a group's header are kept on a page together: when they do not all fit in
		// what is left of the page, the header starts the next one.
		// <Custom><KeepGroupHeaderRowsTogether>false</KeepGroupHeaderRowsTogether></Custom> prints
		// each of the header's rows where it fits: the first that does not fit starts the next page,
		// with the rows after it. A header repeated on each new page is still kept together.
		internal bool KeepsGroupHeaderRowsTogether { get; private set; } = true;

		private static bool KeepGroupHeaderRowsTogether(Custom custom)
		{
			foreach (XmlNode xNode in custom.CustomXmlNode.ChildNodes)
			{
				if (xNode.Name == "KeepGroupHeaderRowsTogether")
					return !string.Equals(xNode.InnerText.Trim(), "false", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}

		// A group's header with RepeatOnNewPage repeats on every page the group reaches, one that
		// the group's own footer starts among them.
		// <Custom><RepeatGroupHeaderAboveFooter>false</RepeatGroupHeaderAboveFooter></Custom> leaves
		// it out there: a page that starts with a group's footer, or with a row of it, has no
		// records of the group for the header to head. The headers of the groups around it, and the
		// table's own, still repeat.
		internal bool RepeatsGroupHeaderAboveFooter { get; private set; } = true;

		private static bool RepeatGroupHeaderAboveFooter(Custom custom)
		{
			foreach (XmlNode xNode in custom.CustomXmlNode.ChildNodes)
			{
				if (xNode.Name == "RepeatGroupHeaderAboveFooter")
					return !string.Equals(xNode.InnerText.Trim(), "false", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}

		private void VerifyCC()
		{
			int colCount = this._TableColumns.Items.Count;
			if (this._Header != null)
				VerifyCCTableRows("Table Header", _Header.TableRows, colCount);

			if (this._Footer != null)
				VerifyCCTableRows("Table Footer", _Footer.TableRows, colCount);

			if (this._Details != null)
				VerifyCCTableRows("Table Details", _Details.TableRows, colCount);

			if (this._TableGroups != null)
			{
				foreach (TableGroup tg in _TableGroups.Items)
				{
					if (tg.Header != null)
						VerifyCCTableRows("TableGroup Header", tg.Header.TableRows, colCount);

					if (tg.Footer != null)
						VerifyCCTableRows("TableGroup Footer", tg.Footer.TableRows, colCount);
				}
			}
		}

		private void VerifyCCTableRows(string label, TableRows trs, int colCount)
		{
			foreach (TableRow tr in trs.Items)
			{
				int cols=tr.CoveredColumns;	// taken by cells spanning down from rows above
				foreach (TableCell tc in tr.TableCells.Items)
				{
					cols += tc.ColSpan;
				}
				if (cols != colCount)
					OwnerReport.rl.LogError(8, String.Format("{0} must have the same number of columns as TableColumns.", label));
			}
			return;
		}

		async override internal Task FinalPass()
		{
            await base.FinalPass().ConfigureAwait(false);
			float totalHeight=0;

			if (_TableColumns != null)
                await _TableColumns.FinalPass().ConfigureAwait(false);
			if (_Header != null)
			{
                await _Header.FinalPass().ConfigureAwait(false);
				totalHeight += _Header.TableRows.DefnHeight();
			}
			if (_TableGroups != null)
			{
                await _TableGroups.FinalPass().ConfigureAwait(false);
				totalHeight += _TableGroups.DefnHeight();
			}
			if (_Details != null)
			{
                await _Details.FinalPass().ConfigureAwait(false);
				totalHeight += _Details.TableRows.DefnHeight();
			}
			if (_Footer != null)
			{
                await _Footer.FinalPass().ConfigureAwait(false);
				totalHeight += _Footer.TableRows.DefnHeight();
			}

			if (this.Height == null)
			{	// Calculate a height based on the sum of the TableRows
				this.Height = new RSize(this.OwnerReport, 
					string.Format(NumberFormatInfo.InvariantInfo,"{0:0.00}pt", totalHeight));
			}
			return;
		}

		async override internal Task Run(IPresent ip, Row row)
		{
			Report r = ip.Report();
			TableWorkClass wc = GetValue(r);

            if (_IsGrid)
                wc.Data = Rows.CreateOneRow(r);
            else
			    wc.Data = await GetFilteredData(r, row).ConfigureAwait(false);

			if (await IsHiddenForRun(r, row).ConfigureAwait(false))
			{
				RemoveValue(r);
				return;
			}

			if (!await AnyRows(ip, wc.Data).ConfigureAwait(false))		// if no rows return
				return;                 //   nothing left to do

            await RunPrep(r, row, wc).ConfigureAwait(false);
            await HideGroups(r, wc, false).ConfigureAwait(false);

			if (!await ip.TableStart(this, row).ConfigureAwait(false))
				return;						// render doesn't want to continue

			if (_TableColumns != null)
				_TableColumns.Run(ip, row);

			// Header
			if (_Header != null)
			{
				ip.TableHeaderStart(_Header, row);
				Row frow = wc.Data.Data.Count > 0?  FirstGroupsRow(r, wc): null;
                await _Header.Run(ip, frow).ConfigureAwait(false);
				ip.TableHeaderEnd(_Header, row);
			}
						   
			// Body
			ip.TableBodyStart(this, row);
			if (wc.RecursiveGroup != null)
                await RunRecursiveGroups(ip, wc).ConfigureAwait(false);
			else
                await RunGroups(ip, wc.ShownGroups, wc).ConfigureAwait(false);
			ip.TableBodyEnd(this, row);

			// Footer
			if (_Footer != null)
			{
				ip.TableFooterStart(_Footer, row);
				Row lrow = wc.Data.Data.Count > 0?  wc.Data.Data[wc.Data.Data.Count-1]: null;
                await _Footer.Run(ip, lrow).ConfigureAwait(false);
				ip.TableFooterEnd(_Footer, row);
			}

            await ip.TableEnd(this, row).ConfigureAwait(false);
			RemoveValue(r);

			return;
		}

		internal override bool IsDocumentMapContainer => true;

		async override internal Task RunPage(Pages pgs, Row row)
		{
			int documentMap = await BeginDocumentMap(pgs.Report, row).ConfigureAwait(false);
			DrawingContainer around = pgs.BeginContents(DrawnZIndex(pgs.Report), false);
			LayoutBlock block = pgs.BeginBlock(LayoutBlock.BlockKind.Grid, KeepTogether);
			try
			{
				await RunPageContents(pgs, row).ConfigureAwait(false);
			}
			finally
			{
				pgs.CurrentBlock = block;
				pgs.Container = around;
				EndDocumentMap(pgs.Report, documentMap);
			}
		}

		internal override Row FirstRowForHidden(Report rpt, Row row)
		{
			if (_IsGrid)
				return row;     // a grid's dummy row carries none of the enclosing fields
			TableWorkClass wc = GetValue(rpt);
			return wc.Data?.Data != null && wc.Data.Data.Count > 0 ? wc.Data.Data[0] : null;
		}

		internal override async Task PrepareForHidden(Report rpt, Row row)
		{
			TableWorkClass wc = GetValue(rpt);
			if (wc.Data != null)
				return;
			if (_IsGrid)
				wc.Data = Rows.CreateOneRow(rpt);
			else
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

            // KeepTogether: the table's height is known only once it has run. Run it; if it ran
            // past the bottom of a page that holds something above it, take it off and run it
            // from the top of the next page. A table taller than a page stays where it was.
			SetPagePositionBegin(pgs);
			PageMark mark = MarkPage(pgs);
			bool lastPage = mark.Page == pgs.LastPage;
			var first = await RunPageOnce(pgs, row).ConfigureAwait(false);
			if (!first.Overflowed || first.StartedEmpty)
				return;

			// Only pages this table started can be taken back.
			if (pgs.LastPage != mark.Page && !(lastPage && OwnerReport.Body.Columns <= 1))
				return;

			Pages.LayoutSnapshot firstLayout = pgs.SnapshotLayout();
			var bottomRowsAfterFirst = new List<(TableWorkClass, Page, float)>();
			foreach (var (wc, _, _) in mark.BottomRows)
				bottomRowsAfterFirst.Add((wc, wc.BottomRowsPage, wc.BottomRowsXOffset));
			TakeBackTo(pgs, mark);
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
			// than laying the table out a third time; the bottom rows printed since are
			// part of that layout.
			if (overflowedAtTop)
			{
				pgs.RestoreLayout(firstLayout);
				RestoreBottomRows(bottomRowsAfterFirst);
			}
		}

		private async Task<(bool Overflowed, bool StartedEmpty)> RunPageOnce(Pages pgs, Row row)
		{
            bool overflowed = false;
            bool startedEmpty = false;
			Report r = pgs.Report;

			TableWorkClass wc = GetValue(r);
            if (_IsGrid)
                wc.Data = Rows.CreateOneRow(r);
            else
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
				// With no NoRows message the table's layout stands in for one, as the RDL
				// specification describes NoRows: "a message to display ... instead of the
				// region layout". So the header and footer print over no rows, and there are
				// no detail or group rows between them.
				if (!printedNoRows && NoRows == null && (_Header != null || _Footer != null))
					await RunPageWithNoRows(pgs, row).ConfigureAwait(false);
				else if (!printedNoRows)
				{	// an empty table takes no room: the items below it move up
					SetPagePositionEndHidden(pgs, RelativeY(r));
				}
				RemoveValue(r);
				return (false, false);
			}

            await RunPrep(r, row, wc).ConfigureAwait(false);
            await HideGroups(r, wc, true).ConfigureAwait(false);

			await RunPageRegionBegin(pgs).ConfigureAwait(false);

			Page p = pgs.CurrentPage;
            startedEmpty = p.IsEmpty();
			p.YOffset += this.RelativeY(r);
			if (Parent?.Parent is Body)
				p.ColumnTop = p.YOffset;	// the body's later columns can start here (ReportItem.RunPageNew)
            await BeginBottomRows(pgs, wc, wc.Data.Data[0]).ConfigureAwait(false);

            // Calculate the xpositions of the columns
            await TableColumns.CalculateXPositions(r, GetOffsetCalc(r) + LeftCalc(r), row).ConfigureAwait(false);

			// A heading row is not left alone at the foot of a page page already holding
			// something: it starts the next page with the first group's header and first row
			// (or the first detail row), so the page break happens before the header prints.
			if (_Header != null && _Header.HasKeepWithGroupAfter && !pgs.CurrentPage.IsEmpty() && wc.Data.Data.Count > 0)
			{
				Row first = FirstGroupsRow(r, wc);
				float needed = await _Header.HeightOfRows(pgs, first).ConfigureAwait(false)
					+ await FirstBlockHeight(pgs, wc, first).ConfigureAwait(false);
				if (p.YOffset + needed > pgs.BottomOfPage)
				{
					await RunPageFooter(pgs, first, false).ConfigureAwait(false);
					p = RunPageNew(pgs, p);
				}
			}

			// A header run on an empty page leaves the page taken as empty, so that a first row
			// that does not fit under it is not moved off a page that holds only the header.
			Page headerPage = pgs.CurrentPage;
            int emptyItems = headerPage.EmptyItems;
            await RunPageHeader(pgs, FirstGroupsRow(r, wc), true, null).ConfigureAwait(false);

            if (wc.RecursiveGroup != null)
            {
                await RunRecursiveGroupsPage(pgs, wc).ConfigureAwait(false);
            }
            else
            {
                float groupHeight = 0;
                if (wc.Data.Data.Count > 0 && _Footer != null)
                    groupHeight = await _Footer.HeightOfRows(pgs, wc.Data.Data[0]).ConfigureAwait(false);
                await RunGroupsPage(pgs, wc, wc.ShownGroups, groupHeight, null).ConfigureAwait(false);
            }

		    // Footer. RunPage always renders this table's whole content (header, every
            // group/page break and footer) in one call: `row` is just the outer binding
            // context (null at the top of the Body, the current row when the table is
            // nested inside a List/Matrix cell), not a "last page" flag, so the footer must
            // run every time regardless of row (issue #580).
            {
                Row lRow = wc.Data.Data.Count > 0 ? wc.Data.Data[wc.Data.Data.Count - 1] : null;
                await RunPageFooter(pgs, lRow, true).ConfigureAwait(false);
            }

            // dst, use the code above
		    //if (_Footer != null)
            //{
            //    Row lrow = wc.Data.Data.Count > 0?  wc.Data.Data[wc.Data.Data.Count-1]: null;
            //    p = pgs.CurrentPage;
            //    // make sure the footer fits on the page
            //    if (p.YOffset + _Footer.HeightOfRows(pgs, lrow) > pgs.BottomOfPage)
            //    {
            //        p = RunPageNew(pgs, p);
            //        RunPageHeader(pgs, row, false, null);
            //    }
            //    _Footer.RunPage(pgs, lrow);
            //}
            EndBottomRows(pgs, wc);

            // Once the table has run, what it printed there is content for the items after it in
            // the body: a table of header rows alone (a band of the report above a details table,
            // say) left the page empty, and the next table's header, or a text box, that did not
            // fit under it was split across the page break instead of moving to the next page.
            if (Parent?.Parent is Body && pgs.CurrentPage == headerPage && headerPage.EmptyItems > emptyItems)
                headerPage.EmptyItems = emptyItems;

            overflowed = pgs.CurrentPage != p || pgs.CurrentPage.YOffset > pgs.BottomOfPage + 0.5f;

			await RunPageRegionEnd(pgs).ConfigureAwait(false);

			SetPagePositionEnd(pgs, pgs.CurrentPage.YOffset);
			RemoveValue(r);
			return (overflowed, startedEmpty);
		}

		// The first content printed under the table header: the visible group headers along
		// the first shown group path, then the first record's detail rows.
		private async Task<float> FirstBlockHeight(Pages pgs, TableWorkClass wc, Row first)
		{
			float height = 0;
			if (wc.ShownGroups != null && wc.ShownGroups.Count > 0)
			{
				GroupEntry ge = wc.ShownGroups[0];
				while (ge != null)
				{
					if (ge.Group?.Parent is TableGroup tg && tg.Header != null)
						height += await tg.Header.HeightOfRows(pgs, first).ConfigureAwait(false);
					ge = ge.ShownGroups != null && ge.ShownGroups.Count > 0 ? ge.ShownGroups[0] : null;
				}
			}
			if (_Details != null && wc.ShownGroups != null && wc.ShownGroups.Count > 0)
				height += await _Details.TableRows.HeightOfRows(pgs, first).ConfigureAwait(false);
			return height;
		}

        // The header and footer bands of a table that has no rows. Their expressions see no
        // row, so a field reads empty and an aggregate over the table's scope sees no values.
        private async Task RunPageWithNoRows(Pages pgs, Row row)
        {
            Report r = pgs.Report;
            await RunPageRegionBegin(pgs).ConfigureAwait(false);

            Page p = pgs.CurrentPage;
            p.YOffset += this.RelativeY(r);
            await TableColumns.CalculateXPositions(r, GetOffsetCalc(r) + LeftCalc(r), row).ConfigureAwait(false);
            TableWorkClass wc = GetValue(r);
            await BeginBottomRows(pgs, wc, null).ConfigureAwait(false);

            if (_Header != null)
            {
                // Each instance prints its own: with no row to tell them apart, the header of the one
                // before, on the same page, was taken for this one's. A table of another dataset than
                // the List's around it has no instances (null, not empty), and prints it once a page.
                if (wc.Data != null)
                    _Header.ClearCache(r);
                await _Header.RunPage(pgs, null).ConfigureAwait(false);
            }
            if (_Footer != null)
            {
                float height = await _Footer.HeightOfRows(pgs, null).ConfigureAwait(false);
                if (pgs.CurrentPage.YOffset + height > pgs.BottomOfPage && KeepsFooterRowsTogether)
                {
                    await RunPageBottomRows(pgs, null, false).ConfigureAwait(false);
                    RunPageNew(pgs, pgs.CurrentPage);
                }
                await _Footer.RunPage(pgs, null).ConfigureAwait(false);
            }
            await RunPageBottomRows(pgs, null, true).ConfigureAwait(false);
            EndBottomRows(pgs, wc);

            await RunPageRegionEnd(pgs).ConfigureAwait(false);
            SetPagePositionEnd(pgs, pgs.CurrentPage.YOffset);
        }

        internal bool IsGrid { get { return _IsGrid; } }

        internal async Task RunPageFooter(Pages pgs, Row row, bool bLast)
        {
            BeginBeneath(pgs.Report);
            await RunPageFooterRows(pgs, row, bLast).ConfigureAwait(false);
            EndBeneath(pgs, false);
        }

        // A Footer that does not fit starts the next page before any of it prints, also one taller
        // than a page. One whose rows are not kept together does not: Footer.RunPage prints each
        // row where it fits.
        private async Task RunPageFooterRows(Pages pgs, Row row, bool bLast)
        {
            if (_Footer != null && (_Footer.RepeatOnNewPage || bLast))
            {
                Page p = pgs.CurrentPage;
                float height = await _Footer.HeightOfRows(pgs, row).ConfigureAwait(false);
                if (p.YOffset + height > pgs.BottomOfPage && !p.IsEmpty() && KeepsFooterRowsTogether)
                {
                    await RunPageBottomRows(pgs, row, false).ConfigureAwait(false);
                    p = RunPageNew(pgs, p);
                    await RunPageHeader(pgs, row, false, bLast ? FirstGroupNotAround(_Footer) : null).ConfigureAwait(false);
                }
                await _Footer.RunPage(pgs, row).ConfigureAwait(false);                
            }
            await RunPageBottomRows(pgs, row, bLast).ConfigureAwait(false);
        }

        // While the table runs, the page ends above the Footer's bottom rows, so every check of
        // what fits on a page keeps their room free. Not when they would leave no room at all.
        private async Task BeginBottomRows(Pages pgs, TableWorkClass wc, Row row)
        {
            if (_Footer == null || _Footer.BottomRows == 0)
                return;
            float height = await _Footer.HeightOfBottomRows(pgs, row).ConfigureAwait(false);
            if (pgs.BottomOfPage - height <= OwnerReport.TopOfPage)
                return;
            wc.PageBottom = pgs.BottomOfPage;
            wc.BottomRowsPage = null;
            pgs.BottomOfPage -= height;
        }

        private void EndBottomRows(Pages pgs, TableWorkClass wc)
        {
            if (wc.PageBottom > 0)
                pgs.BottomOfPage = wc.PageBottom;
            wc.PageBottom = 0;
        }

        // Prints the Footer's bottom rows at the foot of the current page, before the table leaves
        // it or, last, where the table ends. Once a page; and not on a page the table has drawn
        // nothing on, since the table does not leave that one.
        internal async Task RunPageBottomRows(Pages pgs, Row row, bool bLast)
        {
            if (!bLast && pgs.EnclosingRows.Count > 0)
                await RunEnclosingBottomRows(pgs).ConfigureAwait(false);
            if (_Footer == null || _Footer.BottomRows == 0)
                return;
            TableWorkClass wc = GetValue(pgs.Report);
            Page p = pgs.CurrentPage;
            if (wc.PageBottom == 0 || (wc.BottomRowsPage == p && wc.BottomRowsXOffset == p.XOffset) || (!bLast && p.IsEmpty()))
                return;

            float bottom = pgs.BottomOfPage;
            pgs.BottomOfPage = wc.PageBottom;
            float top = wc.PageBottom - await _Footer.HeightOfBottomRows(pgs, row).ConfigureAwait(false);
            if (p.YOffset < top)
                p.YOffset = top;
            await _Footer.RunPageBottomRows(pgs, row).ConfigureAwait(false);
            pgs.BottomOfPage = bottom;
            wc.BottomRowsPage = p;
            wc.BottomRowsXOffset = p.XOffset;
        }

        internal async Task<float> GetPageFooterHeight(Pages pgs, Row row)
        {
            // Calculate height of footer on every page
            float FooterHeight = 0;

            if (Footer != null && Footer.RepeatOnNewPage)
                FooterHeight += await Footer.HeightOfRows(pgs, row).ConfigureAwait(false);

            // Need add calculation for group footer which show on every page
            return FooterHeight;
        }

		// The outermost group that the rows of a footer are not in, or null when they are in every
		// group: the table's own Footer comes after its groups have ended, and a group's footer
		// after the groups within it. The headers those groups repeat on each new page are not
		// repeated on one such a row starts: a summary under a grouped listing that moved to a page
		// of its own printed there below the last group's header. With RepeatGroupHeaderAboveFooter
		// false a group's footer does not count as in its own group either.
		internal TableGroup FirstGroupNotAround(Footer footer)
		{
			if (_TableGroups == null || _TableGroups.Items.Count == 0)
				return null;
			if (footer.Parent is not TableGroup own)
				return _TableGroups.Items[0];
			if (!RepeatsGroupHeaderAboveFooter)
				return own;
			int within = _TableGroups.Items.IndexOf(own) + 1;
			return within > 0 && within < _TableGroups.Items.Count ? _TableGroups.Items[within] : null;
		}

		// The room a new page leaves for rows: from the top of the page, below the header and group
		// headers repeated on it (up to stoptg), to the bottom of the page.
		internal async Task<float> HeightOfNewPage(Pages pgs, Row row, TableGroup stoptg)
		{
			float height = pgs.BottomOfPage - OwnerReport.TopOfPage
				- await HeightOfRepeatedHeaders(pgs, row, stoptg).ConfigureAwait(false);
			if (pgs.EnclosingRows.Count > 0)
				height -= await HeightOfEnclosingHeaders(pgs).ConfigureAwait(false);
			return height;
		}

		private async Task<float> HeightOfRepeatedHeaders(Pages pgs, Row row, TableGroup stoptg)
		{
			float height = 0;
			if (_Header != null && (_Header.RepeatOnNewPage || _Header.HasRepeatingRows))
				height += await _Header.HeightOfRows(pgs, row, true).ConfigureAwait(false);
			if (_TableGroups != null)
			{
				foreach (TableGroup tg in _TableGroups.Items)
				{
					if (stoptg != null && tg == stoptg)
						break;
					if (tg.Header != null && (tg.Header.RepeatOnNewPage || tg.Header.HasRepeatingRows) && RepeatedHeaderRow(pgs.Report, tg, row, out Row headerRow))
						height += await tg.Header.HeightOfRows(pgs, headerRow, true).ConfigureAwait(false);
				}
			}
			return height;
		}

		// The record that the header tg repeats on a new page is run with: row, unless that is one of a
		// hidden instance, as the first record of a group around it can be. Then it is the first of the
		// instance that is shown. False where none is.
		private bool RepeatedHeaderRow(Report rpt, TableGroup tg, Row row, out Row headerRow)
		{
			headerRow = row;
			TableWorkClass wc = GetValue(rpt);
			if (!wc.HidesGroups)
				return true;
			GroupEntry ge = wc.Data.CurrentGroups[tg.Grouping.GetIndex(rpt)];
			if (wc.Data.Data.IndexOf(row, ge.StartRow, ge.EndRow - ge.StartRow + 1) < 0)
				headerRow = wc.Data.Data[ge.StartRow];
			return !ge.Hidden;
		}

		// A header or footer printed on each page holds back nothing it draws beneath: the
		// group, record or footer it breaks into goes on over it (see HoldBeneath).
		internal async Task RunPageHeader(Pages pgs, Row frow, bool bFirst, TableGroup stoptg)
		{
			BeginBeneath(pgs.Report);
			await RunPageHeaderRows(pgs, frow, bFirst, stoptg).ConfigureAwait(false);
			EndBeneath(pgs, false);
		}

		// The headers, on a page that something inside a row of other tables has started, of those
		// tables: a subreport that runs on to a new page prints under the page heading there as it
		// does on its first page. Each prints its own header and the headers repeated of the groups
		// its row is in, from the top of the page, the outermost first; what is inside goes on
		// below. A page a second subreport in the row comes to as well has them already.
		private static async Task RunEnclosingHeaders(Pages pgs)
		{
			Page page = pgs.CurrentPage;
			List<Pages.EnclosingRow> rows = pgs.EnclosingRows;
			int count = rows.Count;
			while (count > 0 && rows[count - 1].StartPage == page)
				count--;
			if (count == 0)
				return;
			if (!float.IsNaN(page.EnclosingHeadersEnd))
			{
				page.YOffset = Math.Max(page.YOffset, page.EnclosingHeadersEnd);
				return;
			}

			List<Pages.EnclosingRow> running = rows.GetRange(0, count);
			List<Pages.EnclosingRow> saved = rows.GetRange(0, rows.Count);
			var definition = pgs.Report.SaveReportDefinition();
			DrawingContainer container = pgs.Container;
			LayoutBlock block = pgs.CurrentBlock;
			float x = page.XOffset;
			rows.Clear();			// the headers' own rows are not inside these
			try
			{
				foreach (Pages.EnclosingRow outer in running)
				{
					if (outer.StartPage == page)
						continue;
					pgs.Report.SetReportDefinition(outer.Definition);
					pgs.Container = outer.Container;
					pgs.CurrentBlock = outer.Block;
					page.XOffset = 0;
					await outer.Table.RunPageHeader(pgs, outer.Row, false, outer.TableRow.FirstGroupNotAround()).ConfigureAwait(false);
				}
			}
			finally
			{
				rows.Clear();
				rows.AddRange(saved);
				pgs.Report.RestoreReportDefinition(definition);
				pgs.Container = container;
				pgs.CurrentBlock = block;
				page.XOffset = x;
			}
			page.EnclosingHeadersEnd = page.YOffset;
		}

		// Where this table, and those around it, last printed their bottom rows, to put back when
		// what ran since is taken off the page again: a subreport that runs on to another page
		// prints them on the page it leaves.
		internal List<(TableWorkClass Wc, Page Page, float XOffset)> MarkBottomRows(Pages pgs)
		{
			var mark = new List<(TableWorkClass, Page, float)>();
			void Add(Table t)
			{
				TableWorkClass wc = t.GetValue(pgs.Report);
				mark.Add((wc, wc.BottomRowsPage, wc.BottomRowsXOffset));
			}
			Add(this);
			foreach (Pages.EnclosingRow outer in pgs.EnclosingRows)
				Add(outer.Table);
			return mark;
		}

		internal static void RestoreBottomRows(List<(TableWorkClass Wc, Page Page, float XOffset)> mark)
		{
			foreach (var (wc, page, x) in mark)
			{
				wc.BottomRowsPage = page;
				wc.BottomRowsXOffset = x;
			}
		}

		// The bottom rows of the tables around a row that leaves the current page, once a page.
		private static async Task RunEnclosingBottomRows(Pages pgs)
		{
			Page page = pgs.CurrentPage;
			List<Pages.EnclosingRow> rows = pgs.EnclosingRows;
			if (rows.Count == 0 || page.EnclosingBottomRowsRun || page.IsEmpty())
				return;
			page.EnclosingBottomRowsRun = true;

			List<Pages.EnclosingRow> saved = rows.GetRange(0, rows.Count);
			var definition = pgs.Report.SaveReportDefinition();
			DrawingContainer container = pgs.Container;
			LayoutBlock block = pgs.CurrentBlock;
			float x = page.XOffset, y = page.YOffset;
			rows.Clear();
			try
			{
				foreach (Pages.EnclosingRow outer in saved)
				{
					pgs.Report.SetReportDefinition(outer.Definition);
					pgs.Container = outer.Container;
					pgs.CurrentBlock = outer.Block;
					page.XOffset = 0;
					await outer.Table.RunPageBottomRows(pgs, outer.Row, false).ConfigureAwait(false);
				}
			}
			finally
			{
				rows.Clear();
				rows.AddRange(saved);
				pgs.Report.RestoreReportDefinition(definition);
				pgs.Container = container;
				pgs.CurrentBlock = block;
				page.XOffset = x;
				page.YOffset = y;
			}
		}

		// The room the headers of the tables around this one take on a page it starts.
		private static async Task<float> HeightOfEnclosingHeaders(Pages pgs)
		{
			float height = 0;
			var definition = pgs.Report.SaveReportDefinition();
			try
			{
				foreach (Pages.EnclosingRow outer in pgs.EnclosingRows)
				{
					pgs.Report.SetReportDefinition(outer.Definition);
					height += await outer.Table.HeightOfRepeatedHeaders(pgs, outer.Row, outer.TableRow.FirstGroupNotAround()).ConfigureAwait(false);
				}
			}
			finally
			{
				pgs.Report.RestoreReportDefinition(definition);
			}
			return height;
		}

		private async Task RunPageHeaderRows(Pages pgs, Row frow, bool bFirst, TableGroup stoptg)
		{
			if (!bFirst && pgs.EnclosingRows.Count > 0)
				await RunEnclosingHeaders(pgs).ConfigureAwait(false);

			// Do the table headers
			bool isEmpty = pgs.CurrentPage.IsEmpty();

			if (_Header != null && (_Header.RepeatOnNewPage || _Header.HasRepeatingRows || bFirst))
			{
                await _Header.RunPage(pgs, frow, !bFirst).ConfigureAwait(false);
				if (isEmpty)
					pgs.CurrentPage.SetEmpty();		// Consider this empty of data
			}
			
			if (bFirst)							// the very first time we'll output the header (and not consider page empty)
				return;

			if (_TableGroups == null)
			{
				pgs.CurrentPage.SetEmpty();		// Consider this empty of data
				return;
			}

			// Do the group headers
			foreach (TableGroup tg in _TableGroups.Items)
			{
				if (stoptg != null && tg == stoptg)
					break;
				if (tg.Header != null)
				{
					if ((tg.Header.RepeatOnNewPage || tg.Header.HasRepeatingRows) && RepeatedHeaderRow(pgs.Report, tg, frow, out Row headerRow))
					{
                        await tg.Header.RunPage(pgs, headerRow, true).ConfigureAwait(false);
					}
				}
			}

			pgs.CurrentPage.SetEmpty();		// Consider this empty of data

			return;
		}

		async Task RunPrep(Report rpt, Row row, TableWorkClass wc)
		{
			GroupEntry[] currentGroups; 

			// The detail rows' sort, with any interactive sort on them (or on their group).
			List<SortBy> detailSort = _Details == null ? null : rpt.EffectiveSort(_Details.Sorting, this, _Details.Grouping);

			// We have some data
			if (_TableGroups != null || 
				(_Details != null &&
				 (detailSort != null ||
				 _Details.Grouping != null)))		// fix up the data
			{
				List<Row> saveData = wc.Data.Data;
				Grouping gr;
				List<SortBy> srt; 
				if (_Details == null)
				{
					gr = null;  srt = null;
				}
				else
				{
					gr = _Details.Grouping;
					srt = detailSort;
				}

				wc.Data = new Rows(rpt, _TableGroups, gr, srt);
				if (srt != null && (_TableGroups != null || gr != null))
				{
					// Number the rows in the detail sort order before the group expressions see them.
					var pre = new Rows(rpt, null, null, srt);
					pre.Data = saveData;
					await pre.SortAsync().ConfigureAwait(false);
				}
				wc.Data.Data = saveData;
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
			else if (_TableGroups != null)
			{
				int count = _TableGroups.Items.Count;
				if (_Details != null && _Details.Grouping != null)
					count++;

				currentGroups = new GroupEntry[count];
			}
			else
				currentGroups = new GroupEntry[1];

			wc.Data.CurrentGroups = currentGroups;

			await SortGroups(rpt, wc.Groups, wc).ConfigureAwait(false);
			if (wc.RecursiveGroup == null)		// a recursive group's rows are already in its hierarchy's order
				GroupEntrySort.ArrangeRows(wc.Data, wc.Groups);
		}

		// A table group's Visibility hides an instance with everything in it: its header, the groups and
		// records within it, its footer and its page breaks. The table is laid out as if the instance
		// were not there: what comes before it is followed by what comes after it. Its records are still
		// in the data, and count in the aggregates of the groups around it and of the table. The
		// Visibility of Details with a Grouping hides an instance of that in the same way.
		//
		// Pages show a group with a ToggleItem as it stands: as its Hidden says until it is clicked.
		// The flowing formats run it either way, as they do such records (see Details.Run).
		//
		// A group's Filters leave out instances in the same way, whatever the format.
		private async Task HideGroups(Report rpt, TableWorkClass wc, bool paged)
		{
			wc.ShownGroups = wc.Groups;
			bool leavesOut = _TableGroups?.Items.Exists(tg => tg.Visibility?.Hidden != null || tg.Grouping.Filters != null) == true
				|| _Details?.Grouping != null && (_Details.Visibility?.Hidden != null || _Details.Grouping.Filters != null);
			if (wc.RecursiveGroup != null || !leavesOut)
				return;
			wc.ShownGroups = await ShownGroups(rpt, wc, wc.Groups, paged).ConfigureAwait(false);
		}

		private async Task<List<GroupEntry>> ShownGroups(Report rpt, TableWorkClass wc, List<GroupEntry> groupEntries, bool paged)
		{
			groupEntries = await FilterGroups(rpt, wc, groupEntries).ConfigureAwait(false);
			List<GroupEntry> shown = null;		// until one is hidden, all are
			for (int i = 0; i < groupEntries.Count; i++)
			{
				GroupEntry ge = groupEntries[i];
				// Hidden can hold an aggregate of the instance, or of one around it.
				wc.Data.CurrentGroups[ge.Group.GetIndex(rpt)] = ge;
				if (ge.NestedGroup.Count > 0)
					RunGroupsSetGroups(rpt, wc, ge);

				Visibility v = ge.Group.Parent is TableGroup tg ? tg.Visibility : _Details?.Visibility;
				if (v != null && (paged || v.ToggleItem == null)
					&& await v.IsHidden(rpt, wc.Data.Data[ge.StartRow]).ConfigureAwait(false))
				{
					ge.Hidden = wc.HidesGroups = true;
					shown ??= groupEntries.GetRange(0, i);
					continue;
				}
				shown?.Add(ge);
				if (ge.NestedGroup.Count > 0)
					ge.ShownGroups = await ShownGroups(rpt, wc, ge.NestedGroup, paged).ConfigureAwait(false);
			}
			return shown ?? groupEntries;
		}

		// The instances that their group's Filters keep.
		private static async Task<List<GroupEntry>> FilterGroups(Report rpt, TableWorkClass wc, List<GroupEntry> groupEntries)
		{
			Filters filters = groupEntries.Count > 0 ? groupEntries[0].Group?.Filters : null;
			if (filters == null)
				return groupEntries;

			List<GroupEntry> kept = await filters.ApplyToGroups(rpt, groupEntries, ge =>
			{
				wc.Data.CurrentGroups[ge.Group.GetIndex(rpt)] = ge;
				return wc.Data.Data[ge.StartRow];
			}).ConfigureAwait(false);
			if (kept.Count < groupEntries.Count)
			{
				wc.HidesGroups = true;
				var keptSet = new HashSet<GroupEntry>(kept);
				foreach (GroupEntry ge in groupEntries)
					ge.Hidden = !keptSet.Contains(ge);
			}
			return kept;
		}

		private async Task SortGroups(Report rpt, List<GroupEntry> groupEntries, TableWorkClass wc)
		{
			GroupEntry fge = (GroupEntry) (groupEntries[0]);
			if (fge.Sort != null)
			{
				FirstGroupsRow(rpt, wc, fge);
				await GroupEntrySort.SortAsync(rpt, wc.Data, groupEntries).ConfigureAwait(false);
			}

			// drill down into nested groups, whose sorts can hold an aggregate of the instance around them
			foreach (GroupEntry ge in groupEntries)
			{
				if (ge.NestedGroup.Count > 0)
				{
					if (ge.Group != null)	// the top of a recursive group's hierarchy has none
						wc.Data.CurrentGroups[ge.Group.GetIndex(rpt)] = ge;
					await SortGroups(rpt, ge.NestedGroup, wc).ConfigureAwait(false);
				}
			}
		}

		private async Task PrepGroups(Report rpt, TableWorkClass wc)
		{
			wc.RecursiveGroup = null;		
			if (_TableGroups == null)
			{	// no tablegroups; check to ensure details is grouped
				if (_Details == null || _Details.Grouping == null)
					return;			// no groups to prepare
			}

			int i=0;
			// 1) Build array of all GroupExpression objects
            List<GroupExpression> gea = new List<GroupExpression>();
			//    count the number of groups
			int countG=0;
			if (_TableGroups != null)
				countG = _TableGroups.Items.Count;
			
			Grouping dg=null;
			List<SortBy> ds=null;
			if (_Details != null && _Details.Grouping != null)
			{
				dg = _Details.Grouping;
				ds = rpt.EffectiveSort(_Details.Sorting, this, dg);
				countG++;
			}
			GroupEntry[] currentGroups = new GroupEntry[countG++];
			if (_TableGroups != null)
			{	// add in the groups for the tablegroup
				foreach (TableGroup tg in _TableGroups.Items)
				{
					if (tg.Grouping.ParentGroup != null)
						wc.RecursiveGroup = tg.Grouping;
					tg.Grouping.SetIndex(rpt, i);		// set the index of this group (so we can find the GroupEntry)
					currentGroups[i++] = new GroupEntry(tg.Grouping, rpt.EffectiveSort(tg.Sorting, tg.Grouping), 0);
					foreach (GroupExpression ge in tg.Grouping.GroupExpressions.Items)
					{
						gea.Add(ge);
					}
				}
			}
			if (dg != null)
			{	// add in the groups for the details grouping
				if (dg.ParentGroup != null)
					wc.RecursiveGroup = dg;
				dg.SetIndex(rpt, i);		// set the index of this group (so we can find the GroupEntry)
				currentGroups[i++] = new GroupEntry(dg, ds, 0);
				foreach (GroupExpression ge in dg.GroupExpressions.Items)
				{
					gea.Add(ge);
				}
			}

			if (wc.RecursiveGroup != null)
			{
				if (gea.Count != 1)		// Limitiation of implementation
					throw new Exception(Strings.Table_Error_RecursiveGroupsMustOnlyGroupDefinition);

                await PrepRecursiveGroup(rpt, wc).ConfigureAwait(false);	// only one group and it's recursive: optimization 
				return;
			}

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
				foreach (GroupExpression ge in gea)
				{
					if (((Grouping)(ge.Parent.Parent)).ParentGroup == null)	
						grpValues[i++] = await ge.Expression.Evaluate(rpt, row).ConfigureAwait(false);
					else
						grpValues[i++] = null;	// Want all the parentGroup to evaluate equal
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

		private async Task PrepRecursiveGroup(Report rpt, TableWorkClass wc)
		{
			// Prepare for processing recursive group
			Grouping g = wc.RecursiveGroup;
			IExpr parentExpr = g.ParentGroup;
			GroupExpression gexpr = g.GroupExpressions.Items[0] as GroupExpression;
			IExpr groupExpr = gexpr.Expression;
			TypeCode tc = groupExpr.GetTypeCode();
            List<Row> odata = new List<Row>(wc.Data.Data);			// this is the old data that we'll recreate using the recursive hierarchy
            List<Row> newrows = new List<Row>(odata.Count);

			// For now we assume on a single top of tree (and it must sort first as null)
			//   spec is incomplete: should have ability to specify starting value of tree
			// TODO: pull all of the rows that start with null
			newrows.Add(odata[0]);					// add the starting row
			odata.RemoveAt(0);						//   remove olddata

			// we need to build the group entry stack
			// Build the initial one
			wc.Groups = new List<GroupEntry>();
			GroupEntry ge = new GroupEntry(null,null, 0);
			ge.EndRow = odata.Count-1;
			wc.Groups.Add(ge);				// top group

            List<GroupEntry> ges = new List<GroupEntry>();
			ges.Add(ge);

			// loop thru the rows and find their children
			//   we place the children right after the parent
			//   this reorders the rows in the form of the hierarchy
			Row r;
			RecursiveCompare rc = new RecursiveCompare(rpt, parentExpr, tc, groupExpr);
			for (int iRow=0; iRow < newrows.Count; iRow++)	// go thru the temp rows
			{
				r = newrows[iRow];
				
				r.GroupEntry = ge = new GroupEntry(g, null, iRow);	// TODO: sort for this group??
				r.GroupEntry.EndRow = iRow;

				// pull out all the rows that match this value
				int iMainRow = await rc.BinarySearchAsync(odata, r).ConfigureAwait(false);
				if (iMainRow < 0)
				{
					for (int i=0; i <= r.Level+1 && i < ges.Count; i++)
					{
						ge = ges[i] as GroupEntry;
						Row rr = newrows[ge.StartRow];	// start row has the base level of group	
						if (rr.Level < r.Level)					
							ge.EndRow = iRow;
					}
					continue;
				}

				// look backward for starting row; 
				//   in case of duplicates, BinarySearch can land on any of the rows
                object cmpvalue = await groupExpr.Evaluate(rpt, r).ConfigureAwait(false);

				int sRow = iMainRow-1;
				while (sRow >= 0)
				{
					object v = await parentExpr.Evaluate(rpt, odata[sRow]).ConfigureAwait(false);
					if (Filter.ApplyCompare(tc, cmpvalue, v) != 0)
						break;
					sRow--;
				}
				sRow++;		// adjust; since we went just prior it
				// look forward for ending row
				int eRow = iMainRow+1;
				while (eRow < odata.Count)
				{
					object v = await parentExpr.Evaluate(rpt, odata[eRow]).ConfigureAwait(false);
					if (Filter.ApplyCompare(tc, cmpvalue, v) != 0)
						break;
					eRow++;
				}
				// Build a group entry for this
				GroupEntry ge2 = ges[r.Level] as GroupEntry;
				ge2.NestedGroup.Add(ge);
				if (r.Level+1 >= ges.Count)	// ensure we have room in the array (based on level)
					ges.Add(ge);						// add to the array
				else
				{
					ges[r.Level+1] = ge;				// put this in the array
				}

				// add all of them in; want the same order for these rows.
				int offset=1;
				for (int tRow=sRow ; tRow < eRow; tRow++)
				{
					Row tr = odata[tRow];
					tr.Level = r.Level+1;
					newrows.Insert(iRow+offset, tr);
					offset++;	
				}
				// remove from old data
				odata.RemoveRange(sRow, eRow-sRow);
			}

			// update the groupentries for the very last row
			int lastrow = newrows.Count-1;
			r = newrows[lastrow];
			for (int i=0; i < r.Level+1 && i < ges.Count; i++)
			{
				ge = ges[i] as GroupEntry;
				ge.EndRow = lastrow;
			}

			wc.Data.Data = newrows;		// we've completely replaced the rows
			return;
		}

		private async Task RunGroups(IPresent ip, List<GroupEntry> groupEntries, TableWorkClass wc)
		{
			if (groupEntries.Count == 0)		// all hidden
				return;
			Report rpt = ip.Report();
			GroupEntry fge = (GroupEntry) (groupEntries[0]);
			if (fge.Group != null)
				ip.GroupingStart(fge.Group);

			foreach (GroupEntry ge in groupEntries)
			{
				// set the group entry value
				int index;
				if (ge.Group != null)	// groups?
				{
					ip.GroupingInstanceStart(ge.Group);
					ge.Group.ResetHideDuplicates(rpt);	// reset duplicate checking
					index = ge.Group.GetIndex(rpt);	// yes
				}
				else					// no; must be main dataset
					index = 0;
				wc.Data.CurrentGroups[index] = ge;

				if (ge.NestedGroup.Count > 0)
					RunGroupsSetGroups(rpt, wc, ge);

				// Handle the group header
				if (ge.Group != null && ge.Group.Parent != null)
				{
					TableGroup tg = ge.Group.Parent as TableGroup;
					if (tg != null && tg.Header != null)
					{
						// Calculate the number of table rows below this group; header, footer, details count
						if (ge.NestedGroup.Count > 0)
							wc.GroupNestCount = RunGroupsCount(ge.ShownGroups, 0);
						else
							wc.GroupNestCount = (ge.EndRow - ge.StartRow + 1) * DetailsCount;
                        await tg.Header.Run(ip, wc.Data.Data[ge.StartRow]).ConfigureAwait(false);
						wc.GroupNestCount = 0;
					}
				}
				// Handle the nested groups if any
				if (ge.NestedGroup.Count > 0)
                    await RunGroups(ip, ge.ShownGroups, wc).ConfigureAwait(false);
				// If no nested groups then handle the detail rows for the group
				else if (_Details != null)
				{
					if (ge.Group != null &&
						ge.Group.Parent as TableGroup == null)
					{   // Group defined on table; means that Detail rows only put out once per group
                        await _Details.Run(ip, wc.Data, ge.StartRow, ge.StartRow).ConfigureAwait(false);
					}
					else
                        await _Details.Run(ip, wc.Data, ge.StartRow, ge.EndRow).ConfigureAwait(false);
				}

				// Do the group footer
				if (ge.Group != null)
				{
					if (ge.Group.Parent != null)
					{
						TableGroup tg = ge.Group.Parent as TableGroup;	// detail groups will result in null
						if (tg != null && tg.Footer != null)
                            await tg.Footer.Run(ip, wc.Data.Data[ge.EndRow]).ConfigureAwait(false);
					}
					ip.GroupingInstanceEnd(ge.Group);
				}
			}
			if (fge.Group != null)
				ip.GroupingEnd(fge.Group);
		}

        // after is the group instance that prints next once the last of groupEntries has, an
        // instance of an enclosing group; null when an enclosing group's footer comes first, or
        // nothing does.
        private async Task RunGroupsPage(Pages pgs, TableWorkClass wc, List<GroupEntry> groupEntries, float groupHeight, GroupEntry after)
		{
			if (groupEntries.Count == 0)		// all hidden
				return;
			Report rpt = pgs.Report;
			int endRow = groupEntries[groupEntries.Count - 1].EndRow;
			for (int i = 0; i < groupEntries.Count; i++)
			{
				GroupEntry ge = groupEntries[i];
				GroupEntry next = i + 1 < groupEntries.Count ? groupEntries[i + 1] : after;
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
					RunGroupsSetGroups(rpt, wc, ge);

				// Handle the group header
				TableGroup tg = ge.Group?.Parent as TableGroup;	// detail groups will result in null

				if (ge.Group != null)
				{
                     //   if (ge.Group.PageBreakAtStart && !pgs.CurrentPage.IsEmpty())
					 // Add check PageBreakCondition not only PageBreakAtStart
                    if (ge.Group.PageBreakAtStart && await ge.Group.PageBreakCondition(rpt, wc.Data.Data[ge.StartRow], ge.Group.PageBreakAtStart).ConfigureAwait(false) && !pgs.CurrentPage.IsEmpty())
                    {
                        await RunPageBottomRows(pgs, wc.Data.Data[ge.StartRow], false).ConfigureAwait(false);
						RunPageNew(pgs, pgs.CurrentPage);
						if (ge.Group.PageBreak != null)
							await ge.Group.PageBreak.AfterBreak(pgs, wc.Data.Data[ge.StartRow]).ConfigureAwait(false);
                        await RunPageHeader(pgs, wc.Data.Data[ge.StartRow], false, tg).ConfigureAwait(false);
					}
					await ge.Group.RunPageName(pgs, wc.Data.Data[ge.StartRow]).ConfigureAwait(false);
				}

				if (tg != null && tg.KeepTogether && !pgs.CurrentPage.IsEmpty() && !BreaksPageWithin(tg))
					await RunGroupKeptTogether(pgs, wc, ge, tg, endRow, groupHeight, next).ConfigureAwait(false);
				else if (tg?.Header != null && KeepsGrownDetailRowsTogether && !pgs.CurrentPage.IsEmpty())
					await RunGroupKeptTogether(pgs, wc, ge, tg, endRow, groupHeight, next, headerOnly: true).ConfigureAwait(false);
				else
					await RunGroupPage(pgs, wc, ge, tg, endRow, groupHeight, next).ConfigureAwait(false);

				if (ge.Group != null && ge.Group.Parent != null)
				{
					// PageBreakCondition gates the break at the end as it does the one at the start,
					// tested on the instance's last row, the one the break comes after.
					// A break Between the group's instances is not made after the last of them.
					bool between = ge.Group.PageBreak?.Between == true;
					if (ge.Group.PageBreakAtEnd && !pgs.CurrentPage.IsEmpty()
						&& (!between || (next != null && next.Group == ge.Group))
						&& await ge.Group.PageBreakCondition(rpt, wc.Data.Data[ge.EndRow], true).ConfigureAwait(false))
					{
                        await RunPageBottomRows(pgs, wc.Data.Data[ge.EndRow], false).ConfigureAwait(false);
						RunPageNew(pgs, pgs.CurrentPage);
						if (ge.Group.PageBreak != null)
							await ge.Group.PageBreak.AfterBreak(pgs, wc.Data.Data[ge.EndRow]).ConfigureAwait(false);
						// The new page starts with the next group, at this level or an enclosing one, so its
						// header is that group's, with the first instance within it at each level, and the
						// group headers repeated are those of the groups around it. The groups just finished
						// are put back for what is left of them. With an enclosing group's footer to come
						// first, the page starts in the groups just finished.
						GroupEntry[] finished = (GroupEntry[]) wc.Data.CurrentGroups.Clone();
						Row first = next != null ? FirstGroupsRow(rpt, wc, next) : wc.Data.Data[ge.StartRow];
                        await RunPageHeader(pgs, first, false, next != null ? next.Group.Parent as TableGroup : tg).ConfigureAwait(false);
						Array.Copy(finished, wc.Data.CurrentGroups, finished.Length);
					}
				}

			}
		}

		// A group's header, the groups or detail rows it holds, and its footer.
		private async Task RunGroupPage(Pages pgs, TableWorkClass wc, GroupEntry ge, TableGroup tg, int endRow, float groupHeight, GroupEntry next)
		{
			// The group instance's document-map label points at the first thing it draws. Run again
			// on a new page (RunGroupKeptTogether), it starts again with what was taken off.
			int documentMap = ge.Group == null ? -1
				: await ge.Group.BeginDocumentMap(pgs.Report, wc.Data.Data[ge.StartRow]).ConfigureAwait(false);
			try
			{
				await RunGroupPageContents(pgs, wc, ge, tg, endRow, groupHeight, next).ConfigureAwait(false);
			}
			finally
			{
				pgs.Report.EndDocumentMapScope(documentMap);
			}
		}

		private async Task RunGroupPageContents(Pages pgs, TableWorkClass wc, GroupEntry ge, TableGroup tg, int endRow, float groupHeight, GroupEntry next)
		{
			// What the header draws beneath, the groups or detail rows within it print over; its
			// footer prints below it.
			BeginBeneath(pgs.Report);
			if (tg != null && tg.Header != null)
			{
				// Calculate the number of table rows below this group; header, footer, details count
				if (ge.NestedGroup.Count > 0)
					wc.GroupNestCount = RunGroupsCount(ge.ShownGroups, 0);
				else
					wc.GroupNestCount = (ge.EndRow - ge.StartRow + 1) * DetailsCount;

				await tg.Header.RunPage(pgs, wc.Data.Data[ge.StartRow]).ConfigureAwait(false);
				wc.GroupNestCount = 0;
			}
			float footerHeight = await RunGroupsFooterHeight(pgs, wc, ge).ConfigureAwait(false);


            if (ge.EndRow == endRow && (  Footer != null ? !Footer.RepeatOnNewPage: true))
            {
                footerHeight += groupHeight;
                }

			// Handle the nested groups if any; after the last of them comes this group's footer, or
			// the group after it when the footer prints nothing
			if (ge.NestedGroup.Count > 0)
			{
				bool footer = tg?.Footer != null && await PrintsAt(pgs.Report, tg.Footer, wc.Data.Data[ge.EndRow]).ConfigureAwait(false);
                await RunGroupsPage(pgs, wc, ge.ShownGroups, footerHeight, footer ? null : next).ConfigureAwait(false);
			}
			// If no nested groups then handle the detail rows for the group
			else if (_Details != null)
			{
				if (ge.Group != null &&
					ge.Group.Parent as TableGroup == null)
				{   // Group defined on table; means that Detail rows only put out once per group
                    await _Details.RunPage(pgs, wc.Data, ge.StartRow, ge.StartRow, footerHeight).ConfigureAwait(false);
				}
				else
				{
                    await _Details.RunPage(pgs, wc.Data, ge.StartRow, ge.EndRow, footerHeight).ConfigureAwait(false);
				}
			}
			else	// When no details we need to figure out whether any more fits on a page
			{
				Page p = pgs.CurrentPage;
				if (p.YOffset + footerHeight > pgs.BottomOfPage && !p.IsEmpty()) //	Do we need new page to fit footer?
				{
                    await RunPageBottomRows(pgs, wc.Data.Data[ge.EndRow], false).ConfigureAwait(false);
					p = RunPageNew(pgs, p);
                    await RunPageHeader(pgs, wc.Data.Data[ge.EndRow], false,
						RepeatsGroupHeaderAboveFooter || tg?.Footer == null ? null : tg).ConfigureAwait(false);
				}
			}

			EndBeneath(pgs);

			// Do the group footer
			if (tg != null && tg.Footer != null)
			{
				BeginBeneath(pgs.Report);
                await tg.Footer.RunPage(pgs, wc.Data.Data[ge.EndRow]).ConfigureAwait(false);
				EndBeneath(pgs);
			}
		}

		// A group kept together that ran past the bottom of a page already holding something is
		// taken off that page and run again from the top of the next, as a row kept together is
		// (TableRow.RunPage): its height is not known until it has run, since its rows grow and a
		// group within it may move on itself. One that does not fit on a page of its own runs
		// across the break from the top of the next page.
		//
		// With headerOnly, only its header is kept, with the group's first record: the group is run
		// again where that record was moved off the page the header is on (KeepsGrownDetailRowsTogether).
		private async Task RunGroupKeptTogether(Pages pgs, TableWorkClass wc, GroupEntry ge, TableGroup tg, int endRow, float groupHeight, GroupEntry next, bool headerOnly = false)
		{
			PageMark start = MarkPage(pgs);
			Page page = start.Page;
			Row first = FirstGroupsRow(pgs.Report, wc, ge);		// the first it prints, as Details knows it by
			if (headerOnly)
				wc.MovedFrom.Remove(first);

			await RunGroupPage(pgs, wc, ge, tg, endRow, groupHeight, next).ConfigureAwait(false);

			if (headerOnly && !(wc.MovedFrom.TryGetValue(first, out Page from) && from == page))
				return;
			bool overflowed = pgs.CurrentPage == page
				? page.XOffset == start.X && page.YOffset > pgs.BottomOfPage
				: start.LastPage && OwnerReport.Body.Columns <= 1;	// only pages the group itself started
			bool forFooter = false;
			if (!overflowed && !headerOnly && pgs.CurrentPage == page && page.XOffset == start.X)
				overflowed = forFooter = await FooterOverflowsAfter(pgs, wc, ge).ConfigureAwait(false);
			if (!overflowed)
				return;

			TakeBackTo(pgs, start);
			ge.Group.ResetHideDuplicates(pgs.Report);

			await RunPageBottomRows(pgs, first, false).ConfigureAwait(false);
			RunPageNew(pgs, page);
			await RunPageHeader(pgs, first, false, tg).ConfigureAwait(false);
			if (headerOnly)
				wc.MovedWithHeader = first;
			await RunGroupPage(pgs, wc, ge, tg, endRow, groupHeight, next).ConfigureAwait(false);

			// A last group moved for the footer under it, which does not fit under it on the new
			// page either, gains nothing there: it goes back where it was.
			if (forFooter && await FooterOverflowsAfter(pgs, wc, ge).ConfigureAwait(false))
			{
				TakeBackTo(pgs, start);
				ge.Group.ResetHideDuplicates(pgs.Report);
				await RunGroupPage(pgs, wc, ge, tg, endRow, groupHeight, next).ConfigureAwait(false);
			}
		}

		// Whether the table's Footer, run under a group kept together that is the last thing the table
		// prints before it, would leave the page (KeepsLastGroupWithFooter). Its rows count in turn up to the
		// first that holds a subreport, and none from one that starts a new page on purpose: the
		// rest of the footer prints where it fits, as before. The rows are run to find out, as
		// they can grow, and taken off again: the footer prints in its own turn after the groups.
		private async Task<bool> FooterOverflowsAfter(Pages pgs, TableWorkClass wc, GroupEntry ge)
		{
			if (!KeepsLastGroupWithFooter || _Footer == null || _Footer.RepeatOnNewPage
				|| !IsLastShown(wc, ge))
				return false;
			Row last = wc.Data.Data[wc.Data.Data.Count - 1];
			Page page = pgs.CurrentPage;
			PageMark end = MarkPage(pgs);
			bool overflowed = false;
			List<TableRow> rows = _Footer.TableRows.Items;
			for (int i = 0; i < rows.Count - _Footer.BottomRows && !overflowed; i++)
			{
				TableRow tr = rows[i];
				if (tr.Visibility != null && await tr.Visibility.IsHidden(pgs.Report, last).ConfigureAwait(false))
					continue;
				if (await tr.BreaksPage(pgs, last, true).ConfigureAwait(false))
					break;
				float h = await tr.HeightOfRow(pgs, last).ConfigureAwait(false);
				if (page.YOffset + h > pgs.BottomOfPage)
					overflowed = true;
				else
				{
					await tr.RunPage(pgs, last).ConfigureAwait(false);
					overflowed = pgs.CurrentPage != page || page.YOffset > pgs.BottomOfPage;
				}
				if (tr.HoldsSubreport)
					break;
			}
			TakeBackTo(pgs, end);
			return overflowed;
		}

		// Whether no group prints after ge has: it is the last one shown, at its level and around it.
		private static bool IsLastShown(TableWorkClass wc, GroupEntry ge)
		{
			for (List<GroupEntry> g = wc.ShownGroups; g.Count > 0; g = g[g.Count - 1].ShownGroups)
				if (g[g.Count - 1] == ge)
					return true;
			return false;
		}

		// Where the table has come to on a page, to take back what it prints after that.
		internal sealed class PageMark
		{
			internal Page Page;
			internal bool LastPage;
			internal float X, Y;
			internal List<(TableWorkClass Wc, Page Page, float XOffset)> BottomRows;
			internal Page.Contents Contents;
			internal string PageName, ReportPageName;
			internal int DocumentMapDepth;
			internal List<DocumentMapLabel> PendingDocumentMap;
		}

		internal PageMark MarkPage(Pages pgs)
		{
			Page page = pgs.CurrentPage;
			var documentMap = pgs.Report.SnapshotDocumentMap();
			return new PageMark
			{
				Page = page, LastPage = page == pgs.LastPage, X = page.XOffset, Y = page.YOffset,
				BottomRows = MarkBottomRows(pgs),
				Contents = page.MarkContents(),
				PageName = page.PageName, ReportPageName = pgs.Report.PageName,
				DocumentMapDepth = documentMap.Depth, PendingDocumentMap = documentMap.Pending
			};
		}

		// Takes off what was printed after the mark, on its page and those started since.
		internal void TakeBackTo(Pages pgs, PageMark mark)
		{
			while (pgs.LastPage != mark.Page)
				pgs.RemoveLastPage();
			pgs.CurrentPage = mark.Page;
			mark.Page.RemoveContentsAfter(mark.Contents);
			mark.Page.XOffset = mark.X;
			mark.Page.YOffset = mark.Y;
			mark.Page.PageName = mark.PageName;
			pgs.Report.PageName = mark.ReportPageName;
			pgs.Report.RestoreDocumentMap(mark.DocumentMapDepth, mark.PendingDocumentMap);
			RestoreBottomRows(mark.BottomRows);	// the bottom rows printed since were taken off too
		}

		// Details has moved the first record of a group off a page (KeepsGrownDetailRowsTogether).
		internal void FirstRecordMoved(Report rpt, Row record, Page from)
		{
			GetValue(rpt).MovedFrom[record] = from;
		}

		// Whether the record has been moved to a new page with the header of the group it is the first of.
		internal bool StaysUnderHeader(Report rpt, Row record)
		{
			return GetValue(rpt).MovedWithHeader == record;
		}

		// Whether a group's footer prints a row for the instance ending at row: not all of its
		// rows are hidden, as a suppressed one's are.
		private static async Task<bool> PrintsAt(Report rpt, Footer footer, Row row)
		{
			foreach (TableRow tr in footer.TableRows.Items)
				if (tr.Visibility == null || !await tr.Visibility.IsHidden(rpt, row).ConfigureAwait(false))
					return true;
			return false;
		}

		// Whether a page is broken on purpose inside the group, by a group within it or by its
		// detail rows: the group then spans pages by design, and is not moved for it.
		private bool BreaksPageWithin(TableGroup tg)
		{
			List<TableGroup> groups = _TableGroups.Items;
			for (int i = groups.IndexOf(tg) + 1; i < groups.Count; i++)
			{
				Grouping g = groups[i].Grouping;
				if (g != null && (g.PageBreakAtStart || g.PageBreakAtEnd))
					return true;
			}
			Grouping dg = _Details?.Grouping;
			return dg != null && (dg.PageBreakAtStart || dg.PageBreakAtEnd);
		}

		private async Task<float> RunGroupsFooterHeight(Pages pgs, TableWorkClass wc, GroupEntry ge)
		{
			Grouping g = ge.Group;
			if (g == null)
				return 0;

			TableGroup tg = g.Parent as TableGroup;		// detail groups will result in null
			if (tg == null || tg.Footer == null)
				return 0;

			// A footer taller than a page is paged row by row (Footer.RunPage), so the last
			// detail row is not moved to a new page to make room for all of it.
			float height = await tg.Footer.HeightOfRows(pgs, wc.Data.Data[ge.EndRow]).ConfigureAwait(false);
			return tg.Footer.TallerThanPage(pgs, height) ? 0 : height;
		}

        private int RunGroupsCount(List<GroupEntry> groupEntries, int count)
		{
			foreach (GroupEntry ge in groupEntries)
			{
				Grouping g = ge.Group;
				if (g != null)
				{
					TableGroup tg = g.Parent as TableGroup;
					if (tg != null)
						count += (tg.HeaderCount + tg.FooterCount);
				}
				if (ge.NestedGroup.Count > 0)
					count = RunGroupsCount(ge.ShownGroups, count);
				else
					count += (ge.EndRow - ge.StartRow + 1) * DetailsCount;
			}
			return count;
		}

		// The table's header runs before any group has started. Its aggregates scoped to a group
		// take the first instance at each level, the groups of the first row the table prints,
		// as a header repeated on a later page takes the groups of the first row on that page.
		// Returns that row.
		private Row FirstGroupsRow(Report rpt, TableWorkClass wc)
		{
			if (wc.RecursiveGroup != null || wc.Groups == null || wc.Groups.Count == 0)
				return wc.Data.Data[0];
			return FirstGroupsRow(rpt, wc, wc.ShownGroups.Count > 0 ? wc.ShownGroups[0] : wc.Groups[0]);
		}

		// Makes a group instance, and the first instance within it at each level below, the
		// current ones before it has run, and returns its first row.
		private Row FirstGroupsRow(Report rpt, TableWorkClass wc, GroupEntry ge)
		{
			wc.Data.CurrentGroups[ge.Group == null ? 0 : ge.Group.GetIndex(rpt)] = ge;
			return wc.Data.Data[RunGroupsSetGroups(rpt, wc, ge).StartRow];
		}

		// Makes the first instance within ge at each level below the current one, and returns the
		// innermost: the first that is shown, or just the first where all are hidden.
        private static GroupEntry RunGroupsSetGroups(Report rpt, TableWorkClass wc, GroupEntry ge)
		{
			while (ge.NestedGroup.Count > 0)
			{
				ge = ge.ShownGroups.Count > 0 ? ge.ShownGroups[0] : ge.NestedGroup[0];
				wc.Data.CurrentGroups[ge.Group.GetIndex(rpt)] = ge;
			}
			return ge;
		}

		private async Task RunRecursiveGroups(IPresent ip, TableWorkClass wc)
		{
			List<Row> rows=wc.Data.Data;
			Row r;

			// Get any header/footer information for use in loop
			Header header=null;
			Footer footer=null;
			TableGroup tg = wc.RecursiveGroup.Parent as TableGroup;
			if (tg != null)
			{
				header = tg.Header;
				footer = tg.Footer;
			}

			bool bHeader = true;
			for (int iRow=0; iRow < rows.Count; iRow++)
			{
				r = rows[iRow];
				wc.Data.CurrentGroups[0] = r.GroupEntry;
				wc.GroupNestCount = r.GroupEntry.EndRow - r.GroupEntry.StartRow;
				if (bHeader)
				{
					bHeader = false;
					if (header != null)
                        await header.Run(ip, r).ConfigureAwait(false);
				}

				if (_Details != null)
				{
                    await _Details.Run(ip, wc.Data, iRow, iRow).ConfigureAwait(false);
				}

				// determine need for group headers and/or footers
				if (iRow < rows.Count - 1)
				{
					Row r2 = rows[iRow+1];
					if (r.Level > r2.Level)
					{
						if (footer != null)
                            await footer.Run(ip, r).ConfigureAwait(false);
					}
					else if (r.Level < r2.Level)
						bHeader = true;
				}
			}
			if (footer != null)
                await footer.Run(ip, rows[rows.Count-1] as Row).ConfigureAwait(false);
		}

		private async Task RunRecursiveGroupsPage(Pages pgs, TableWorkClass wc)
		{
			List<Row> rows=wc.Data.Data;
			Row r;

			// Get any header/footer information for use in loop
			Header header=null;
			Footer footer=null;
			TableGroup tg = wc.RecursiveGroup.Parent as TableGroup;
			if (tg != null)
			{
				header = tg.Header;
				footer = tg.Footer;
			}

			bool bHeader = true;
			for (int iRow=0; iRow < rows.Count; iRow++)
			{
				r = rows[iRow];
				wc.Data.CurrentGroups[0] = r.GroupEntry;
				wc.GroupNestCount = r.GroupEntry.EndRow - r.GroupEntry.StartRow;
				if (bHeader)
				{
					bHeader = false;
					if (header != null)
					{
						Page p = pgs.CurrentPage;			// this can change after running a row
						float height = p.YOffset + await header.HeightOfRows(pgs, r).ConfigureAwait(false);
						if (height > pgs.BottomOfPage && !p.IsEmpty())
						{
                            await RunPageBottomRows(pgs, r, false).ConfigureAwait(false);
							p = RunPageNew(pgs, p);
                            await RunPageHeader(pgs, r, false, null).ConfigureAwait(false);
							if (!header.RepeatOnNewPage)
							{
								Row headerRow = r;
								if (tg != null)
									RepeatedHeaderRow(pgs.Report, tg, r, out headerRow);
								await header.RunPage(pgs, headerRow).ConfigureAwait(false);
							}
						}
						else
                            await header.RunPage(pgs, r).ConfigureAwait(false);
					}
				}

				// determine need for group headers and/or footers
				bool bFooter = false;
				float footerHeight=0;
 
				if (iRow < rows.Count - 1)
				{
					Row r2 = rows[iRow+1];
					if (r.Level > r2.Level)
					{
						if (footer != null)
						{
							bFooter = true;
							footerHeight = await footer.HeightOfRows(pgs, r).ConfigureAwait(false);
						}
					}
					else if (r.Level < r2.Level)
						bHeader = true;
				}

				if (_Details != null)
				{
                    await _Details.RunPage(pgs, wc.Data, iRow, iRow, footerHeight).ConfigureAwait(false);
				}

				// and output the footer if needed
				if (bFooter)
                    await footer.RunPage(pgs, r).ConfigureAwait(false);
			}
			if (footer != null)
                await footer.RunPage(pgs, rows[rows.Count-1] as Row).ConfigureAwait(false);
		}

		internal TableColumns TableColumns
		{
			get { return  _TableColumns; }
			set {  _TableColumns = value; }
		}

		internal int ColumnCount
		{
			get { return _TableColumns.Items.Count; }
		}

		internal Header Header
		{
			get { return  _Header; }
			set {  _Header = value; }
		}

		internal TableGroups TableGroups
		{
			get { return  _TableGroups; }
			set {  _TableGroups = value; }
		}

		internal Details Details
		{
			get { return  _Details; }
			set {  _Details = value; }
		}

		internal int DetailsCount
		{
			get 
			{
				if (_Details == null)
					return 0;
				return  
					_Details.TableRows.Items.Count; 
			}
		}

		internal Footer Footer
		{
			get { return  _Footer; }
			set {  _Footer = value; }
		}

		internal bool FillPage
		{
			get { return  _FillPage; }
			set {  _FillPage = value; }
		}

		internal string DetailDataElementName
		{
			get { return  _DetailDataElementName; }
			set {  _DetailDataElementName = value; }
		}

		internal string DetailDataCollectionName
		{
			get { return  _DetailDataCollectionName; }
			set {  _DetailDataCollectionName = value; }
		}

		internal DataElementOutputEnum DetailDataElementOutput
		{
			get { return  _DetailDataElementOutput; }
			set {  _DetailDataElementOutput = value; }
		}

		internal int GetGroupNestCount(Report rpt)
		{
			TableWorkClass wc = GetValue(rpt);
			return wc.GroupNestCount;
		}

		internal async Task<int> WidthInPixels(Report rpt, Row row)
		{
			// Calculate this based on the sum of TableColumns
			int width=0;
			foreach (TableColumn tc in this.TableColumns.Items)
			{
                if (!await tc.IsHidden(rpt, row).ConfigureAwait(false))
					width += tc.Width.PixelsX;
			}
			return width;
		}

		internal int WidthInUnits
		{
			get 
			{

				// Calculate this based on the sum of TableColumns
				int width=0;
				foreach (TableColumn tc in this.TableColumns.Items)
				{
					width += tc.Width.Size;
				}
				return width;
			}
		}

		// The row the columns' Hidden expressions see while the table runs: its first, the row
		// its header sees. Before the table has data, the row the caller has.
		internal Row ColumnVisibilityRow(Report rpt, Row row)
		{
			TableWorkClass wc = rpt.Cache.Get(this, "wc") as TableWorkClass;
			return wc?.Data?.Data != null && wc.Data.Data.Count > 0 ? wc.Data.Data[0] : row;
		}

		// A row whose Rectangle is drawn beneath (Rectangle.DrawBeneathOf) takes no room, and the
		// rows after it print over it (see TableRow.RunPageRow). The group header, the detail record or the footer it is in still
		// ends no higher than its bottom, as a group's backdrop should: each of those runs between
		// BeginBeneath and EndBeneath, and the page goes on below the lowest bottom that a row
		// drawn beneath reached on it.
		internal void BeginBeneath(Report rpt)
		{
			GetValue(rpt).Beneath.Add(new BeneathBottom());
		}

		internal void HoldBeneath(Report rpt, Page page, float bottom)
		{
			List<BeneathBottom> held = GetValue(rpt).Beneath;
			if (held.Count == 0)
				return;
			BeneathBottom b = held[held.Count - 1];
			if (b.Page != page)
			{
				b.Page = page;
				b.Bottom = bottom;
			}
			else
				b.Bottom = Math.Max(b.Bottom, bottom);
		}

		internal void EndBeneath(Pages pgs, bool apply = true)
		{
			List<BeneathBottom> held = GetValue(pgs.Report).Beneath;
			if (held.Count == 0)
				return;
			BeneathBottom b = held[held.Count - 1];
			held.RemoveAt(held.Count - 1);
			if (apply && b.Page != null && b.Page == pgs.CurrentPage && pgs.CurrentPage.YOffset < b.Bottom)
				pgs.CurrentPage.YOffset = b.Bottom;
		}

		// Every built instance of a grouping, at any nesting depth.
		internal List<GroupEntry> GroupEntriesOf(Grouping group, Report rpt)
		{
			var found = new List<GroupEntry>();
			TableWorkClass wc = GetValue(rpt);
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

		private TableWorkClass GetValue(Report rpt)
		{
			TableWorkClass wc = rpt.Cache.Get(this, "wc") as TableWorkClass;
			if (wc == null)
			{
				wc = new TableWorkClass();
				rpt.Cache.Add(this, "wc", wc);
			}
			return wc;
		}

		private void RemoveValue(Report rpt)
		{
			rpt.Cache.Remove(this, "wc");
		}

	}

	class TableWorkClass
	{
		internal Rows Data;	// Runtime data; either original query if no groups
		// or sorting or a copied version that is grouped/sorted
		internal List<GroupEntry> Groups;		// Runtime groups; array of GroupEntry
		internal List<GroupEntry> ShownGroups;	// Runtime: those of Groups not hidden (see Table.HideGroups)
		internal bool HidesGroups;		// Runtime: whether a group is hidden, at any level
		internal int GroupNestCount;	// Runtime: calculated on fly for # of table rows that are part of a group
		//    used to handle toggling of a group 
		internal Grouping RecursiveGroup;	// Runtime: set with a recursive; currently on support a single recursive group
		internal float PageBottom;		// Runtime: the page's bottom, where the Footer's bottom rows end; 0 without them
		internal Page BottomRowsPage;	// Runtime: the page (and column) the bottom rows last printed on
		internal float BottomRowsXOffset;
		internal Dictionary<Row, Page> MovedFrom = new Dictionary<Row, Page>();	// Runtime: see Table.FirstRecordMoved
		internal Row MovedWithHeader;	// Runtime: see Table.StaysUnderHeader
		internal List<BeneathBottom> Beneath = new List<BeneathBottom>();	// Runtime: see Table.HoldBeneath, innermost last
		internal TableWorkClass()
		{
			Data = null;
			Groups = null;
			GroupNestCount = 0;
			RecursiveGroup = null;
		}
	}

	// How far down the page the rows drawn beneath in a group header, record or footer reached.
	class BeneathBottom
	{
		internal Page Page;
		internal float Bottom;
	}

	class RecursiveCompare
	{
        Report rpt;
		TypeCode _Type;
		IExpr parentExpr;
        IExpr groupExpr;

        internal RecursiveCompare(Report r, IExpr pExpr, TypeCode tc, IExpr gExpr)
		{
            rpt = r;
			_Type = tc;
			parentExpr = pExpr;
            groupExpr = gExpr;
		}

		// Same search as List<Row>.BinarySearch(item, this) - the element is compared to the item, ties
		// return the middle index - with the two expressions awaited instead of run through
		// Task.Run(...).GetResult() (a thread-pool hop and a blocked pool thread per probe).
		internal async Task<int> BinarySearchAsync(List<Row> list, Row item)
		{
			int lo = 0;
			int hi = list.Count - 1;
			while (lo <= hi)
			{
				int i = lo + ((hi - lo) >> 1);
				object xv = await parentExpr.Evaluate(rpt, list[i]).ConfigureAwait(false);
				object yv = await groupExpr.Evaluate(rpt, item).ConfigureAwait(false);
				int order = -Filter.ApplyCompare(_Type, yv, xv);
				if (order == 0)
					return i;
				if (order < 0)
					lo = i + 1;
				else
					hi = i - 1;
			}
			return ~lo;
		}
	}
	// Sorts the group entries of a table by their Sorting expressions. A comparer would have to be
	// synchronous, and sorting with one meant running each expression through Task.Run(...).GetResult().
	static class GroupEntrySort
	{
		// Evaluates each entry's sort expressions once, awaited,
		// instead of two Task.Run(...).GetResult() hops per comparison. An entry's key depends only on
		// the entry: the expression is evaluated with that entry as its group's current group, on its first
		// record in data order. A field that varies within the group has that record's value, whatever
		// order the records inside are printed in; TablixPivot sorts its instances by the same record.
		internal static async Task SortAsync(Report rpt, Rows data, List<GroupEntry> groupEntries)
		{
			var items = new KeyedGroup[groupEntries.Count];
			for (int i = 0; i < items.Length; i++)
			{
				GroupEntry ge = groupEntries[i];
				var sortItems = ge.Sort;
				var keys = new object[sortItems.Count];
				Row first = FirstInDataOrder(data.Data, ge);
				for (int k = 0; k < keys.Length; k++)
				{
					SortBy sb = (SortBy) sortItems[k];
					data.CurrentGroups[ge.Group.GetIndex(rpt)] = ge;
					keys[k] = await sb.SortExpression.Evaluate(rpt, first).ConfigureAwait(false);
				}
				items[i] = new KeyedGroup { Entry = ge, Keys = keys, Index = i };
			}

			Array.Sort(items, (a, b) =>
			{
				int rc = 0;
				var sortItems = a.Entry.Sort;
				for (int k = 0; k < sortItems.Count; k++)
				{
					SortBy sb = (SortBy) sortItems[k];
					rc = Filter.ApplyCompare(sb.SortExpression.Type, a.Keys[k], b.Keys[k]);
					if (rc != 0)
					{
						if (sb.Direction == SortDirectionEnum.Descending)
							rc = -rc;
						break;
					}
				}
				return rc != 0 ? rc : a.Index - b.Index;	// ties keep their order: an interactive sort is stable
			});

			for (int i = 0; i < items.Length; i++)
				groupEntries[i] = items[i].Entry;
		}

		private static Row FirstInDataOrder(List<Row> rows, GroupEntry ge)
		{
			Row first = rows[ge.StartRow];
			for (int i = ge.StartRow + 1; i <= ge.EndRow; i++)
			{
				if (rows[i].RowNumber < first.RowNumber)
					first = rows[i];
			}
			return first;
		}

		// Puts the rows in the order their sorted groups print in. RowNumber, RunningValue and the
		// other functions that read a region's rows in turn follow the rows, not the groups (#768).
		internal static void ArrangeRows(Rows data, List<GroupEntry> groupEntries)
		{
			int next = 0;
			if (InRowOrder(groupEntries, ref next))
				return;

			var rows = new List<Row>(data.Data.Count);
			ArrangeRows(data.Data, groupEntries, rows);
			data.Data = rows;
		}

		private static bool InRowOrder(List<GroupEntry> groupEntries, ref int next)
		{
			foreach (GroupEntry ge in groupEntries)
			{
				if (ge.StartRow != next)
					return false;
				if (ge.NestedGroup.Count > 0 && !InRowOrder(ge.NestedGroup, ref next))
					return false;
				next = ge.EndRow + 1;
			}
			return true;
		}

		private static void ArrangeRows(List<Row> from, List<GroupEntry> groupEntries, List<Row> to)
		{
			foreach (GroupEntry ge in groupEntries)
			{
				int start = to.Count;
				if (ge.NestedGroup.Count > 0)
					ArrangeRows(from, ge.NestedGroup, to);
				else
					to.AddRange(from.GetRange(ge.StartRow, ge.EndRow - ge.StartRow + 1));
				ge.StartRow = start;
				ge.EndRow = to.Count - 1;
			}
		}

		private struct KeyedGroup
		{
			internal GroupEntry Entry;
			internal object[] Keys;
			internal int Index;
		}
	}

}
