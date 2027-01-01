using System;
using System.Diagnostics.CodeAnalysis;
using System.Xml;
using System.Data;
using System.Data.SqlClient;
using System.Data.SqlTypes;
using System.Collections;
using System.Collections.Specialized;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using Majorsilence.Reporting.RdlEngine.Resources;
using System.Threading.Tasks;
using System.Data.Common;
using System.Data.Odbc;
using Majorsilence.Reporting.Data;

namespace Majorsilence.Reporting.Rdl
{
    ///<summary>
    /// Query representation against a data source.  Holds the data at runtime.
    ///</summary>
    [Serializable]
    internal class Query : ReportLink
    {
        string _DataSourceName;     // Name of the data source to execute the query against
        DataSourceDefn _DataSourceDefn; //  the data source object the DataSourceName references.
        QueryCommandTypeEnum _QueryCommandType; // Indicates what type of query is contained in the CommandText
        Expression _CommandText;    //	(string) The query to execute to obtain the data for the report
        QueryParameters _QueryParameters;   // A list of parameters that are passed to the data
                                            // source as part of the query.		
        int _Timeout;               // Number of seconds to allow the query to run before
                                    // timing out.   Must be >= 0; If omitted or zero; no timeout
        int _RowLimit;              // Number of rows to retrieve before stopping retrieval; 0 means no limit

        IDictionary _Columns;       // QueryColumn (when SQL)

        string _SharedDataSet;      // RDL 2008+: the shared dataset the query is in, which is not loaded

        /// <summary>
        /// The query of a dataset whose query is in a shared dataset (.rsd), which the engine does
        /// not load: it has no data source or command, only the rows SetData supplies.
        /// </summary>
        internal Query(ReportDefn r, ReportLink p, string sharedDataSet) : base(r, p)
        {
            _SharedDataSet = sharedDataSet;
            _QueryCommandType = QueryCommandTypeEnum.Text;
        }

        internal Query(ReportDefn r, ReportLink p, XmlNode xNode) : base(r, p)
        {
            _DataSourceName = null;
            _QueryCommandType = QueryCommandTypeEnum.Text;
            _CommandText = null;
            _QueryParameters = null;
            _Timeout = 0;
            _RowLimit = 0;

            // Loop thru all the child nodes
            foreach (XmlNode xNodeLoop in xNode.ChildNodes)
            {
                if (xNodeLoop.NodeType != XmlNodeType.Element)
                    continue;
                switch (xNodeLoop.Name.ToLowerInvariant())
                {
                    case "datasourcename":
                        _DataSourceName = xNodeLoop.InnerText;
                        break;
                    case "commandtype":
                        _QueryCommandType = Majorsilence.Reporting.Rdl.QueryCommandType.GetStyle(xNodeLoop.InnerText, OwnerReport.rl);
                        break;
                    case "commandtext":
                        _CommandText = new Expression(r, this, xNodeLoop, ExpressionType.String);
                        break;
                    case "queryparameters":
                        _QueryParameters = new QueryParameters(r, this, xNodeLoop);
                        break;
                    case "timeout":
                        _Timeout = XmlUtil.Integer(xNodeLoop.InnerText);
                        break;
                    case "rowlimit":                // Extension of RDL specification
                        _RowLimit = XmlUtil.Integer(xNodeLoop.InnerText);
                        break;
                    default:
                        // don't know this element - log it
                        OwnerReport.rl.LogError(4, "Unknown Query element '" + xNodeLoop.Name + "' ignored.");
                        break;
                }   // end of switch
            }   // end of foreach

            // Resolve the data source name to the object
            if (_DataSourceName == null)
            {
                r.rl.LogError(8, "DataSourceName element not specified for Query.");
                return;
            }
        }

        // Handle parsing of function in final pass
        internal override async Task FinalPass()
        {
            if (_CommandText != null)
                await _CommandText.FinalPass().ConfigureAwait(false);
            if (_QueryParameters != null)
                await _QueryParameters.FinalPass().ConfigureAwait(false);
            if (_SharedDataSet != null)
                return;     // no data source: only the rows SetData supplies

            // verify the data source
            DataSourceDefn ds = null;
            if (OwnerReport.DataSourcesDefn != null &&
                OwnerReport.DataSourcesDefn.Items != null)
            {
                ds = OwnerReport.DataSourcesDefn[_DataSourceName];
            }
            if (ds == null)
            {
                OwnerReport.rl.LogError(8, "Query references unknown data source '" + _DataSourceName + "'");
                return;
            }
            _DataSourceDefn = ds;

            IDbConnection cnSQL = ds.SqlConnect(null);
            if (cnSQL == null || _CommandText == null)
                return;

            // Treat this as a SQL statement
            String sql = await _CommandText.EvaluateString(null, null).ConfigureAwait(false);

            try
            {
                using var cmSQL = cnSQL.CreateCommand();
                // Must match the data pass below: both passes have to bind identically,
                // or a report can compile and then fail at run time.
                bool bindByName = TrySetBindByName(cmSQL);
                cmSQL.CommandText = await AddParametersAsLiterals(null, cnSQL, sql, false).ConfigureAwait(false);
                if (this._QueryCommandType == QueryCommandTypeEnum.StoredProcedure)
                    cmSQL.CommandType = CommandType.StoredProcedure;

                await AddParameters(null, cnSQL, cmSQL, false, bindByName).ConfigureAwait(false);
                // Schema pass: only column metadata is needed, the query must not be executed at compile time.
                using var dr = await CreateDataReader(cmSQL, CommandBehavior.SchemaOnly).ConfigureAwait(false);

                if (dr.FieldCount < 10)
                    _Columns = new ListDictionary(); // Hashtable is overkill for small lists
                else
                    _Columns = new Hashtable(dr.FieldCount);

                for (int i = 0; i < dr.FieldCount; i++)
                {
                    QueryColumn qc = new QueryColumn(i, dr.GetName(i), Type.GetTypeCode(dr.GetFieldType(i)));

                    try { _Columns.Add(qc.colName, qc); }
                    catch // name has already been added to list: 
                    { // According to the RDL spec SQL names are matched by Name not by relative
                      //   position: this seems wrong to me and causes this problem; but 
                      //   user can fix by using "as" keyword to name columns in Select 
                      //    e.g.  Select col as "col1", col as "col2" from tableA
                        OwnerReport.rl.LogError(8, String.Format("Column '{0}' is not uniquely defined within the SQL Select columns.", qc.colName));
                    }
                }
            }
            catch (Exception e)
            {
                // Some queries can't be described without running them. SQL Server answers SchemaOnly
                // with SET FMTONLY ON, so a batch that fills a temp table and then reads it fails here
                // although it runs. The schema pass only checks the fields, so its failure is a warning:
                // the fields are taken as declared in the report, and the data pass runs the query and
                // reports any error it really has.
                _Columns = null;
                OwnerReport.rl.LogError(4, "SQL Exception during report compilation of DataSet '" + DataSetName + "': " +
                    e.Message + "\r\nSQL: " + sql + "\r\nThe query's fields are taken as declared in the report.");
            }
        }

        // For messages: the name of the DataSet this query belongs to.
        private string DataSetName => (Parent as DataSetDefn)?.Name?.Nm ?? "";

        private static async Task<IDataReader> CreateDataReader(IDbCommand cmSQL, CommandBehavior behavior)
        {
            IDataReader dr;
            if (cmSQL is DbCommand dbCommand)
            {
                dr = await dbCommand.ExecuteReaderAsync(behavior).ConfigureAwait(false);
            }
            else if (cmSQL is IAsyncDataCommand asyncCommand)
            {
                dr = await asyncCommand.ExecuteReaderAsync(behavior).ConfigureAwait(false);
            }
            else
            {
                dr = cmSQL.ExecuteReader(behavior);
            }

            return dr;
        }

        /// <param name="mostRows">Reading stops after this many rows, when the query's own limit is not lower.</param>
        /// <param name="mostSeconds">What a query without a timeout of its own, or with a longer one, gets; 0 for no limit.</param>
        internal async Task<bool> GetData(Report rpt, Fields flds, Filters f, int mostRows = int.MaxValue, int mostSeconds = 0)
        {
            Rows uData = this.GetMyUserData(rpt);
            if (uData != null)
            {
                await FilterUserData(rpt, uData, f).ConfigureAwait(false);
                this.SetMyData(rpt, uData);
                return uData.Data == null || uData.Data.Count == 0 ? false : true;
            }

            // Treat this as a SQL statement
            DataSourceDefn ds = _DataSourceDefn;
            if (ds == null || _CommandText == null)
            {
                this.SetMyData(rpt, null);
                return false;
            }

            IDbConnection cnSQL = ds.SqlConnect(rpt);
            if (cnSQL == null)
            {
                // SkipDatabaseSchemaValidation keeps the data pass from connecting, for reports whose
                // data is all pushed with SetData. A query with no data pushed is then never run, and
                // without this the report renders empty with nothing to say why.
                if (OwnerReport.SkipDatabaseSchemaValidation)
                {
                    rpt.rl.LogError(4, "DataSet '" + DataSetName + "' has a query but no data was supplied with SetData, " +
                        "and SkipDatabaseSchemaValidation is set, so the query was not run and the DataSet is empty. " +
                        "Supply its data with SetData, or clear SkipDatabaseSchemaValidation to run the query.");
                }
                this.SetMyData(rpt, null);
                return false;
            }

            Rows _Data = new Rows(rpt, null, null, null);       // no sorting and grouping at base data
            String sql = await _CommandText.EvaluateString(rpt, null).ConfigureAwait(false);

            try
            {
                using var cmSQL = cnSQL.CreateCommand();
                bool bindByName = TrySetBindByName(cmSQL);
                if (!await BindLists(rpt, cnSQL, cmSQL, sql, bindByName).ConfigureAwait(false))
                {
                    cmSQL.CommandText = await AddParametersAsLiterals(rpt, cnSQL, sql, true).ConfigureAwait(false);
                    await AddParameters(rpt, cnSQL, cmSQL, true, bindByName).ConfigureAwait(false);
                }
                if (this._QueryCommandType == QueryCommandTypeEnum.StoredProcedure)
                    cmSQL.CommandType = CommandType.StoredProcedure;
                if (mostSeconds > 0 && (this._Timeout <= 0 || this._Timeout > mostSeconds))
                    cmSQL.CommandTimeout = mostSeconds;
                else if (this._Timeout > 0)
                    cmSQL.CommandTimeout = this._Timeout;

                // Data pass: rows are required, so the reader must not be opened with SchemaOnly.
                // SingleResult (not Default) is what this call site used before CreateDataReader
                // was extracted: only one result set is ever read, and the bundled file-based
                // providers (JSON, XML, text, web service, ...) accept SingleResult or SchemaOnly
                // and reject anything else.
                using var dr = await CreateDataReader(cmSQL, CommandBehavior.SingleResult).ConfigureAwait(false);

                List<Row> ar = new List<Row>();
                _Data.Data = ar;
                int rowCount = 0;
                int maxRows = Math.Min(_RowLimit > 0 ? _RowLimit : int.MaxValue, mostRows);
                int fieldCount = flds.Items.Count;

                // Determine the query column number for each field
                int[] qcn = new int[flds.Items.Count];
                foreach (Field fld in flds)
                {
                    qcn[fld.ColumnNumber] = -1;
                    if (fld.Value != null)
                        continue;
                    try
                    {
                        qcn[fld.ColumnNumber] = dr.GetOrdinal(fld.DataField);
                    }
                    catch
                    {
                        qcn[fld.ColumnNumber] = -1;
                    }
                    // With the columns known at parse time, Field.FinalPass has already reported a
                    // missing DataField; without them this is the first chance to.
                    if (qcn[fld.ColumnNumber] < 0 && _Columns == null)
                        rpt.rl.LogError(4, "DataField '" + fld.DataField + "' not returned by query of DataSet '" + DataSetName + "'.");
                }

                // The columns that come from the query, worked out once: enumerating the fields for every row
                // allocated an enumerator (and a wrapper) per row.
                var fromQuery = new List<(int Field, int Column)>(fieldCount);
                for (int fi = 0; fi < qcn.Length; fi++)
                {
                    if (qcn[fi] != -1)
                        fromQuery.Add((fi, qcn[fi]));
                }

                var asyncReader = dr as IAsyncDataReader;
                while (asyncReader != null ? await asyncReader.ReadAsync().ConfigureAwait(false) : dr.Read())
                {
                    Row or = new Row(_Data, fieldCount);

                    for (int ci = 0; ci < fromQuery.Count; ci++)
                    {
                        or.Data[fromQuery[ci].Field] = dr.GetValue(fromQuery[ci].Column);
                        or.SetColumnPresent(fromQuery[ci].Field);
                    }

                    // Apply the filters
                    if (f == null || await f.Apply(rpt, or).ConfigureAwait(false))
                    {
                        or.RowNumber = rowCount;    // 
                        rowCount++;
                        ar.Add(or);
                    }
                    if (--maxRows <= 0)             // don't retrieve more than max
                        break;
                }
                ar.TrimExcess();        // free up any extraneous space; can be sizeable for large # rows
                if (f != null)
                    await f.ApplyFinalFilters(rpt, _Data, false).ConfigureAwait(false);
                //#if DEBUG
                //				rpt.rl.LogError(4, "Rows Read:" + ar.Count.ToString() + " SQL:" + sql );
                //#endif
            }
            catch (Exception e)
            {
                // Issue #35 - Kept the logging
                rpt.rl.LogError(8, "SQL Exception" + e.Message + "\r\n" + e.StackTrace);
                throw;
            }

            this.SetMyData(rpt, _Data);
            return _Data == null || _Data.Data == null || _Data.Data.Count == 0 ? false : true;
        }

        // Obtain the data from the XML
        internal async Task<bool> GetData(Report rpt, string xmlData, Fields flds, Filters f)
        {
            Rows uData = this.GetMyUserData(rpt);
            if (uData != null)
            {
                await FilterUserData(rpt, uData, f).ConfigureAwait(false);
                this.SetMyData(rpt, uData);
                return uData.Data == null || uData.Data.Count == 0 ? false : true;
            }

            int fieldCount = flds.Items.Count;

            XmlDocument doc = new XmlDocument();
            doc.PreserveWhitespace = false;
            doc.LoadXml(xmlData);

            XmlNode xNode;
            xNode = doc.LastChild;
            if (xNode == null || !(xNode.Name == "Rows" || xNode.Name == "fyi:Rows"))
            {
                throw new Exception(Strings.Query_Error_XMLMustContainTopLevelRows);
            }

            Rows _Data = new Rows(rpt, null, null, null);
            List<Row> ar = new List<Row>();
            _Data.Data = ar;

            int rowCount = 0;
            foreach (XmlNode xNodeRow in xNode.ChildNodes)
            {
                if (xNodeRow.NodeType != XmlNodeType.Element)
                {
                    continue;
                }
                if (xNodeRow.Name != "Row")
                {
                    continue;
                }
                Row or = new Row(_Data, fieldCount);
                foreach (XmlNode xNodeColumn in xNodeRow.ChildNodes)
                {
                    Field fld = (Field)(flds.Items[xNodeColumn.Name]);	// Find the column
                    if (fld == null)
                    {
                        continue;			// Extraneous data is ignored
                    }
                    or.SetColumnPresent(fld.ColumnNumber);
                    TypeCode tc = fld.qColumn != null ? fld.qColumn.colType : fld.Type;

                    if (xNodeColumn.InnerText == null || xNodeColumn.InnerText.Length == 0)
                    {
                        or.Data[fld.ColumnNumber] = null;
                    }
                    else if (tc == TypeCode.String)
                    {
                        or.Data[fld.ColumnNumber] = xNodeColumn.InnerText;
                    }
                    else if (tc == TypeCode.DateTime)
                    {
                        try
                        {
                            or.Data[fld.ColumnNumber] =
                                Convert.ToDateTime(xNodeColumn.InnerText,
                                System.Globalization.DateTimeFormatInfo.InvariantInfo);
                        }
                        catch	// all conversion errors result in a null value
                        {
                            or.Data[fld.ColumnNumber] = null;
                        }
                    }
                    else
                    {
                        try
                        {
                            or.Data[fld.ColumnNumber] =
                                Convert.ChangeType(xNodeColumn.InnerText, tc, NumberFormatInfo.InvariantInfo);
                        }
                        catch	// all conversion errors result in a null value
                        {
                            or.Data[fld.ColumnNumber] = null;
                        }
                    }
                }
                // Apply the filters 
                if (f == null || await f.Apply(rpt, or).ConfigureAwait(false))
                {
                    or.RowNumber = rowCount;    // 
                    rowCount++;
                    ar.Add(or);
                }
            }

            ar.TrimExcess();		// free up any extraneous space; can be sizeable for large # rows
            if (f != null)
            {
                await f.ApplyFinalFilters(rpt, _Data, false).ConfigureAwait(false);
            }

            SetMyData(rpt, _Data);
            return _Data == null || _Data.Data == null || _Data.Data.Count == 0 ? false : true;

        }

        // Object rows are mapped through the runtime type of each item. Callers that can name the
        // item type should use SetDataCore with an annotated type instead.
        [RequiresUnreferencedCode("Reflects over user-provided object types to map fields; members may be trimmed")]
        internal Task SetData(Report rpt, IEnumerable ie, Fields flds, Filters f, bool collection = false)
            => SetDataCore(rpt, ie, flds, f, collection, null);

        /// <param name="mappedType">
        /// The type whose public fields and properties are matched to the dataset fields when
        /// <paramref name="collection"/> is false. Null means use each item's runtime type.
        /// </param>
        internal async Task SetDataCore(Report rpt, IEnumerable ie, Fields flds, Filters f, bool collection,
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.PublicProperties)] Type mappedType)
        {
            if (ie == null)         // Does user want to remove user data?
            {
                SetMyUserData(rpt, null);
                return;
            }

            Rows rows = new Rows(rpt, null, null, null);		// no sorting and grouping at base data

            List<Row> ar = new List<Row>();
            rows.Data = ar;
            int rowCount = 0;
            int maxRows = _RowLimit > 0 ? _RowLimit : int.MaxValue;
            int fieldCount = flds.Items.Count;
            Field[] orderedFields = null;
            foreach (object dt in ie)
            {
                // Build the row
                Row or = new Row(rows, fieldCount);

                if (collection)
                {
                    if (dt is IDictionary)
                    {
                        IDictionary dic = (IDictionary)dt;
                        foreach (Field fld in flds)
                        {
                            if (dic.Contains(fld.Name.Nm))
                            {
                                or.Data[fld.ColumnNumber] = dic[fld.Name.Nm];
                                or.SetColumnPresent(fld.ColumnNumber);
                            }
                        }
                    }
                    else if (dt is IEnumerable)
                    {
                        if (orderedFields == null)
                        {
                            orderedFields = new Field[fieldCount];
                            foreach (Field fld in flds)
                            {
                                orderedFields[fld.ColumnNumber] = fld;
                            }
                        }
                        IEnumerator inum = ((IEnumerable)dt).GetEnumerator();
                        foreach (Field fld in orderedFields)
                        {
                            if (!inum.MoveNext())
                                break;
                            or.Data[fld.ColumnNumber] = inum.Current;
                            or.SetColumnPresent(fld.ColumnNumber);
                        }
                    }
                }
                else
                {
                    // Go thru each field and try to obtain a value
                    foreach (Field fld in flds)
                    {
                        if (mappedType != null)
                        {
                            if (TryReadMember(mappedType, fld.Name.Nm, dt, out object value))
                            {
                                or.Data[fld.ColumnNumber] = value;
                                or.SetColumnPresent(fld.ColumnNumber);
                            }
                        }
                        else if (TryReadMemberOfRuntimeType(dt, fld.Name.Nm, out object value2))
                        {
                            or.Data[fld.ColumnNumber] = value2;
                            or.SetColumnPresent(fld.ColumnNumber);
                        }
                    }
                }

                // Filtered when the report gets its data (FilterUserData)
                or.RowNumber = rowCount;
                rowCount++;
                ar.Add(or);
                if (--maxRows <= 0)             // don't retrieve more than max
                    break;
            }
            ar.TrimExcess();        // free up any extraneous space; can be sizeable for large # rows

            SetMyUserData(rpt, rows);
        }

        private void FallBackToPosition(Report rpt, IDataReader dr, Field fld, int[] ordinals)
        {
            // Earlier releases copied the reader's columns by position, so a host reader whose
            // column names differ from DataField still supplied the right values. Keep that.
            if (fld.ColumnNumber < dr.FieldCount)
                ordinals[fld.ColumnNumber] = fld.ColumnNumber;
            rpt.rl.LogError(4, "DataField '" + fld.DataField + "' not returned by query of DataSet '" + DataSetName + "'.");
        }

        internal async Task SetData(Report rpt, IDataReader dr, Fields flds, Filters f)
        {
            if (dr == null)         // Does user want to remove user data?
            {
                SetMyUserData(rpt, null);
                return;
            }

            Rows rows = new Rows(rpt, null, null, null);		// no sorting and grouping at base data

            List<Row> ar = new List<Row>();
            rows.Data = ar;
            int rowCount = 0;
            int maxRows = _RowLimit > 0 ? _RowLimit : int.MaxValue;
            
            var asyncReader = dr as IAsyncDataReader;
            int fieldCount = flds?.Items.Count ?? 0;
            var ordinals = new int[flds?.Items.Count ?? 0];
            if (flds != null)
            {
                for (int i = 0; i < ordinals.Length; i++)
                    ordinals[i] = -1;
                foreach (Field fld in flds.Items.Values)
                {
                    if (fld.Value != null || fld.DataField == null || fld.ColumnNumber < 0 || fld.ColumnNumber >= ordinals.Length)
                        continue;
                    try { ordinals[fld.ColumnNumber] = dr.GetOrdinal(fld.DataField); }
                    catch (IndexOutOfRangeException) { FallBackToPosition(rpt, dr, fld, ordinals); }
                    catch (ArgumentException) { FallBackToPosition(rpt, dr, fld, ordinals); }
                }
            }
            while (asyncReader != null ? await asyncReader.ReadAsync().ConfigureAwait(false) : dr.Read())
            {
                if (fieldCount > 0)
                {
                    Row or = new Row(rows, fieldCount);
                    for (int i = 0; i < ordinals.Length; i++)
                        if (ordinals[i] >= 0)
                        {
                            or.Data[i] = dr.GetValue(ordinals[i]);
                            or.SetColumnPresent(i);
                        }
                    or.RowNumber = rowCount;
                    rowCount++;
                    ar.Add(or);
                }
                else
                {
                    Row or = new Row(rows, dr.FieldCount);
                    dr.GetValues(or.Data);
                    for (int i = 0; i < dr.FieldCount; i++)
                        or.SetColumnPresent(i);
                    or.RowNumber = rowCount;
                    rowCount++;
                    ar.Add(or);
                }
                if (--maxRows <= 0)             // don't retrieve more than max
                    break;
            }
            ar.TrimExcess();        // free up any extraneous space; can be sizeable for large # rows

            SetMyUserData(rpt, rows);
        }

        internal async Task SetData(Report rpt, DataTable dt, Fields flds, Filters f)
        {
            if (dt == null)         // Does user want to remove user data?
            {
                SetMyUserData(rpt, null);
                return;
            }

            Rows rows = new Rows(rpt, null, null, null);		// no sorting and grouping at base data

            List<Row> ar = new List<Row>();
            rows.Data = ar;
            int rowCount = 0;
            int maxRows = _RowLimit > 0 ? _RowLimit : int.MaxValue;

            // A DataSet whose RDL has no <Fields> element at all (a real, valid shape for
            // a report with no database/formula/parameter fields -- e.g. a static
            // boilerplate letter with only literal text) leaves the definition's Fields
            // null, not an empty collection (see DataSetDefn.cs: _Fields stays null unless
            // an actual <Fields> node was present to parse). Treat that the same as zero
            // fields rather than dereferencing it.
            int fieldCount = flds?.Items.Count ?? 0;
            foreach (DataRow dr in dt.Rows)
            {
                Row or = new Row(rows, fieldCount);
                // Loop thru the columns obtaining the data values by name
                if (flds != null)
                foreach (Field fld in flds.Items.Values)
                {
                    // A calculated field has no DataField to read - its value comes from
                    // its Value expression - and a pushed table is the caller's own, so it
                    // need not carry every column the report declares. Either way there is
                    // no source column, and the field is left null for the expression pass
                    // to fill or the report to render empty. This is what the query path
                    // above already does; without it, pushing data into a report whose
                    // DataSet holds even one calculated field threw from inside
                    // DataColumnCollection instead of rendering.
                    if (fld.Value != null || fld.DataField == null)
                        continue;
                    if (!dt.Columns.Contains(fld.DataField))
                        continue;
                    or.SetColumnPresent(fld.ColumnNumber);
                    or.Data[fld.ColumnNumber] = dr[fld.DataField];
                }
                // Filtered when the report gets its data (FilterUserData)
                or.RowNumber = rowCount;
                rowCount++;
                ar.Add(or);
                if (--maxRows <= 0)             // don't retrieve more than max
                    break;
            }
            ar.TrimExcess();        // free up any extraneous space; can be sizeable for large # rows

            SetMyUserData(rpt, rows);
        }

        internal async Task SetData(Report rpt, XmlDocument xmlDoc, Fields flds, Filters f)
        {
            if (xmlDoc == null)         // Does user want to remove user data?
            {
                SetMyUserData(rpt, null);
                return;
            }

            Rows rows = new Rows(rpt, null, null, null);        // no sorting and grouping at base data

            XmlNode xNode;
            xNode = xmlDoc.LastChild;
            if (xNode == null || !(xNode.Name == "Rows" || xNode.Name == "fyi:Rows"))
            {
                throw new Exception(Strings.Query_Error_XMLMustContainTopLevelRows);
            }

            List<Row> ar = new List<Row>();
            rows.Data = ar;

            int rowCount = 0;
            int fieldCount = flds.Items.Count;
            foreach (XmlNode xNodeRow in xNode.ChildNodes)
            {
                if (xNodeRow.NodeType != XmlNodeType.Element)
                    continue;
                if (xNodeRow.Name != "Row")
                    continue;
                Row or = new Row(rows, fieldCount);
                foreach (XmlNode xNodeColumn in xNodeRow.ChildNodes)
                {
                    Field fld = (Field)(flds.Items[xNodeColumn.Name]);  // Find the column
                    if (fld == null)
                        continue;           // Extraneous data is ignored
                    or.SetColumnPresent(fld.ColumnNumber);
                    if (xNodeColumn.InnerText == null || xNodeColumn.InnerText.Length == 0)
                        or.Data[fld.ColumnNumber] = null;
                    else if (fld.Type == TypeCode.String)
                        or.Data[fld.ColumnNumber] = xNodeColumn.InnerText;
                    else
                    {
                        try
                        {
                            or.Data[fld.ColumnNumber] =
                                Convert.ChangeType(xNodeColumn.InnerText, fld.Type, NumberFormatInfo.InvariantInfo);
                        }
                        catch   // all conversion errors result in a null value
                        {
                            or.Data[fld.ColumnNumber] = null;
                        }
                    }
                }
                // Filtered when the report gets its data (FilterUserData)
                or.RowNumber = rowCount;
                rowCount++;
                ar.Add(or);
            }

            ar.TrimExcess();        // free up any extraneous space; can be sizeable for large # rows

            SetMyUserData(rpt, rows);
        }

        /// <summary>
        /// Enables named parameter binding on providers that support it.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <see cref="IDbCommand"/> has no concept of named versus positional binding, so
        /// each provider's own default applies. ODP.NET defaults <c>BindByName</c> to
        /// <c>false</c>: parameters bind in the order they were added rather than by name,
        /// even though the SQL uses named placeholders such as <c>:Facility</c> and
        /// <see cref="AddParameters"/> gives every parameter a name.
        /// </para>
        /// <para>
        /// Two problems follow. A bind variable cannot be repeated: if <c>:Facility</c>
        /// appears five times Oracle sees five placeholders while the engine supplies one
        /// parameter, and the statement fails with ORA-01008. And if the order of
        /// &lt;QueryParameter&gt; elements does not match the order the placeholders appear
        /// in the SQL, every value binds to the wrong placeholder - the report renders
        /// successfully with incorrect data and no error is raised.
        /// </para>
        /// <para>
        /// The property is set by reflection so RdlEngine keeps no compile-time dependency
        /// on ODP.NET or any other provider assembly. Providers that do not expose
        /// <c>BindByName</c> are unaffected: the property is absent and this is a no-op.
        /// </para>
        /// </remarks>
        /// <returns>
        /// True if the command now binds by name. Callers must pass this to
        /// <see cref="AddParameters"/>, which names parameters differently in each mode.
        /// </returns>
        [UnconditionalSuppressMessage("Trimming", "IL2075",
            Justification = "BindByName is an optional, best-effort provider property. If the trimmer removed it the lookup returns null and this is a no-op.")]
        private static PropertyInfo GetBindByNameProperty(IDbCommand cmd)
            => cmd.GetType().GetProperty("BindByName");

        // Matches a public field, then a public property, by name (case sensitive).
        private static bool TryReadMember(
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.PublicProperties)] Type type,
            string name, object instance, out object value)
        {
            FieldInfo fi = type.GetField(name, BindingFlags.Instance | BindingFlags.Public);
            if (fi != null)
            {
                value = fi.GetValue(instance);
                return true;
            }
            PropertyInfo pi = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
            if (pi != null)
            {
                value = pi.GetValue(instance, null);
                return true;
            }
            value = null;
            return false;
        }

        [UnconditionalSuppressMessage("Trimming", "IL2072",
            Justification = "Only reached from the unannotated SetData overload, which is itself marked RequiresUnreferencedCode.")]
        private static bool TryReadMemberOfRuntimeType(object instance, string name, out object value)
            => TryReadMember(instance.GetType(), name, instance, out value);

        private static bool TrySetBindByName(IDbCommand cmd)
        {
            try
            {
                var pi = GetBindByNameProperty(cmd);
                if (pi != null && pi.CanWrite && pi.PropertyType == typeof(bool))
                {
                    pi.SetValue(cmd, true, null);
                    return true;
                }
            }
            catch
            {
                // Deliberately non-fatal. If the property cannot be set the command still
                // works, falling back to the provider default. Better to run with the
                // previous behaviour than to fail the report outright.
            }
            return false;
        }

        /// <remarks>
        /// <paramref name="bindByName"/> must reflect what <see cref="TrySetBindByName"/>
        /// did to this command, because the two binding modes need different parameter
        /// names. Historically every parameter was named with a leading '@'. That is SQL
        /// Server syntax, and it was harmless only because binding was positional: with
        /// BindByName off the provider ignores names and matches on the order parameters
        /// were added. Once BindByName is on, the name is what the provider matches against
        /// the placeholder in the SQL, so a parameter named '@FacNbr' matches nothing in a
        /// statement containing :FacNbr and the command fails with ORA-50028. When binding
        /// by name the bare name is used; ODP.NET accepts it with or without the ':' prefix.
        /// </remarks>
        private async Task AddParameters(Report rpt, IDbConnection cn, IDbCommand cmSQL, bool bValue, bool bindByName)
        {
            // any parameters to substitute
            if (this._QueryParameters == null ||
                this._QueryParameters.Items == null ||
                this._QueryParameters.Items.Count == 0 ||
                this._QueryParameters.ContainsArray)            // arrays get handled by AddParametersAsLiterals
                return;

            // AddParametersAsLiterals handles it when there is replacement
            if (RdlEngineConfig.DoParameterReplacement(Provider, cn))
                return;

            foreach (QueryParameter qp in this._QueryParameters.Items)
            {
                string paramName;

                if (bindByName)
                {   // the name must match the placeholder in the SQL; no '@'
                    paramName = qp.Name.Nm[0] == '@' ? qp.Name.Nm.Substring(1) : qp.Name.Nm;
                }
                else if (qp.Name.Nm[0] == '@')
                {   // positional binding: names are ignored, so keep the historical naming
                    paramName = qp.Name.Nm;
                }
                else
                {
                    paramName = "@" + qp.Name.Nm;
                }
                object pvalue = bValue ? await qp.Value.Evaluate(rpt, null).ConfigureAwait(false) : null;
                IDbDataParameter dp = cmSQL.CreateParameter();

                dp.ParameterName = paramName;
                if (!bValue)
                {   // Issue #312. The schema pass has no real value to bind, and an untyped
                    // null is not something every provider can work with: Npgsql cannot pick a
                    // wire format from it, Microsoft.Data.Sqlite rejects it outright with
                    // "Value must be set". Either way the report failed to parse, because this
                    // runs inside FinalPass.
                    //
                    // Give it a typed placeholder instead. The query is not executed here -
                    // the reader is opened with CommandBehavior.SchemaOnly - so the value is
                    // never used for anything; it only has to be bindable. This mirrors what
                    // AddParametersAsLiterals already substitutes for the replacement
                    // providers, right down to the type codes it recognises.
                    SchemaPassPlaceholder(qp.Value?.GetTypeCode() ?? TypeCode.Object,
                        out DbType dbType, out pvalue);
                    dp.DbType = dbType;
                }

                if (pvalue is ArrayList)    // Probably a MultiValue Report parameter result
                {
                    ArrayList ar = (ArrayList)pvalue;
                    dp.Value = ToTypedArray(ar);
                }
                else
                    // Issue #542. ADO.NET providers treat a parameter whose Value is a CLR null
                    // as not set at all (SqlClient omits it from the call entirely), so a report
                    // parameter evaluating to Nothing must become DBNull.Value, not null.
                    dp.Value = pvalue ?? (object)DBNull.Value;
                cmSQL.Parameters.Add(dp);
            }
        }

        // A multi-value parameter becomes a strongly typed array so providers can bind it as a list.
        // The common element types are handled without reflection; any other type needs
        // ArrayList.ToArray(Type), which is unavailable under Native AOT (fall back to object[]).
        [UnconditionalSuppressMessage("AOT", "IL3050",
        	Justification = "Guarded by RuntimeFeature.IsDynamicCodeSupported; the analyzer only recognises that guard when targeting net9.0 or later.")]
        private static Array ToTypedArray(ArrayList ar)
        {
            Type t = ar[0].GetType();
            if (t == typeof(string)) return CopyToArray<string>(ar);
            if (t == typeof(int)) return CopyToArray<int>(ar);
            if (t == typeof(long)) return CopyToArray<long>(ar);
            if (t == typeof(short)) return CopyToArray<short>(ar);
            if (t == typeof(byte)) return CopyToArray<byte>(ar);
            if (t == typeof(decimal)) return CopyToArray<decimal>(ar);
            if (t == typeof(double)) return CopyToArray<double>(ar);
            if (t == typeof(float)) return CopyToArray<float>(ar);
            if (t == typeof(bool)) return CopyToArray<bool>(ar);
            if (t == typeof(DateTime)) return CopyToArray<DateTime>(ar);
            if (t == typeof(Guid)) return CopyToArray<Guid>(ar);
            if (RuntimeFeature.IsDynamicCodeSupported)
                return ar.ToArray(t);
            return ar.ToArray();
        }

        private static T[] CopyToArray<T>(ArrayList ar)
        {
            T[] result = new T[ar.Count];
            ar.CopyTo(result);
            return result;
        }

        /// <summary>
        /// The type and stand-in value a query parameter carries on the compile-time schema
        /// pass, where the real value is not evaluated. Mirrors the placeholder literals
        /// AddParametersAsLiterals substitutes for the replacement providers, including its
        /// treatment of an unknown type as text.
        /// </summary>
        private static void SchemaPassPlaceholder(TypeCode tc, out DbType dbType, out object value)
        {
            switch (tc)
            {
                case TypeCode.Boolean:
                    dbType = DbType.Boolean; value = false; break;
                case TypeCode.Byte:
                    dbType = DbType.Byte; value = (byte)0; break;
                case TypeCode.SByte:
                    dbType = DbType.SByte; value = (sbyte)0; break;
                case TypeCode.Int16:
                    dbType = DbType.Int16; value = (short)0; break;
                case TypeCode.UInt16:
                    dbType = DbType.UInt16; value = (ushort)0; break;
                case TypeCode.Int32:
                    dbType = DbType.Int32; value = 0; break;
                case TypeCode.UInt32:
                    dbType = DbType.UInt32; value = 0u; break;
                case TypeCode.Int64:
                    dbType = DbType.Int64; value = 0L; break;
                case TypeCode.UInt64:
                    dbType = DbType.UInt64; value = 0ul; break;
                case TypeCode.Single:
                    dbType = DbType.Single; value = 0f; break;
                case TypeCode.Double:
                    dbType = DbType.Double; value = 0d; break;
                case TypeCode.Decimal:
                    dbType = DbType.Decimal; value = 0m; break;
                case TypeCode.DateTime:
                    dbType = DbType.DateTime; value = new DateTime(1900, 1, 1); break;
                case TypeCode.Char:
                case TypeCode.String:
                default:
                    dbType = DbType.String; value = string.Empty; break;
            }
        }

        // Databases limit how many parameters a query takes: SQL Server to 2,100.
        internal const int MostBoundValues = 1000;

        /// <summary>
        /// Binds the parameters of a query that has multi-value ones: "IN (@Region)" becomes "IN (@Region_v0, @Region_v1)",
        /// so no value is ever part of the SQL. False when they have to be written into it, as AddParametersAsLiterals does.
        /// </summary>
        private async Task<bool> BindLists(Report rpt, IDbConnection cn, IDbCommand cmSQL, string sql, bool bindByName)
        {
            if (_QueryParameters?.Items == null || !_QueryParameters.ContainsArray)
                return false;

            var remote = cmSQL as RemoteCommand;
            // A provider with another mark than '@' (Oracle, which binds by name) only finds the values as text.
            if (remote == null && (cmSQL is not DbCommand || bindByName || RdlEngineConfig.DoParameterReplacement(Provider, cn)
                || _QueryCommandType == QueryCommandTypeEnum.StoredProcedure))
                return false;

            var values = new Dictionary<string, object>(StringComparer.Ordinal);
            int count = 0;
            foreach (QueryParameter qp in _QueryParameters.Items)
            {
                object value = await qp.Value.Evaluate(rpt, null).ConfigureAwait(false);
                values[ParameterMark(qp)] = value;
                count += value is ArrayList list ? list.Count : 1;
            }

            if (remote is { TakesLists: true })
            {
                cmSQL.CommandText = sql;
                foreach (var (name, value) in values)
                    Bind(name, value is ArrayList list ? list.ToArray() : value);
                return true;
            }
            if (count > MostBoundValues)
                return false;

            cmSQL.CommandText = ReplaceMarks(sql, values.Keys, name =>
            {
                if (values[name] is not ArrayList list)
                    return name;
                var names = new List<string>();
                for (int i = 0; i < list.Count; i++)
                    names.Add($"{name}_v{i}");
                return names.Count == 0 ? "null" : string.Join(", ", names);
            });
            foreach (var (name, value) in values)
            {
                if (value is not ArrayList list)
                    Bind(name, value);
                else
                    for (int i = 0; i < list.Count; i++)
                        Bind($"{name}_v{i}", list[i]);
            }
            return true;

            void Bind(string name, object value)
            {
                IDbDataParameter p = cmSQL.CreateParameter();
                p.ParameterName = name;
                p.Value = value ?? DBNull.Value;
                cmSQL.Parameters.Add(p);
            }
        }

        private static string ParameterMark(QueryParameter qp) => qp.Name.Nm[0] == '@' ? qp.Name.Nm : "@" + qp.Name.Nm;

        /// <summary>Replaces the parameters in a query all at once: what is put in for one is not searched for the others.</summary>
        internal static string ReplaceMarks(string sql, IEnumerable<string> marks, Func<string, string> replacement)
        {
            var longestFirst = new List<string>();
            foreach (string mark in marks)
                longestFirst.Add(Regex.Escape(mark));
            longestFirst.Sort((a, b) => b.Length - a.Length);
            return Regex.Replace(sql, "(?:" + string.Join("|", longestFirst) + @")(?![\w@$#])", m => replacement(m.Value), RegexOptions.CultureInvariant);
        }

        private async Task<string> AddParametersAsLiterals(Report rpt, IDbConnection cn, string sql, bool bValue)
        {
            // No parameters means nothing to do
            if (this._QueryParameters == null ||
                this._QueryParameters.Items == null ||
                this._QueryParameters.Items.Count == 0)
                return sql;

            // Only do this for ODBC datasources - AddParameters handles it in other cases
            if (!RdlEngineConfig.DoParameterReplacement(Provider, cn))
            {
                if (!_QueryParameters.ContainsArray)    // when array we do substitution
                    return sql;
            }

            bool backslashEscapes = bValue && BackslashEscapes(Provider, cn);
            var literals = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (QueryParameter qp in _QueryParameters.Items)
            {
                // build the replacement value
                string svalue;
                if (bValue)
                {	// use the value provided
                    svalue = await ParameterValue(rpt, qp, backslashEscapes).ConfigureAwait(false);
                }
                else
                {   // just need a place holder value that will pass parsing
                    switch (qp.Value.Expr.GetTypeCode())
                    {
                        case TypeCode.Char:
                            svalue = "' '";
                            break;
                        case TypeCode.DateTime:
                            svalue = "'1900-01-01 00:00:00'";
                            break;
                        case TypeCode.Decimal:
                        case TypeCode.Double:
                        case TypeCode.Int32:
                        case TypeCode.Int64:
                            svalue = "0";
                            break;
                        case TypeCode.Boolean:
                            svalue = "'false'";
                            break;
                        case TypeCode.String:
                        default:
                            svalue = "' '";
                            break;
                    }
                }
                literals[ParameterMark(qp)] = svalue ?? "";
            }
            return ReplaceMarks(sql, literals.Keys, name => literals[name]);
        }

        // MySQL and MariaDB read \' in a string as a quote, so with only its quotes doubled a value could end the string.
        private static bool BackslashEscapes(string provider, IDbConnection cn) =>
            IsMySql(provider) || IsMySql(cn is OdbcConnection odbc ? odbc.Driver : cn?.GetType().FullName);

        /// <summary>Whether a provider, connection class or ODBC driver file ("myodbc9w.dll", "libmaodbc.so") is one for MySQL or MariaDB.</summary>
        internal static bool IsMySql(string name) =>
            name != null && Regex.IsMatch(name, "mysql|mariadb|myodbc|maodbc", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static string Quote(string value, bool backslashEscapes)
        {
            if (backslashEscapes)
                value = value.Replace("\\", "\\\\");
            return "'" + value.Replace("'", "''") + "'";
        }

        private async Task<string> ParameterValue(Report rpt, QueryParameter qp, bool backslashEscapes)
        {
            if (!qp.IsArray)
            {
                // handle non-array
                string svalue = await qp.Value.EvaluateString(rpt, null).ConfigureAwait(false);
                if (svalue == null)
                    svalue = "null";
                else switch (qp.Value.Expr.GetTypeCode())
                    {
                        case TypeCode.Char:
                        case TypeCode.DateTime:
                        case TypeCode.String:
                            svalue = Quote(svalue, backslashEscapes);
                            break;
                    }
                return svalue;
            }

            StringBuilder sb = new StringBuilder();
            ArrayList ar = await qp.Value.Evaluate(rpt, null).ConfigureAwait(false) as ArrayList;

            if (ar == null)
                return null;

            bool bFirst = true;
            foreach (object v in ar)
            {
                if (!bFirst)
                    sb.Append(", ");
                if (v == null)
                {
                    sb.Append("null");
                }
                else
                {
                    string sv = v.ToString();
                    if (v is string || v is char || v is DateTime)
                        sb.Append(Quote(sv, backslashEscapes));
                    else
                        sb.Append(sv);
                }
                bFirst = false;
            }

            if (sb.Length == 0)
            {
                sb.Append("null");
            }

            return sb.ToString();
        }

        private string Provider
        {
            get
            {
                if (this.DataSourceDefn == null ||
                    this.DataSourceDefn.ConnectionProperties == null)
                    return "";
                return this.DataSourceDefn.ConnectionProperties.DataProvider;
            }
        }

        internal string DataSourceName
        {
            get { return _DataSourceName; }
        }

        internal DataSourceDefn DataSourceDefn
        {
            get { return _DataSourceDefn; }
        }

        internal QueryCommandTypeEnum QueryCommandType
        {
            get { return _QueryCommandType; }
            set { _QueryCommandType = value; }
        }

        internal Expression CommandText
        {
            get { return _CommandText; }
            set { _CommandText = value; }
        }

        internal QueryParameters QueryParameters
        {
            get { return _QueryParameters; }
            set { _QueryParameters = value; }
        }

        internal int Timeout
        {
            get { return _Timeout; }
            set { _Timeout = value; }
        }

        internal IDictionary Columns
        {
            get { return _Columns; }
        }

        // Runtime data
        internal Rows GetMyData(Report rpt)
        {
            return rpt.Cache.Get(this, "data") as Rows;
        }

        private void SetMyData(Report rpt, Rows data)
        {
            if (data == null)
            {
                rpt.Cache.Remove(this, "data");
            }
            else
            {
                rpt.Cache.AddReplace(this, "data", data);
            }
        }

        // Data given with SetData is filtered when the report gets its data, not when it is
        // given: a filter can read the report's parameters, which RunGetData sets first. The
        // rows given are kept whole, so each run filters them afresh.
        private async Task FilterUserData(Report rpt, Rows uData, Filters f)
        {
            if (f == null || !(rpt.Cache.Get(this, "userdataall") is List<Row> all))
                return;
            List<Row> kept = new List<Row>();
            foreach (Row or in all)
            {
                if (await f.Apply(rpt, or).ConfigureAwait(false))
                {
                    or.RowNumber = kept.Count;
                    kept.Add(or);
                }
            }
            uData.Data = kept;
            await f.ApplyFinalFilters(rpt, uData, false).ConfigureAwait(false);
        }

        private Rows GetMyUserData(Report rpt)
        {
            return rpt.Cache.Get(this, "userdata") as Rows;
        }

        private void SetMyUserData(Report rpt, Rows data)
        {
            if (data == null)
            {
                rpt.Cache.Remove(this, "userdata");
                rpt.Cache.Remove(this, "userdataall");
            }
            else
            {
                rpt.Cache.AddReplace(this, "userdata", data);
                rpt.Cache.AddReplace(this, "userdataall", data.Data);
            }
        }

    }
}
