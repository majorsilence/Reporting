

using System;
using System.Xml;
using System.Collections;
using System.Globalization;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// Represent a report parameter (name, default value, runtime value,
	///</summary>
	[Serializable]
	internal class ReportParameter : ReportLink
	{
		// The keys of a parameter's value, and of a multi-value parameter's values, in the
		// report's run cache. They outlast a render: see RCache.TransferRunDataTo.
		internal const string RuntimeValueKey = "runtimevalue";
		internal const string RuntimeValuesKey = "rtvs";

		Name _Name;			// Name of the parameter 
		// Note: Parameter names need only be
		// unique within the containing Parameters collection
		TypeCode _dt;	// The data type of the parameter
		bool _NumericType=false;	// true if _dt is a numeric type
		bool _Nullable;		// Indicates the value for this parameter is allowed to be Null.
		DefaultValue _DefaultValue;		// Default value to use for the parameter (if not provided by the user)
		// If no value is provided as a part of the
		//	  definition or by the user, the value is
		// null. Required if there is no Prompt and
		//  either Nullable is False or a ValidValues
		// list is provided that does not contain Null
		// (an omitted Value).
		bool _AllowBlank;	// Indicates the value for this parameter is
		// allowed to be the empty string. Ignored
		// if DataType is not string.
		string _Prompt;		// The user prompt to display when asking
		// for parameter values
		// If omitted, the user should not be
		// prompted for a value for this parameter.
		ValidValues _ValidValues; // Possible values for the parameter (for an
		//	end-user prompting interface)
		bool _Hidden=false;					// indicates parameter should not be showed to user
		bool _MultiValue=false;				// indicates parameter is a collection - expressed as 0 based arrays Parameters!p1.Value(0)
		TrueFalseAutoEnum _UsedInQuery; // Enum True | False | Auto (default)
		//	Indicates whether or not the parameter is
		//	used in a query in the report. This is
		//	needed to determine if the queries need
		//	to be re-executed if the parameter
		//	changes. Auto indicates the
		//	UsedInQuery setting should be
		//	autodetected as follows: True if the
		//	parameter is referenced in any query
		//	value expression.		
	
		internal ReportParameter(ReportDefn r, ReportLink p, XmlNode xNode) : base(r, p)
		{
			_Name=null;
			_dt = TypeCode.Object;
			_Nullable = false;
			_DefaultValue=null;
			_AllowBlank=false;
			_Prompt=null;
			_ValidValues=null;
			_UsedInQuery = TrueFalseAutoEnum.Auto;
			// Run thru the attributes
			foreach(XmlAttribute xAttr in xNode.Attributes)
			{
				switch (xAttr.Name)
				{
					case "Name":
						_Name = new Name(xAttr.Value);
						break;
				}
			}
			// Loop thru all the child nodes
			foreach(XmlNode xNodeLoop in xNode.ChildNodes)
			{
				if (xNodeLoop.NodeType != XmlNodeType.Element)
					continue;
				switch (xNodeLoop.Name)
				{
					case "DataType":
						_dt = DataType.GetStyle(xNodeLoop.InnerText, this.OwnerReport);
						_NumericType = DataType.IsNumeric(_dt);
						break;
					case "Nullable":
						_Nullable = XmlUtil.Boolean(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					case "DefaultValue":
						_DefaultValue = new DefaultValue(r, this, xNodeLoop);
						break;
					case "AllowBlank":
						_AllowBlank = XmlUtil.Boolean(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					case "Prompt":
						_Prompt = xNodeLoop.InnerText;
						break;
					case "Hidden":
						_Hidden = XmlUtil.Boolean(xNodeLoop.InnerText, OwnerReport.rl);
						OwnerReport.rl.LogError(4, "ReportParameter element Hidden is currently ignored.");	// TODO
						break;
					case "MultiValue":
						_MultiValue = XmlUtil.Boolean(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					case "ValidValues":
						_ValidValues = new ValidValues(r, this, xNodeLoop);
						break;
					case "UsedInQuery":
						_UsedInQuery = TrueFalseAuto.GetStyle(xNodeLoop.InnerText, OwnerReport.rl);
						break;
					default:	
						// don't know this element - log it
						OwnerReport.rl.LogError(4, "Unknown ReportParameter element '" + xNodeLoop.Name + "' ignored.");
						break;
				}
			}
			if (_Name == null)
				OwnerReport.rl.LogError(8, "ReportParameter name is required but not specified.");

			if (_dt == TypeCode.Object)
				OwnerReport.rl.LogError(8, string.Format("ReportParameter DataType is required but not specified or invalid for {0}.", _Name==null? "<unknown name>": _Name.Nm));
		}

		async override internal Task FinalPass()
		{
			if (_DefaultValue != null)
                await _DefaultValue.FinalPass().ConfigureAwait(false);
			if (_ValidValues != null)
                await _ValidValues.FinalPass().ConfigureAwait(false);
			return;
		}

		internal Name Name
		{
			get { return  _Name; }
			set {  _Name = value; }
		}

		internal async Task<object> GetRuntimeValue(Report rpt)
		{
			object rtv = rpt == null? null:
				rpt.Cache.Get(this, RuntimeValueKey);

			if (rtv != null)
				return rtv; 
			if (_DefaultValue == null)
				return null;
				
			object[] result = await _DefaultValue.GetValue(rpt).ConfigureAwait(false);
			// A query that returns no row, or a null in its first row, gives no value
			if (result == null || result.Length == 0 || result[0] is null or DBNull)
				return null;
			object v = result[0];
			if (v == null || v is DBNull)
				return null;
			rtv = ConvertToDataType(v);
			if (rpt != null)
				rpt.Cache.Add(this, RuntimeValueKey, rtv);

			return rtv;
		}

        internal async Task <ArrayList> GetRuntimeValues(Report rpt)
        {
            ArrayList rtv = rpt == null ? null :
                (ArrayList) rpt.Cache.Get(this, RuntimeValuesKey);

            if (rtv != null)
                return rtv;

            if (_DefaultValue == null)
                return null;

            object[] result = await _DefaultValue.GetValue(rpt).ConfigureAwait(false);
            if (result == null)
                return null;
            // A null is not a value, so it is left out, as a blank one is by SetRuntimeValues
            result = Array.FindAll(result, v => v is not (null or DBNull));

            ArrayList ar = new ArrayList(result.Length);
            foreach (object v in result)
                ar.Add(ConvertToDataType(v));

            if (rpt != null)
                rpt.Cache.Add(this, RuntimeValuesKey, ar);

            return ar;
        }

		internal void SetRuntimeValue(Report rpt, object v)
		{
            if (this.MultiValue)
            {   // ok to only set one parameter of multiValue;  but we still save as MultiValue
                ArrayList ar;
                if (v is string)
                {   // when the value is a string we parse it looking for multiple arguments
                    ParameterLexer pl = new ParameterLexer(v as string);
                    ar = pl.Lex();
                }
                else if (v is ICollection)
                {   // when collection put it in local array
                    ar = new ArrayList(v as ICollection);
                }
                else
                {
                    ar = new ArrayList(1);
                    ar.Add(v);
                } 

                SetRuntimeValues(rpt, ar);
                return;
            }

			object rtv;
			// A null value is only an error when the parameter says it is. Nullable was
			// parsed and exposed but never consulted, so a report rendered without values
			// - the normal case for one converted from a format that prompts for them -
			// died converting null to the declared type instead of leaving the parameter
			// empty.
			if (v == null && _Nullable)
			{
				rpt.Cache.AddReplace(this, RuntimeValueKey, null);
				return;
			}

			// One path for a blank value, whatever the declared type. A blank arrives from a
			// report whose <DefaultValue><Values><Value/></Values></DefaultValue> is empty,
			// or from a degraded field value elsewhere in this pipeline; in neither case did
			// anyone choose the empty string, and in neither case can a converted report
			// prompt for a better one. Treating it as "no value" keeps the render alive,
			// where coercing it to a date or number throws and refusing it kills the report.
			//
			// v is not guaranteed to be a string: a caller pushing typed data (a numeric
			// field bound to a string-typed parameter) reaches here before ConvertToDataType
			// below can coerce it, so a direct (string) cast throws InvalidCastException
			// instead of performing the blank check. Coerce the way it would, purely
			// to ask whether it is empty.
			if ((v as string ?? v?.ToString() ?? "") == "")
			{
				if (!AllowBlank && _dt == TypeCode.String)
				{
					// AllowBlank=false says the author did not want an empty string. Report
					// that, but do not fail the render over a value the user never chose.
					string blankErr = string.Format(
						"Empty string isn't allowed for {0}; treated as no value.", Name.Nm);
					if (rpt == null)
						OwnerReport.rl.LogError(4, blankErr);
					else
						rpt.rl.LogError(4, blankErr);
				}

				if (!AllowBlank || _dt != TypeCode.String)
				{
					rpt.Cache.AddReplace(this, RuntimeValueKey, null);
					return;
				}
			}
			try 
			{
				rtv = ConvertToDataType(v);
			}
			catch (Exception e)
			{
				// illegal parameter passed. The value can be null - a subreport parameter
				// whose expression evaluated to nothing - and reporting it must not
				// dereference it, or the diagnostic throws in place of the real error
				// and the whole render dies with an unexplained NullReferenceException.
                string err = "Illegal parameter value for '" + Name.Nm + "' provided.  Value =" + (v == null ? "(null)" : v.ToString());
                if (rpt == null)
                    OwnerReport.rl.LogError(4, err);
                else
                    rpt.rl.LogError(4, err);
				throw new ArgumentException(string.Format("Unable to convert '{0}' to {1} for {2}", v ?? "(null)", _dt, Name.Nm),e);
			}
			rpt.Cache.AddReplace(this, RuntimeValueKey, rtv);
		}

		// The value, or values, set for a run of the report, to go back to in a later one: a
		// subreport's are set again for each row it runs for (SubreportRun).
		internal (object Value, object Values) SaveRuntimeValue(Report rpt) =>
			(rpt.Cache.Get(this, RuntimeValueKey), rpt.Cache.Get(this, RuntimeValuesKey));

		internal void RestoreRuntimeValue(Report rpt, (object Value, object Values) saved)
		{
			rpt.Cache.AddReplace(this, RuntimeValueKey, saved.Value);
			rpt.Cache.AddReplace(this, RuntimeValuesKey, saved.Values);
		}

        internal void SetRuntimeValues(Report rpt, ArrayList vs)
        {
            if (!this.MultiValue)
                throw new ArgumentException(string.Format("{0} is not a MultiValue parameter. SetRuntimeValues only valid for MultiValue parameters", this.Name.Nm));

            ArrayList ar = new ArrayList(vs.Count);
            foreach (object v in vs)
            {
                object rtv;
                // Empty entries mean "no value" (blank defaults), not values to coerce or
                // reject: skip them rather than failing the whole render.
                if (v is string emptyEntry && emptyEntry.Length == 0
                    && (_dt != TypeCode.String || !AllowBlank))
                {
                    if (_dt == TypeCode.String)
                    {
                        string err = string.Format("Empty string isn't allowed for {0}; entry skipped.", Name.Nm);
                        if (rpt == null)
                            OwnerReport.rl.LogError(4, err);
                        else
                            rpt.rl.LogError(4, err);
                    }
                    continue;
                }
                try
                {
                    rtv = ConvertToDataType(v);
                    ar.Add(rtv);
                }
                catch (Exception e)
                {
                    // illegal parameter passed
                    string err = "Illegal parameter value for '" + Name.Nm + "' provided.  Value =" + v.ToString();
                    if (rpt == null)
                        OwnerReport.rl.LogError(4, err);
                    else
                        rpt.rl.LogError(4, err);
                    throw new ArgumentException(string.Format("Unable to convert '{0}' to {1} for {2}", v, _dt, Name.Nm), e);
                }
            }
            rpt.Cache.AddReplace(this, RuntimeValuesKey, ar);
        }

		// The value as the parameter's DataType, for a value that is set and for a default. Convert.ChangeType
		// refuses the values of SQL Server's uniqueidentifier, time and datetimeoffset columns, which are not
		// IConvertible. A String parameter holds each as one text, the same in every culture, that reads back as
		// the value: {0a00b0c0-...}, 08:30:00 and, with its offset, 2026-01-15T09:00:00.0000000-08:00. A DateTime
		// parameter holds the date and time a DateTimeOffset prints with, and no time zone, so that it does not
		// depend on the time zone of the machine.
		internal object ConvertToDataType(object v)
		{
			switch (v)
			{
				case Guid id when _dt == TypeCode.String:
					return id.ToString("B");
				case TimeSpan time when _dt == TypeCode.String:
					return time.ToString("c");
				case DateTimeOffset moment when _dt == TypeCode.String:
					return moment.ToString("O");
				case DateTimeOffset moment when _dt == TypeCode.DateTime:
					return moment.DateTime;
				case string text when _NumericType:
					return Convert.ChangeType(ConvertStringToNumber(text), _dt);
				default:
					return Convert.ChangeType(v, _dt);
			}
		}

		private object ConvertStringToNumber(string newv)
		{
			// remove any commas, currency symbols (internationalized)
			NumberFormatInfo nfi = NumberFormatInfo.CurrentInfo;
			if(!String.IsNullOrEmpty(nfi.NumberGroupSeparator))
				newv = newv.Replace(nfi.NumberGroupSeparator, "");
			if (!String.IsNullOrEmpty(nfi.CurrencySymbol))
				newv = newv.Replace(nfi.CurrencySymbol, "");
			return newv;
		}

		internal TypeCode dt
		{
			get { return  _dt; }
			set {  _dt = value; }
		}

		internal bool Nullable
		{
			get { return  _Nullable; }
			set {  _Nullable = value; }
		}
		
		internal bool Hidden
		{
			get { return  _Hidden; }
			set {  _Hidden = value; }
		}

		internal bool MultiValue
		{
			get { return  _MultiValue; }
			set {  _MultiValue = value; }
		}

		internal DefaultValue DefaultValue
		{
			get { return  _DefaultValue; }
			set {  _DefaultValue = value; }
		}

		internal bool AllowBlank
		{
			get { return  _AllowBlank; }
			set {  _AllowBlank = value; }
		}

		internal string Prompt
		{
			get { return  _Prompt; }
			set {  _Prompt = value; }
		}

		internal ValidValues ValidValues
		{
			get { return  _ValidValues; }
			set {  _ValidValues = value; }
		}
		

		internal TrueFalseAutoEnum UsedInQuery
		{
			get { return  _UsedInQuery; }
			set {  _UsedInQuery = value; }
		}
	}
/// <summary>
/// Public class used to pass user provided report parameters.
/// </summary>
	public class UserReportParameter
	{
		Report _rpt;
		ReportParameter _rp;
		object[] _DefaultValue;
		string[] _DisplayValues;
		object[] _DataValues;

		internal UserReportParameter(Report rpt, ReportParameter rp)
		{
			_rpt = rpt;
			_rp = rp;
		}
		/// <summary>
		/// Name of the report paramenter.
		/// </summary>
		public string Name
		{
			get { return  _rp.Name.Nm; }
		}

		/// <summary>
		/// Type of the report parameter.
		/// </summary>
		public TypeCode dt
		{
			get { return  _rp.dt; }
		}

		/// <summary>
		/// Is parameter allowed to be null.
		/// </summary>
		public bool Nullable
		{
			get { return  _rp.Nullable; }
		}

		/// <summary>
		/// Default value(s) of the parameter.
		/// </summary>
		[Obsolete("Blocks the calling thread while the default is calculated. Use GetDefaultValueAsync().")]
		public object[] DefaultValue
		{
			get 
			{ 
				if (_DefaultValue == null)
				{
					if (_rp.DefaultValue != null)
					{
						// HACK: async
						_DefaultValue = Task.Run(async () => await _rp.DefaultValue.ValuesCalc(_rpt).ConfigureAwait(false)).GetAwaiter().GetResult();
					}
				}
				return _DefaultValue;
			}
		}

		/// <summary>
		/// Is parameter allowed to be the empty string?
		/// </summary>
		public bool AllowBlank
		{
			get { return  _rp.AllowBlank; }
		}
        /// <summary>
        /// Does parameters accept multiple values?
        /// </summary>
        public bool MultiValue
        {
            get { return _rp.MultiValue; }
        }

		/// <summary>
		/// Text used to prompt for the parameter.
		/// </summary>
		public string Prompt
		{
			get { return  _rp.Prompt; }
		}

		/// <summary>
		/// Default value(s) of the parameter, calculated without blocking the calling thread.
		/// </summary>
		public async Task<object[]> GetDefaultValueAsync()
		{
			if (_DefaultValue == null && _rp.DefaultValue != null)
				_DefaultValue = await _rp.DefaultValue.ValuesCalc(_rpt).ConfigureAwait(false);
			return _DefaultValue;
		}

		/// <summary>
		/// The display values for the parameter.  These may differ from the data values.
		/// </summary>
		[Obsolete("Blocks the calling thread while the values are read. Use GetDisplayValuesAsync().")]
		public string[] DisplayValues
		{
			get 
			{
				if (_DisplayValues == null)
				{
					if (_rp.ValidValues != null)
					{
						// HACK: async
						_DisplayValues = Task.Run(async () => await _rp.ValidValues.DisplayValues(_rpt).ConfigureAwait(false)).GetAwaiter().GetResult();
					}
				}
				return  _DisplayValues;		 
			}
		}

		/// <summary>
		/// The display values for the parameter, read without blocking the calling thread.
		/// </summary>
		public async Task<string[]> GetDisplayValuesAsync()
		{
			if (_DisplayValues == null && _rp.ValidValues != null)
				_DisplayValues = await _rp.ValidValues.DisplayValues(_rpt).ConfigureAwait(false);
			return _DisplayValues;
		}

		/// <summary>
		/// The data values of the parameter.
		/// </summary>
		[Obsolete("Blocks the calling thread while the values are read. Use GetDataValuesAsync().")]
		public object[] DataValues
		{
			get 
			{
				if (_DataValues == null)
				{
					if (_rp.ValidValues != null)
					{
						// HACK: async
						_DataValues = Task.Run(async () => await _rp.ValidValues.DataValues(_rpt).ConfigureAwait(false)).GetAwaiter().GetResult();
					}
				}
				return  _DataValues;		 
			}
		}

		/// <summary>
		/// The data values of the parameter, read without blocking the calling thread.
		/// </summary>
		public async Task<object[]> GetDataValuesAsync()
		{
			if (_DataValues == null && _rp.ValidValues != null)
				_DataValues = await _rp.ValidValues.DataValues(_rpt).ConfigureAwait(false);
			return _DataValues;
		}

        /// <summary>
        /// Obtain the data value from a (potentially) display value
        /// </summary>
        /// <param name="dvalue">Display value</param>
        /// <returns>The data value cooresponding to the display value.</returns>
        private async Task<object> GetDataValueFromDisplayAsync(object dvalue)
        {
            object val = dvalue;
            if (dvalue == null)
                return val;

            string[] displayValues = await GetDisplayValuesAsync().ConfigureAwait(false);
            object[] dataValues = await GetDataValuesAsync().ConfigureAwait(false);
            if (displayValues != null &&
                dataValues != null &&
                displayValues.Length == dataValues.Length)		// this should always be true
            {	// if display values are provided then we may need to 
                //  use the provided value with a display value and use
                //  the cooresponding data value
                string sval = dvalue.ToString();
                for (int index = 0; index < displayValues.Length; index++)
                {
                    if (displayValues[index].CompareTo(sval) == 0)
                    {
                        val = dataValues[index];
                        break;
                    }
                }
            }
            return val;
        }

		/// <summary>
		/// The runtime value of the parameter.
		/// </summary>
		[Obsolete("Blocks the calling thread. Read the value with GetValueAsync() and set it with SetValueAsync().")]
		public object Value
		{
            get
            {
                // HACK: async - synchronous wrapper needed for property getter;
                // use GetValueAsync() when an async context is available.
                return Task.Run(async () => await _rp.GetRuntimeValue(_rpt).ConfigureAwait(false)).GetAwaiter().GetResult();
            }
			set { Task.Run(async () => await SetValueAsync(value).ConfigureAwait(false)).GetAwaiter().GetResult(); }   // compatibility only
		}

        /// <summary>
        /// Asynchronously gets the runtime value of the parameter.
        /// Prefer this over the synchronous Value getter when an async context is available.
        /// </summary>
        public async Task<object> GetValueAsync()
        {
            return await _rp.GetRuntimeValue(this._rpt).ConfigureAwait(false);
        }

        /// <summary>
        /// Sets the runtime value of the parameter. A display value is translated to its data value; a string
        /// given to a MultiValue parameter is parsed into its values, as with the Value setter.
        /// </summary>
        public async Task SetValueAsync(object value)
        {
            if (this.MultiValue && value is string)
            {   // treat this as a multiValue request
                await SetValuesAsync(ParseValue(value as string)).ConfigureAwait(false);
                return;
            }

            _rp.SetRuntimeValue(_rpt, await GetDataValueFromDisplayAsync(value).ConfigureAwait(false));
        }

        /// <summary>
        /// Take a string and parse it into multiple values
        /// </summary>
        /// <param name="v"></param>
        /// <returns></returns>
        private ArrayList ParseValue(string v)
        {
            ParameterLexer pl = new ParameterLexer(v);
            return pl.Lex();
        }

        /// <summary>
        /// The runtime values of the parameter when MultiValue, read without blocking the calling thread.
        /// </summary>
        public async Task<ArrayList> GetValuesAsync()
        {
            return await _rp.GetRuntimeValues(this._rpt).ConfigureAwait(false);
        }

        /// <summary>
        /// Sets the runtime values of the parameter when MultiValue.
        /// </summary>
        public async Task SetValuesAsync(ArrayList values)
        {
            ArrayList ar = new ArrayList(values.Count);
            foreach (object v in values)
            {
                ar.Add(await GetDataValueFromDisplayAsync(v).ConfigureAwait(false));
            }
            _rp.SetRuntimeValues(_rpt, ar);
        }

        /// <summary>
        /// The runtime values of the parameter when MultiValue.
        /// </summary>
        [Obsolete("Blocks the calling thread. Read the values with GetValuesAsync() and set them with SetValuesAsync().")]
        public ArrayList Values
        {
            get { 
				// HACK: async
				return Task.Run(async () => await _rp.GetRuntimeValues(_rpt).ConfigureAwait(false)).GetAwaiter().GetResult(); 
			}
            set { Task.Run(async () => await SetValuesAsync(value).ConfigureAwait(false)).GetAwaiter().GetResult(); }   // compatibility only
        }
    }
}
