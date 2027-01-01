
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;


namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// Base class for all aggregate functions
	/// </summary>
	[Serializable]
	internal abstract class FunctionAggr 
	{
		public IExpr _Expr;			// aggregate expression
		public object _Scope;		// DataSet or Grouping or DataRegion that contains (directly or
										//  indirectly) the report item that the aggregate
										//  function is used in
										// Can also hold the Matrix object
		bool _LevelCheck;				// row processing requires level check
										//   i.e. simple specified on recursive row check
		/// <summary>
		/// Base class of all aggregate functions
		/// </summary>

		public FunctionAggr(IExpr e, object scp) 
		{
			_Expr = e;
			_Scope = scp;
			_LevelCheck = false;
		}

		public Task<bool> IsConstant()
		{
			return Task.FromResult(false);
		}

		public async Task<IExpr> ConstantOptimization()
		{
			if (_Expr != null)
				_Expr = await _Expr.ConstantOptimization().ConfigureAwait(false);
			return (IExpr) this;
		}

		public virtual Task<bool> EvaluateBoolean(Report rpt, Row row)
		{
			return Task.FromResult(false);
		}

		public IExpr Expr
		{
			get { return  _Expr; }
		}

		public object Scope
		{
			get { return  _Scope; }
		}

		public bool LevelCheck
		{
			get { return  _LevelCheck; }
			set { _LevelCheck = value; }
		}

		// A null value, which the aggregates skip. A null numeric field reads as double.NaN.
		protected static bool IsNullValue(object v)
		{
			return v == null || v is DBNull || (v is double d && double.IsNaN(d));
		}

		// What a row adds to an average or a deviation: its number, or double.NaN for a null, which
		// isn't counted. Where the expression's type doesn't say that it is a number, a null is
		// Nothing, and Nothing read as a number is 0: hence the look at the value.
		protected async Task<double> RowDouble(Report rpt, Row row)
		{
			object v = await _Expr.Evaluate(rpt, row).ConfigureAwait(false);
			if (IsNullValue(v))
				return double.NaN;
			return v is string ? await _Expr.EvaluateDouble(rpt, row).ConfigureAwait(false) : Convert.ToDouble(v);
		}

		// The same for a decimal expression: a null is decimal.MinValue.
		protected async Task<decimal> RowDecimal(Report rpt, Row row)
		{
			object v = await _Expr.Evaluate(rpt, row).ConfigureAwait(false);
			if (IsNullValue(v))
				return decimal.MinValue;
			return v is string ? await _Expr.EvaluateDecimal(rpt, row).ConfigureAwait(false) : Convert.ToDecimal(v);
		}

		// A decimal aggregate of no values is decimal.MinValue; as a value it is Nothing.
		protected static object NullIfNoValue(decimal d)
		{
			return d == decimal.MinValue ? null : (object)d;
		}

		// A double aggregate of no values is double.NaN; as a value it is Nothing.
		protected static object NullIfNoValue(double d)
		{
			return double.IsNaN(d) ? null : (object)d;
		}

		// Whether the aggregate's scope holds no rows: no group instance is current, as in the
		// header of a table with no rows, or the scope's data is empty. As SSRS gives it, an
		// aggregate of no rows is Nothing, and a count of them is 0.
		protected bool HasNoRows(Report rpt, Row row)
		{
			return NoRows(GetDataScope(rpt, row, out _));
		}

		protected static bool NoRows(RowEnumerable re)
		{
			return re == null || re.LastRow < re.FirstRow;
		}

		// A running aggregate's state at row: what add makes of the scope's rows from its first up
		// to row, row included. The row after the one last asked for adds just itself to the state
		// kept for that one, so a running value read down a table's rows costs one row each. Any
		// other row is worked out from the scope's start: a group's footer that reads its last row
		// where the detail rows never read the value, or a second read of a row, gets the value
		// at that row, not the last value plus the row again. key is the aggregate's own.
		protected static async Task<object> RunningState(Report rpt, string key, Row row, RowEnumerable re,
			Func<Row, object, Task<object>> add)
		{
			List<Row> data = re.Data;
			RunningAt last = rpt.Cache.Get(key) as RunningAt;
			bool sameScope = last != null && ReferenceEquals(last.Data, data) && last.First == re.FirstRow;
			if (sameScope && ReferenceEquals(last.Row, row))
				return last.State;

			object state = null;
			int index = -1;
			if (sameScope && !re.LevelCheck && last.Index + 1 <= re.LastRow && ReferenceEquals(data[last.Index + 1], row))
			{
				state = await add(row, last.State).ConfigureAwait(false);
				index = last.Index + 1;
			}
			else
			{
				foreach (Row r in re)
				{
					state = await add(r, state).ConfigureAwait(false);
					if (ReferenceEquals(r, row))
						break;
				}
				index = data.IndexOf(row);
			}
			rpt.Cache.AddReplace(key, new RunningAt(row, data, re.FirstRow, index, state));
			return state;
		}

		private sealed record RunningAt(Row Row, List<Row> Data, int First, int Index, object State);

		// return an IEnumerable that represents the scope of the data
		protected RowEnumerable GetDataScope(Report rpt, Row row, out bool bSave)
			{
			bSave=true;
			RowEnumerable re=null;

			if (this._Scope != null)
			{
				if (ReferenceEquals(this._Scope, DetailRowScope.Instance))
				{
					bSave = false;
					return row == null
						? null
						: new RowEnumerable(0, 0, new List<Row> { row }, false);
				}
				Type t = this._Scope.GetType();

                //150208AJM GJL Trying - And Succeeding!!! to get data from chart
                if (t == typeof(Chart)) {
                    Chart c = (Chart)this._Scope;
                    this._Scope = c.ChartMatrix;
                    t = this._Scope.GetType();
                }

				if (t == typeof(Grouping))
				{
					bSave=false;
					Grouping g = (Grouping) (this._Scope);
					if (g.InMatrix)
					{
						Rows rows = g.GetRows(rpt);
						if (rows == null)
							return null;
						re = new RowEnumerable(0, rows.Data.Count-1, rows.Data, _LevelCheck);
					}
					else
					{
						if (row == null)
							return null;
						GroupEntry ge = row.GroupEntry != null && row.GroupEntry.Group == g
							? row.GroupEntry
							: (row.R.CurrentGroups == null ? null : row.R.CurrentGroups[g.GetIndex(rpt)]);
						if (ge == null)
							return null;
						re = new RowEnumerable (ge.StartRow, ge.EndRow, row.R.Data, _LevelCheck);
					}
				}
				else if (this._Scope is Table)	// a Tablix run as a table too
				{
					// The rows of the table instance being run: a nested table runs once per instance
					// of what it sits in, so the value can't be kept for the report.
					bSave = false;
					re = row != null
						? new RowEnumerable(0, row.R.Data.Count - 1, row.R.Data, false)
						: new RowEnumerable(0, -1, new List<Row>(), false);	// a table with no rows
				}
				else if (this._Scope is Matrix)	// a Tablix run as a pivot too
				{
					bSave=false;
					Matrix m = (Matrix) (this._Scope);
					Rows mData = m.GetMyData(rpt);
					re = new RowEnumerable(0, mData.Data.Count-1, mData.Data, false);
				}
				else if (t == typeof(string))
				{	// happens on page header/footer scope
					if (row != null)
					{
						List<Row> data = row.R.Data;
						if (_Expr is FunctionTextbox ft && ft.Item != null)
						{
							data = new List<Row>();
							foreach (Row r in row.R.Data)
							{
								if (r == null || r.PageSource == null || ReferenceEquals(r.PageSource, ft.Item))
									data.Add(r);
							}
						}
						re = new RowEnumerable (0, data.Count-1, data, false);
					}
					bSave = false;
				}
                else if (t == typeof(DataSetDefn))
                {
                    DataSetDefn ds = this._Scope as DataSetDefn;
                    if (ds != null && ds.Query != null)
                    {
                        Rows rows = ds.Query.GetMyData(rpt);
                        if (rows != null)
                            re = new RowEnumerable(0, rows.Data.Count - 1, rows.Data, false);
                    }
                }
				else if (row != null)
				{
					re = new RowEnumerable (0, row.R.Data.Count-1, row.R.Data, false);
				}
                else
				{
					DataSetDefn ds = this._Scope as DataSetDefn;
					if (ds != null && ds.Query != null)
					{
						Rows rows = ds.Query.GetMyData(rpt);
						if (rows != null)
							re = new RowEnumerable(0, rows.Data.Count-1, rows.Data, false);
					}
				}
			}
			else if (row != null)
			{
				re = new RowEnumerable (0, row.R.Data.Count-1, row.R.Data, false);
			}

			if (re != null && _Expr is FunctionAggr)
			{
				bSave = false;
				re = CollapseNestedScopes(rpt, re, _Expr as FunctionAggr);
			}
			return re;
			}

		// An aggregate of an aggregate evaluates the inner one once per instance of its scope:
		// the outer rows are replaced by one representative row for each inner group entry.
		private RowEnumerable CollapseNestedScopes(Report rpt, RowEnumerable re, FunctionAggr inner)
		{
			Grouping g = inner._Scope as Grouping;
			if (g == null)
				return re;
			List<GroupEntry> entries = g.GroupEntries(rpt);
			if (entries == null || entries.Count == 0)
				return re;
			var reps = new List<Row>();
			foreach (GroupEntry ge in entries)
			{
				if (ge.EndRow < re.FirstRow || ge.StartRow > re.LastRow)
					continue;
				int at = Math.Max(ge.StartRow, re.FirstRow);
				if (at < 0 || at > re.LastRow || at >= re.Data.Count)
					continue;
				Row dataRow = re.Data[at];
				var rep = new Row(dataRow.R ?? re.Data[at].R, dataRow);
				rep.RowNumber = dataRow.RowNumber;
				rep.GroupEntry = ge;
				reps.Add(rep);
			}
			return new RowEnumerable(0, reps.Count - 1, reps, false);
		}
	}

	internal class RowEnumerable : IEnumerable
	{
		int startRow;
		int endRow;
		List<Row> data;
		bool _LevelCheck;
        public RowEnumerable(int start, int end, List<Row> d, bool levelCheck)
		{
			startRow = start;
			endRow = end;
			data = d;
			_LevelCheck = levelCheck;
		}

        public List<Row> Data
		{
			get{return data;}
		}

		public int FirstRow
		{
			get{return startRow;}
		}

		public int LastRow
		{
			get{return endRow;}
		}

		public bool LevelCheck
		{
			get{return _LevelCheck;}
		}

		// Methods
		public IEnumerator GetEnumerator()
		{
			return new RowEnumerator(this);
		}
	}

	internal class RowEnumerator : IEnumerator
	{
		private RowEnumerable re;
		private int index = -1;
		public RowEnumerator(RowEnumerable rea)
		{
			re = rea;
		}
		//Methods
		public bool MoveNext()
		{
			index++;
			while (true)
			{
				if (index + re.FirstRow > re.LastRow)
					return false;
				else
				{
					if (re.LevelCheck)
					{	//
						Row r1 = re.Data[re.FirstRow] as Row;
						Row r2 = re.Data[index + re.FirstRow] as Row;
						if (r1.Level == r1.Level)
							return true;
						index++;
					}
					else
						return true;
				}
			}
		}

		public void Reset()
		{
			index=-1;
		}

		public object Current
		{
			get{return(re.Data[index + re.FirstRow]);}
		}
	}
}
