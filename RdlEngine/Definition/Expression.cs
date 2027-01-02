

using System;
using System.Xml;
using System.Collections;
using System.Collections.Specialized;
using System.Threading;
using Majorsilence.Reporting.Rdl;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// A report expression: includes original source, parsed expression and type information.
	///</summary>
	[Serializable]
	internal class Expression : ReportLink, IExpr, IUntypedValue
	{
		string _Source;			// source of expression
		IExpr _Expr;			// expression after parse
		TypeCode _Type;			// type of expression; only available after parsed
		ExpressionType _ExpectedType;	// expected type of expression
		string _UniqueName;		// unique name of expression; not always created
	
		internal Expression(ReportDefn r, ReportLink p, XmlNode xNode, ExpressionType et) : this(r, p, xNode.InnerText, et){}

        internal Expression(ReportDefn r, ReportLink p, String xNode, ExpressionType et) : base(r, p)
        {
            _Source = xNode;
            _Type = TypeCode.Empty;
            _ExpectedType = et;
            _Expr = null;
        }

		/// <summary>
		/// Whether a value of the report is an expression: the first character that is not white
		/// space is '='. Reporting Services runs a formula that starts on a line below its tag.
		/// Any other text is a constant, and keeps the white space it starts with.
		/// </summary>
		internal static bool IsExpression(string source)
		{
			if (source == null)
				return false;
			foreach (char c in source)
				if (!char.IsWhiteSpace(c))
					return c == '=';
			return false;
		}

		// UniqueName of expression
		internal string UniqueName
		{
			get {return _UniqueName;}
		}

		// Whether the expression is in the report body (as opposed to a parameter, a page header
		// or footer, or a dataset).
		private bool InBody()
		{
			for (ReportLink rl = Parent; rl != null; rl = rl.Parent)
				if (rl is Body)
					return true;
			return false;
		}

		override internal async Task FinalPass()
		{
			// optimization: avoid expression overhead if this isn't really an expression
			if (_Source == null)
			{
				_Expr = new Constant("");
				_constant = _Expr as ICachedConstant;
				return;
			}
			else if (!IsExpression(_Source))
			{
				_Expr = new Constant(_Source);	//   this is a constant value
				_constant = _Expr as ICachedConstant;
				return;
			}

			Parser p = new Parser(OwnerReport.DataCache);

			// find the fields that are part of the DataRegion (if there is one)
			IDictionary fields=null;
			ReportLink dr = Parent;
			Grouping grp= null;		// remember if in a table group or detail group or list group
			Matrix m=null;
			ReportLink phpf=null;
			bool inDetails = false;
			ReportLink below = this;	// the link dr was reached from
			while (dr != null)
			{
				// A group's own expressions (group-by, label) cannot hold an aggregate, but its
				// variables and filters are evaluated in the group's scope and commonly do.
				if (dr is Grouping && !(below is Variables || below is Filters))
					p.NoAggregateFunctions = true;
				else if (dr is TableGroup)
					grp = ((TableGroup) dr).Grouping;
				else if (dr is Matrix)
				{
					m = (Matrix) dr;		// if matrix we need to pass special
					break;
				}
				else if (dr is Details)
				{
					grp = ((Details) dr).Grouping;
					inDetails = true;
				}
				else if (dr is List)
				{
					if (!(below is Visibility))
						grp = ((List) dr).Grouping;
					break;
				}
				else if (dr is PageHeader || dr is PageFooter)
				{
					phpf = dr;
				}
				else if (dr is MapVectorLayer layer && layer.DataRegion != null)
				{
					// A map layer's binding, rule and template expressions run once per group of
					// the map data region it is bound to (see MapDataRegion).
					grp = layer.DataRegion.Grouping;
					dr = layer.DataRegion;
					break;
				}
				else if (dr is DataRegion || dr is DataSetDefn)
					break;
				below = dr;
				dr = dr.Parent;
			}
			DataSetDefn implicitDataSet = null;
			if (dr == null && phpf == null && InBody() && OwnerReport.DataSetsDefn?.Items.Count == 1)
			{	// An item in the body outside any data region, in a report with one dataset: SSRS
				// reads a bare Fields!X.Value there as the dataset's first row's.
				foreach (DataSetDefn d in OwnerReport.DataSetsDefn.Items.Values)
					implicitDataSet = d;
				fields = implicitDataSet.Fields?.Items;
			}
			if (dr != null)
			{
				if (dr is DataSetDefn)
				{
					DataSetDefn d = (DataSetDefn) dr;
					if (d.Fields != null)
						fields = d.Fields.Items;
				}
				else	// must be a DataRegion
				{
					DataRegion d = (DataRegion) dr;
					if (d.DataSetDefn != null &&
						d.DataSetDefn.Fields != null)
						fields = d.DataSetDefn.Fields.Items;
				}
			}

			NameLookup lu = new NameLookup(fields, OwnerReport.LUReportParameters,
				OwnerReport.LUReportItems,OwnerReport.LUGlobals,
				OwnerReport.LUUser, OwnerReport.LUAggrScope,
				grp, m, OwnerReport.CodeModules, OwnerReport.Classes, OwnerReport.DataSetsDefn,
				OwnerReport.CodeType);

			lu.Context = Parent;
			lu.ImplicitDataSet = implicitDataSet;
			lu.ContextTable = dr as Table;
			lu.ContextRegion = dr as DataRegion;
			lu.ContextDataSet = dr is Table || dr is List || dr is Matrix || dr is Chart ? ((DataRegion) dr).DataSetDefn : null;
			lu.ContextIsChart = dr is Chart;
			lu.InDataRegion = dr is DataRegion;
			lu.InTableDetails = inDetails;
			lu.Rdl2008OrLater = OwnerReport.Rdl2008OrLater;

			if (phpf != null)
			{
				// Non-null when expression is in PageHeader or PageFooter; 
				//   Expression name needed for dynamic lookup of ReportItems on a page.
				lu.PageFooterHeader = phpf;
				lu.ExpressionName = _UniqueName = "xn_" + Interlocked.Increment(ref Parser.Counter).ToString();
			}

			try 
			{
				_Expr = await p.Parse(lu, _Source).ConfigureAwait(false);
			}
			catch (Exception e)
			{
				_Expr = new ConstantError(e.Message);
				// Invalid expression
				OwnerReport.rl.LogError(8, ErrorText(e.Message));
			}

			// Optimize removing any expression that always result in a constant
			try
			{
				_Expr = await _Expr.ConstantOptimization().ConfigureAwait(false);
			}
			catch(Exception ex)
			{
				OwnerReport.rl.LogError(4, "Expression:" + _Source + "\r\nConstant Optimization exception:\r\n" + ex.Message + "\r\nStack trace:\r\n" + ex.StackTrace );
			}
			_Type = _Expr.GetTypeCode();
			_constant = _Expr as ICachedConstant;
			_field = (_Expr != null && _Expr.GetType() == typeof(FunctionField) && UniqueName == null) ? (FunctionField) _Expr : null;

			return;
		}

        private string ErrorText(string msg)
        {
            ReportLink rl = this.Parent;
            while (rl != null)
            {
                if (rl is ReportItem)
                    break;
                rl = rl.Parent;
            }

            string prefix="Expression";
            if (rl != null)
            {          
                ReportItem ri = rl as ReportItem;
                if (ri.Name != null)
                    prefix = ri.Name.Nm + " expression";
            }
            return prefix + " '" + _Source + "' failed to parse: " + msg;
        }

		private void ReportError(Report rpt, int severity, string err)
		{
			if (rpt == null)
				OwnerReport.rl.LogError(severity, err);
			else
				rpt.rl.LogError(severity, err);
		}

		internal string Source
		{
			get { return  _Source; }
		}
		internal IExpr Expr
		{
			get { return  _Expr; }
		}
		internal TypeCode Type
		{
			get { return  _Type; }
		}
		internal ExpressionType ExpectedType
		{
			get { return  _ExpectedType; }
		}
		#region IExpr Members

		public System.TypeCode GetTypeCode()
		{
            if (_Expr == null)
                return System.TypeCode.Object;      // we really don't know the type
			return _Expr.GetTypeCode();
		}

		// A field calculated from a calculated field holds that one's Expression
		public bool IsUntyped => FunctionPlusUntyped.IsUntyped(_Expr);

		public async Task<bool> IsConstant()
		{
            if (_Expr == null)
            {
                await FinalPass().ConfigureAwait(false);           // expression hasn't been parsed yet -- let try to parse it.
                if (_Expr == null)
                    return false;           // no luck; then don't treat as constant
            }
            return await _Expr.IsConstant().ConfigureAwait(false);
		}

		public Task<IExpr> ConstantOptimization()
		{
			return Task.FromResult(this as IExpr);
		}

		// Set in FinalPass when the expression is a constant; Evaluate / EvaluateString then answer with its
		// ready-made task and skip the async method (a state machine and a Task per call).
		private ICachedConstant _constant;

		// Set in FinalPass when the expression is a plain field (not calculated, not in a page header or footer).
		private FunctionField _field;

		internal static readonly object ErrorValue = new object();
		internal static readonly object NestedErrorValue = new object();
		private static readonly AsyncLocal<bool> _textboxError = new AsyncLocal<bool>();
		internal static bool InTextboxErrorContext => _textboxError.Value;

		/// <summary>
		/// Evaluates without a Task when that is possible: a constant, or a plain field of the row. False means the
		/// value has to come from <see cref="Evaluate"/>. Errors are reported and give null, as Evaluate does.
		/// </summary>
		internal bool TryEvaluate(Report rpt, Row row, out object value)
		{
			ICachedConstant c = _constant;
			if (c != null)
			{
				value = c.ObjectTask.Result;       // already complete
				return true;
			}

			FunctionField ff = _field;
			if (ff != null)
			{
				try
				{
					return ff.TryGet(row, out value);
				}
				catch (Exception e)
				{
					ReportError(rpt, 4, String.Format("Exception evaluating {0}.  {1}", _Source, e.Message));
					value = null;
					return true;
				}
			}

			value = null;
			return false;
		}

		/// <summary>
		/// The textbox Value variant of TryEvaluate: an error is reported and gives <see cref="ErrorValue"/>
		/// instead of null, so the textbox can print #Error.
		/// </summary>
		internal bool TryEvaluateForTextbox(Report rpt, Row row, out object value)
		{
			ICachedConstant c = _constant;
			if (c != null)
			{
				value = c.ObjectTask.Result;       // already complete
				return true;
			}

			FunctionField ff = _field;
			if (ff != null)
			{
				try
				{
					return ff.TryGet(row, out value);
				}
				catch (Exception e)
				{
					ReportError(rpt, 4, String.Format("Exception evaluating {0}.  {1}", _Source, e.Message));
					value = ErrorValue;
					return true;
				}
			}

			value = null;
			return false;
		}

		/// <summary>The string of a constant without a Task; false for anything that has to be evaluated.</summary>
		internal bool TryEvaluateString(out string value)
		{
			ICachedConstant c = _constant;
			if (c != null)
			{
				value = c.StringTask.Result;       // already complete
				return true;
			}

			value = null;
			return false;
		}

		public Task<object> Evaluate(Report rpt, Row row)
		{
			ICachedConstant c = _constant;
			if (c != null)
				return c.ObjectTask;
			bool inTextbox = _textboxError.Value;
			return EvaluateAsync(rpt, row, inTextbox, inTextbox);
		}

		internal Task<object> EvaluateForTextbox(Report rpt, Row row)
		{
			ICachedConstant c = _constant;
			return c != null ? c.ObjectTask : EvaluateAsync(rpt, row, true, false);
		}

		private async Task<object> EvaluateAsync(Report rpt, Row row, bool errorText, bool propagate)
		{
			bool previousErrorMode = _textboxError.Value;
			if (errorText)
				_textboxError.Value = true;
			try 
			{
				// Check to see if we're evaluating an expression in a page header or footer;
				//   If that is the case the rows are cached by page.
				if (row == null && this.UniqueName != null)
				{
					Rows rows = rpt.GetPageExpressionRows(UniqueName);
					if (rows != null && rows.Data != null && rows.Data.Count > 0)
					{
						row = rows.Data[0];
						foreach (Row candidate in rows.Data)
							if (candidate != null)
							{
								row = candidate;
								break;
							}
					}
				}

				return await _Expr.Evaluate(rpt, row).ConfigureAwait(false);
			}
			catch (Exception e)
			{
				string err;
				if (e.InnerException != null)
					err = String.Format("Exception evaluating {0}.  {1}.  {2}", _Source, e.Message, e.InnerException.Message);
				else
					err = String.Format("Exception evaluating {0}.  {1}", _Source, e.Message);

					ReportError(rpt, 4, err);
					if (propagate)
						throw;
					return errorText ? ErrorValue : null;
				}
				finally
				{
					if (errorText)
						_textboxError.Value = previousErrorMode;
				}
			}

			public Task<string> EvaluateString(Report rpt, Row row)
		{
			ICachedConstant c = _constant;
			return c != null ? c.StringTask : EvaluateStringAsync(rpt, row);
		}

		private async Task<string> EvaluateStringAsync(Report rpt, Row row)
		{
			try 
			{
				return await EmptyNumber.Text(_Expr, rpt, row).ConfigureAwait(false);
			}
			catch (Exception e)
			{	
				string err = String.Format("Exception evaluating {0}.  {1}", _Source, e.Message);
				ReportError(rpt, 4, err);
				if (_textboxError.Value)
					throw;
				return null;
			}
		}

		public async Task<double> EvaluateDouble(Report rpt, Row row)
		{
			try 
			{
				return await _Expr.EvaluateDouble(rpt, row).ConfigureAwait(false);
			}
			catch (Exception e)
			{	
				string err = String.Format("Exception evaluating {0}.  {1}", _Source, e.Message);
				ReportError(rpt, 4, err);
				if (_textboxError.Value)
					throw;
				return double.NaN;
			}
		}

		public async Task<decimal> EvaluateDecimal(Report rpt, Row row)
		{
			try 
			{
				return await _Expr.EvaluateDecimal(rpt, row).ConfigureAwait(false);
			}
			catch (Exception e)
			{	
				string err = String.Format("Exception evaluating {0}.  {1}", _Source, e.Message);
				ReportError(rpt, 4, err);
				if (_textboxError.Value)
					throw;
				return decimal.MinValue;
			}
		}

        public async Task<int> EvaluateInt32(Report rpt, Row row)
        {
            try
            {
                return await _Expr.EvaluateInt32(rpt, row).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                string err = String.Format("Exception evaluating {0}.  {1}", _Source, e.Message);
                ReportError(rpt, 4, err);
                if (_textboxError.Value)
                    throw;
                return int.MinValue;
            }
        }

		public async Task<DateTime> EvaluateDateTime(Report rpt, Row row)
		{
			try 
			{
				return await _Expr.EvaluateDateTime(rpt, row).ConfigureAwait(false);
			}
			catch (Exception e)
			{	
				string err = String.Format("Exception evaluating {0}.  {1}", _Source, e.Message);
				ReportError(rpt, 4, err);
				if (_textboxError.Value)
					throw;
				return DateTime.MinValue;
			}
		}

		public async Task<bool> EvaluateBoolean(Report rpt, Row row)
		{
			try 
			{
				return await _Expr.EvaluateBoolean(rpt, row).ConfigureAwait(false);
			}
			catch (Exception e)
			{	
				string err = String.Format("Exception evaluating {0}.  {1}", _Source, e.Message);
				ReportError(rpt, 4, err);
				if (_textboxError.Value)
					throw;
				return false;
			}
		}

		#endregion

        public async Task SetSource(string sql)
        {
            this._Source = sql;
            await FinalPass().ConfigureAwait(false);
        }

	}
}
