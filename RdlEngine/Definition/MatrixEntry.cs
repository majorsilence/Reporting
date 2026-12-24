

using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
    ///<summary>
    /// Runtime data structure representing the group hierarchy
    ///</summary>
    internal class MatrixEntry
    {
        Row _r;                 // needed for sort
        Dictionary<string, MatrixEntry> _HashData;  // Hash table of data values
        List<MatrixEntry> _SortedData;	//  Sorted List version of the data 
        string _hash;           // item that is used for hash
        BitArray _Rows;         // rows 
        MatrixEntry _Parent;    // parent
        ColumnGrouping _ColumnGroup;    //   Column grouping
        RowGrouping _RowGroup;  // Row grouping
        int _FirstRow;          // First row in _Rows marked true
        int _LastRow;           // Last row in _Rows marked true
        int _rowCount;          //   we save the rowCount so we can delay creating bitArray
        int _StaticColumn = 0;  // this is the index to which column to use (always 0 when dynamic)
        int _StaticRow = 0;     // this is the index to which row to use (always 0 when dynamic)
        Rows _Data;             // set dynamically when needed

        internal MatrixEntry(Row r, string hash, MatrixEntry p, int rowCount)
        {
            _r = r;
            _hash = hash;
            _HashData = new Dictionary<string, MatrixEntry>();
            _ColumnGroup = null;
            _RowGroup = null;
            _SortedData = null;
            _Data = null;
            _rowCount = rowCount;
            _Rows = null;
            _Parent = p;
            _FirstRow = -1;
            _LastRow = -1;
        }

        internal Dictionary<string, MatrixEntry> HashData
        {
            get { return _HashData; }
        }

        internal Rows Data
        {
            get { return _Data; }
            set { _Data = value; }
        }

        internal string HashItem
        {
            get { return _hash; }
        }
        internal List<MatrixEntry> GetSortedData(Report rpt)
        {
            // The entries are sorted by PrepareSortedDataAsync, which Matrix.RunBuildSet awaits right after
            // building them (the only place MatrixEntry trees are made). Sorting needs the sort expressions
            // evaluated, which is async, so it cannot be done lazily from here.
            if (_SortedData == null && _HashData != null && _HashData.Count > 0)
                throw new InvalidOperationException("Matrix entries were read before they were sorted (PrepareSortedDataAsync).");

            return _SortedData;
        }

        /// <summary>
        /// Sorts this entry's children, and theirs, awaiting the sort expressions. The matrix reads the
        /// sorted lists from many synchronous methods through <see cref="GetSortedData"/>, so they are
        /// sorted here once, after the entries are built, rather than lazily with a blocking comparer.
        /// </summary>
        internal async Task PrepareSortedDataAsync(Report rpt, Matrix m, Rows data)
        {
            if (_SortedData == null && _HashData != null && _HashData.Count > 0)
            {
                var list = new List<MatrixEntry>(_HashData.Values);
                await MatrixEntrySort.SortAsync(rpt, list, GetSortBy(rpt), m, data).ConfigureAwait(false);
                _SortedData = list;
                _HashData = null;       // we only keep one
            }

            if (_SortedData != null)
            {
                foreach (MatrixEntry child in _SortedData)
                    await child.PrepareSortedDataAsync(rpt, m, data).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Takes out the entries, below this one, that their groups' Filters leave out, and those
        /// left with nothing below them. Returns how many rows or columns of the matrix went.
        /// </summary>
        internal async Task<int> FilterSortedDataAsync(Report rpt, Func<MatrixEntry, Row> enter)
        {
            if (_SortedData == null || _SortedData.Count == 0)
                return 0;

            MatrixEntry first = _SortedData[0];     // the entries are all of one group
            Filters filters = (first.RowGroup?.DynamicRows?.Grouping ?? first.ColumnGroup?.DynamicColumns?.Grouping)?.Filters;
            List<MatrixEntry> kept = filters == null
                ? _SortedData
                : await filters.ApplyToGroups(rpt, _SortedData, enter).ConfigureAwait(false);

            int removed = 0;
            if (kept.Count < _SortedData.Count)
            {
                var keptSet = new HashSet<MatrixEntry>(kept);
                foreach (MatrixEntry me in _SortedData)
                {
                    if (!keptSet.Contains(me))
                        removed += me.LeafCount;
                }
            }

            var left = new List<MatrixEntry>(kept.Count);
            foreach (MatrixEntry me in kept)
            {
                removed += await me.FilterSortedDataAsync(rpt, enter).ConfigureAwait(false);
                if (me._SortedData == null || me._SortedData.Count > 0)
                    left.Add(me);
            }
            _SortedData = left;
            return removed;
        }

        // The rows or columns of the matrix, less any subtotals, that the entry has.
        private int LeafCount
        {
            get
            {
                if (_SortedData == null)
                    return 1;
                int count = 0;
                foreach (MatrixEntry me in _SortedData)
                    count += me.LeafCount;
                return count;
            }
        }

        internal MatrixEntry Parent
        {
            get { return _Parent; }
        }

        internal ColumnGrouping ColumnGroup
        {
            get { return _ColumnGroup; }
            set { _ColumnGroup = value; }
        }

        internal int StaticRow
        {
            get { return _StaticRow; }
            set { _StaticRow = value; }
        }

        internal int StaticColumn
        {
            get { return _StaticColumn; }
            set { _StaticColumn = value; }
        }

        internal RowGrouping RowGroup
        {
            get { return _RowGroup; }
            set { _RowGroup = value; }
        }

        internal int FirstRow
        {
            get { return _FirstRow; }
            set
            {
                if (_FirstRow == -1)
                    _FirstRow = value;
            }
        }

        internal int LastRow
        {
            get { return _LastRow; }
            set
            {
                if (value >= _LastRow)
                    _LastRow = value;
            }
        }

        internal BitArray Rows
        {
            get
            {
                if (_Rows == null)
                    _Rows = new BitArray(_rowCount);

                return _Rows;
            }
            set { _Rows = value; }
        }

        internal Row R
        {
            get { return _r; }
        }

        // The group's sort, with any interactive sort on it (Report.EffectiveSort).
        List<SortBy> GetSortBy(Report rpt)
        {
            MatrixEntry me = null;
            foreach (MatrixEntry m in this.HashData.Values)
            {   // just get the first one
                me = m;
                break;
            }
            if (me == null)
                return null;

            List<SortBy> sb = null;
            if (me.RowGroup != null)
            {
                DynamicRows dr = me.RowGroup.DynamicRows;
                if (dr != null)
                    sb = rpt.EffectiveSort(dr.Sorting, dr.Grouping);
            }
            else if (me.ColumnGroup != null)
            {
                DynamicColumns dc = me.ColumnGroup.DynamicColumns;
                if (dc != null)
                    sb = rpt.EffectiveSort(dc.Sorting, dc.Grouping);
            }
            return sb;
        }

    }

    static class MatrixEntrySort
    {
        /// <summary>
        /// Sorts the entries by the matrix's sort expressions (or by their hash text when there are none),
        /// each entry's expressions evaluated once, awaited. A comparer is synchronous, so sorting with one
        /// meant two Task.Run(...).GetResult() hops per comparison.
        /// </summary>
        /// <remarks>
        /// An interactive sort's (UserSort) expressions are evaluated over the entry's rows: the
        /// matrix's data (an aggregate with no scope) and its group's rows are the entry's while they
        /// are, as when its header is run. The report's own sort expressions are evaluated on the
        /// entry's first row only, as they always have been (AsyncSortTests pins that).
        /// </remarks>
        internal static async Task SortAsync(Report rpt, List<MatrixEntry> list, List<SortBy> sorting, Matrix m, Rows data)
        {
            if (sorting == null || sorting.Count == 0 || list.Count < 2)
            {
                list.Sort((a, b) => a.HashItem.CompareTo(b.HashItem));
                return;
            }

            var sortItems = sorting;
            var exprs = new IExpr[sortItems.Count];
            var types = new TypeCode[sortItems.Count];
            for (int k = 0; k < exprs.Length; k++)
            {
                exprs[k] = ((SortBy) sortItems[k]).SortExpression.Expr;
                types[k] = exprs[k].GetTypeCode();
            }

            var items = new Keyed[list.Count];
            Rows saved = m?.GetMyData(rpt);
            for (int i = 0; i < items.Length; i++)
            {
                MatrixEntry me = list[i];
                var keys = new object[exprs.Length];
                bool failed = false;
                int k = 0;
                try
                {
                    bool entered = false;
                    for (; k < exprs.Length; k++)
                    {
                        if (!entered && sortItems[k].IsUserSort && m != null && data != null && me.Rows != null)
                        {
                            var rows = new Rows(rpt, data, me.FirstRow, me.LastRow, me.Rows);
                            m.SetMyData(rpt, rows);
                            Grouping g = me.RowGroup?.DynamicRows?.Grouping ?? me.ColumnGroup?.DynamicColumns?.Grouping;
                            g?.SetRows(rpt, rows);
                            entered = true;
                        }
                        keys[k] = await exprs[k].Evaluate(rpt, me.R).ConfigureAwait(false);
                    }
                }
                catch (Exception e)		// this really shouldn't happen
                {
                    failed = true;
                    rpt.rl.LogError(8,
                        string.Format("Matrix Sort rows exception\r\nSort key: {0} of entry {1}\r\n{2}\r\n{3}",
                        k, me.HashItem, e.Message, e.StackTrace));
                }
                items[i] = new Keyed { Entry = me, Keys = keys, Failed = failed };
            }
            if (m != null)
                m.SetMyData(rpt, saved);

            Array.Sort(items, (a, b) =>
            {
                if (a.Failed || b.Failed)
                    return a.Entry.HashItem.CompareTo(b.Entry.HashItem);
                try
                {
                    for (int k = 0; k < exprs.Length; k++)
                    {
                        int rc = Filter.ApplyCompare(types[k], a.Keys[k], b.Keys[k]);
                        if (rc != 0)
                            return ((SortBy) sortItems[k]).Direction == SortDirectionEnum.Ascending ? rc : -rc;
                    }
                }
                catch (Exception e)		// this really shouldn't happen
                {
                    rpt.rl.LogError(8,
                        string.Format("Matrix Sort rows exception\r\nEntries: {0} {1}\r\n{2}\r\n{3}",
                        a.Entry.HashItem, b.Entry.HashItem, e.Message, e.StackTrace));
                    return a.Entry.HashItem.CompareTo(b.Entry.HashItem);
                }
                return 0;		    // treat as the same
            });

            for (int i = 0; i < items.Length; i++)
                list[i] = items[i].Entry;
        }

        private struct Keyed
        {
            internal MatrixEntry Entry;
            internal object[] Keys;
            internal bool Failed;
        }
    }
}
