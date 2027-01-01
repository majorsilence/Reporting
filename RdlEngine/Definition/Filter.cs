

using System;
using System.Xml;
using System.Text.RegularExpressions;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using Majorsilence.Reporting.RdlEngine.Resources;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// Definition of the filter on a DataSet.  If boolean expression evaluates to false
	/// then row is not added to DataSet.
	///</summary>
	[Serializable]
	internal class Filter : ReportLink
	{
		Expression _FilterExpression;	//(Variant)
						//An expression that is evaluated for each
						//instance within the group or each row of the
						//data set or data region and compared (via the
						//Operator) to the FilterValues. Failed
						//comparisons result in the row/instance being
						//filtered out of the data set, data region or
						//grouping. See Filter Expression Restrictions
						//below.
		FilterOperatorEnum _FilterOperator; 
						//Notes: Top and Bottom operators include ties
						//in the resulting data. string comparisons are
						//locale-dependent. Null equals Null.
		FilterValues _FilterValues;	// The values to compare to the FilterExpression.
						//For Equal, Like, NotEqual, GreaterThan,
						//GreaterThanOrEqual, LessThan, LessThanOrEqual, TopN, BottomN,
						//TopPercent and BottomPercent, there must be
						//exactly one FilterValue
		
						//For TopN and BottomN, the FilterValue
						//expression must evaluate to an integer.
		
						//For TopPercent and BottomPercent, the
						//FilterValue expression must evaluate to an
						//integer or float.1
						
						//For Between, there must be exactly two FilterValue elements.
						
						//For In, the FilterValues are treated as a set (if
						//the FilterExpression value appears anywhere in
						//the set of FilterValues, the instance is not
						//filtered out.)
						
						//Like uses the same special characters as the
						//Visual Basic LIKE operator (e.g. �?� to
						//represent a single character and �*� to
						//represent any series of characers). See
						//http://msdn.microsoft.com/library/enus/vblr7/html/vaoprlike.asp.	
			bool _FilterOperatorSingleRow;	// false for Top/Bottom N and Percent; otherwise true
		internal Filter(ReportDefn r, ReportLink p, XmlNode xNode) : base(r, p)
		{
			_FilterExpression=null;
			_FilterOperator=FilterOperatorEnum.Unknown;
			_FilterValues=null;

			// Loop thru all the child nodes
			foreach(XmlNode xNodeLoop in xNode.ChildNodes)
			{
				if (xNodeLoop.NodeType != XmlNodeType.Element)
					continue;
				switch (xNodeLoop.Name)
				{
					case "FilterExpression":
						_FilterExpression = new Expression(r, this, xNodeLoop, ExpressionType.Variant);
						break;
					case "Operator":
						_FilterOperator = Rdl.FilterOperator.GetStyle(xNodeLoop.InnerText);
						if (_FilterOperator == FilterOperatorEnum.Unknown)
							OwnerReport.rl.LogError(8, "Unknown Filter operator '" + xNodeLoop.InnerText + "'.");
						break;
					case "FilterValues":
						_FilterValues = new FilterValues(r, this, xNodeLoop);
						break;
					default:
						// don't know this element - log it
						OwnerReport.rl.LogError(4, "Unknown Filter element '" + xNodeLoop.Name + "' ignored.");
						break;
				}
			}
			if (_FilterExpression == null)
				OwnerReport.rl.LogError(8, "Filter requires the FilterExpression element.");
			if (_FilterValues == null)
			{
				OwnerReport.rl.LogError(8, "Filter requires the FilterValues element.");
				return;		// some of the filter operator checks require values
			}
			_FilterOperatorSingleRow = true;
			switch (_FilterOperator)
			{
				case FilterOperatorEnum.Like:
				case FilterOperatorEnum.Equal:
				case FilterOperatorEnum.NotEqual:
				case FilterOperatorEnum.GreaterThan:
				case FilterOperatorEnum.GreaterThanOrEqual:
				case FilterOperatorEnum.LessThan:
				case FilterOperatorEnum.LessThanOrEqual:
					if (_FilterValues.Items.Count != 1)
						OwnerReport.rl.LogError(8, "Filter Operator requires exactly 1 FilterValue.");
					break;
				case FilterOperatorEnum.TopN:
				case FilterOperatorEnum.BottomN:
				case FilterOperatorEnum.TopPercent:
				case FilterOperatorEnum.BottomPercent:
					_FilterOperatorSingleRow = false;
					if (_FilterValues.Items.Count != 1)
						OwnerReport.rl.LogError(8, "Filter Operator requires exactly 1 FilterValue.");
					break;
				case FilterOperatorEnum.In:
					break;
				case FilterOperatorEnum.Between:
					if (_FilterValues.Items.Count != 2)
						OwnerReport.rl.LogError(8, "Filter Operator Between requires exactly 2 FilterValues.");
					break;
				default:		
					OwnerReport.rl.LogError(8, "Valid Filter operator must be specified.");
					break;
			}
		}

		// Handle parsing of function in final pass
		async override internal Task FinalPass()
		{
            await _FilterExpression.FinalPass().ConfigureAwait(false);
            await _FilterValues.FinalPass().ConfigureAwait(false);
			return;
		}

		// Apply the filters to a row to determine if row is valid
		internal async Task<bool> Apply(Report rpt, Row datarow)
		{
			object left = await _FilterExpression.Evaluate(rpt, datarow).ConfigureAwait(false);
			TypeCode tc = _FilterExpression.GetTypeCode();
			object right = await ((FilterValue)(_FilterValues.Items[0])).Expression.Evaluate(rpt, datarow).ConfigureAwait(false);
			switch (_FilterOperator)
			{
				case FilterOperatorEnum.Equal:
					return ApplyCompare(tc, left, right) == 0? true: false;
				case FilterOperatorEnum.Like:	// TODO - this is really regex (not like)
					if (left == null || right == null)
						return false;
					string s1 = Convert.ToString(left);
					string s2 = Convert.ToString(right);
					return Regex.IsMatch(s1, s2);
				case FilterOperatorEnum.NotEqual:
					return ApplyCompare(tc, left, right) == 0? false: true;
				case FilterOperatorEnum.GreaterThan:
					return ApplyCompare(tc, left, right) > 0? true: false;
				case FilterOperatorEnum.GreaterThanOrEqual:
					return ApplyCompare(tc, left, right) >= 0? true: false;
				case FilterOperatorEnum.LessThan:
					return ApplyCompare(tc, left, right) < 0? true: false;
				case FilterOperatorEnum.LessThanOrEqual:
					return ApplyCompare(tc, left, right) <= 0? true: false;
				case FilterOperatorEnum.TopN:
				case FilterOperatorEnum.BottomN:
				case FilterOperatorEnum.TopPercent:
				case FilterOperatorEnum.BottomPercent:
					return true;		// This is handled elsewhere
				case FilterOperatorEnum.In:
					foreach (FilterValue fv in _FilterValues.Items)
					{
						right = await fv.Expression.Evaluate(rpt, datarow).ConfigureAwait(false);
                        if (right is ArrayList)         // this can only happen with MultiValue parameters
                        {   // check each object in the array
                            foreach (object v in right as ArrayList)
                            {
                                if (ApplyCompare(tc, left, v) == 0)
                                    return true;
                            }
                        }
						else if (ApplyCompare(tc, left, right) == 0)
							return true;
					}
					return false;
				case FilterOperatorEnum.Between:
					if (ApplyCompare(tc, left, right) < 0)
						return false;
					right = await ((FilterValue)(_FilterValues.Items[1])).Expression.Evaluate(rpt, datarow).ConfigureAwait(false);
					return ApplyCompare(tc, left, right) <= 0? true: false;
				default:
					return true;
			}
		}

		internal async Task Apply(Report rpt, Rows data)
		{
			if (this._FilterOperatorSingleRow)
                await ApplySingleRowFilter(rpt, data).ConfigureAwait(false);
			else
                await ApplyTopBottomFilter(rpt, data).ConfigureAwait(false);
		}

		// The instances of a group this filter keeps (see Filters.ApplyToGroups).
		internal async Task<List<T>> ApplyToGroups<T>(Report rpt, List<T> instances, Func<T, Row> enter)
		{
			var kept = new List<T>(instances.Count);
			if (_FilterOperatorSingleRow)
			{
				foreach (T instance in instances)
				{
					if (await Apply(rpt, enter(instance)).ConfigureAwait(false))
						kept.Add(instance);
				}
				return kept;
			}

			int count = await TopBottomCount(rpt, enter(instances[0]), instances.Count).ConfigureAwait(false);
			if (count <= 0)
				return kept;
			if (count >= instances.Count)
				return instances;

			var values = new List<object>(instances.Count);
			foreach (T instance in instances)
				values.Add(await _FilterExpression.Evaluate(rpt, enter(instance)).ConfigureAwait(false));

			TypeCode tc = _FilterExpression.GetTypeCode();
			int direction = _FilterOperator == FilterOperatorEnum.TopN || _FilterOperator == FilterOperatorEnum.TopPercent ? -1 : 1;
			var ordered = new List<object>(values);
			ordered.Sort((a, b) => direction * ApplyCompare(tc, a, b));
			object last = ordered[count - 1];		// what ties with it is kept too
			for (int i = 0; i < instances.Count; i++)
			{
				if (direction * ApplyCompare(tc, values[i], last) <= 0)
					kept.Add(instances[i]);
			}
			return kept;
		}

		// How many of total a Top/Bottom filter asks for.
		private async Task<int> TopBottomCount(Report rpt, Row row, int total)
		{
			double val = await _FilterValues.Items[0].Expression.EvaluateDouble(rpt, row).ConfigureAwait(false);
			if (_FilterOperator == FilterOperatorEnum.TopPercent || _FilterOperator == FilterOperatorEnum.BottomPercent)
				return val >= 100 ? total : (int) (total * (val/100));
			if (val > 0 && (int) val != val)
				throw new Exception(string.Format(Strings.Filter_Error_TopNAndBottomNRequireInt, val));
			return (int) val;
		}

		private async Task ApplySingleRowFilter(Report rpt, Rows data)
		{
			List<Row> ar = data.Data;
			// handle a single row operator; by looping thru the rows and applying
			//   the filter
			int iRow = 0;
			while (iRow < ar.Count)
			{
				Row datarow = ar[iRow];
				if (await Apply(rpt, datarow).ConfigureAwait(false))
					iRow++;
				else
					ar.RemoveAt(iRow);
			}
			return;
		}

		private async Task ApplyTopBottomFilter(Report rpt, Rows data)
		{
			if (data.Data.Count <= 0)		// No data; nothing to do
				return;

			// Get the filter value and validate it 
			FilterValue fv = this._FilterValues.Items[0];
			double val = await fv.Expression.EvaluateDouble(rpt, data.Data[0]).ConfigureAwait(false);
			if (val <= 0)			// if less than equal 0; then request results in no data
			{
				data.Data.Clear();
				return;
			}

			// Calculate the row number of the affected item and do additional validation
			int ival;
			if (_FilterOperator == FilterOperatorEnum.TopN ||
				_FilterOperator == FilterOperatorEnum.BottomN)
			{
				ival = (int) val;
				if (ival != val)
					throw new Exception(string.Format(Strings.Filter_Error_TopNAndBottomNRequireInt, val));
				if (ival >= data.Data.Count)		// includes all the data?
					return;
				ival--;					// make zero based
			}
			else
			{
				if (val >= 100)			// greater than 100% means all the data
					return;
				ival = (int) (data.Data.Count * (val/100));
				if (ival <= 0)			// if less than equal 0; then request results in no data
				{
					data.Data.Clear();
					return;
				}
				if (ival >= data.Data.Count)	// make sure rounding hasn't forced us past 100%
					return;
				ival--;					// make zero based
			}

			// Sort the data by the FilterExpression
            List<RowsSortExpression> sl = new List<RowsSortExpression>();
			sl.Add(new RowsSortExpression(this._FilterExpression));
			data.SortBy = sl;					// update the sort by
			await data.SortAsync().ConfigureAwait(false);			// sort the data
			
			// reverse the order of the data for top so that data is in the beginning
			if (_FilterOperator == FilterOperatorEnum.TopN ||
				_FilterOperator == FilterOperatorEnum.TopPercent)
				data.Data.Reverse();

			List<Row> ar = data.Data;
			TypeCode tc = _FilterExpression.GetTypeCode();
			object o = await _FilterExpression.Evaluate(rpt, data.Data[ival]).ConfigureAwait(false);

			// adjust the ival based on duplicate values
			ival++;
			while (ival < ar.Count)
			{
				object n = await _FilterExpression.Evaluate(rpt, data.Data[ival]).ConfigureAwait(false);
				if (ApplyCompare(tc, o, n) != 0)
					break;
				ival++;
			}
			if (ival < ar.Count)	// if less than we need to remove the rest of the rows
			{
				ar.RemoveRange(ival, ar.Count - ival);
			}			
			return;
		}

		static internal int ApplyCompare(TypeCode tc, object left, object right)
		{
			//Because double.NaN = DBNull for numbers
			if(left == null || (left is double && double.IsNaN((double)left)))
			{
				return (right == null || (right is double && double.IsNaN((double)right))) ? 0: -1;
			}
			if (right == null || (right is double && double.IsNaN((double)right)))
				return 1;

			// The cases below give the right value the type of the left one, which would round 10.6 to 11 for an integer.
			if (left.GetType() != right.GetType() && IsNumber(left) && IsNumber(right))
				return CompareNumbers(left, right);

			try
			{
				switch (tc)
				{
					// A field without a TypeName is declared String, whatever its values are, so the types of these two
					// are looked at first: a cast that fails would throw for every row.
					case TypeCode.DateTime:
						if (left is DateTime && right is DateTime)
							return ((DateTime) left).CompareTo((DateTime) right);
						return ApplyCompare(left, right);
					case TypeCode.Int16:
						return ((short) left).CompareTo(Convert.ToInt16(right));
					case TypeCode.UInt16:
						return ((ushort) left).CompareTo(Convert.ToUInt16(right));
					case TypeCode.Int32:
						return ((int) left).CompareTo(Convert.ToInt32(right));
					case TypeCode.UInt32:
						return ((uint) left).CompareTo(Convert.ToUInt32(right));
					case TypeCode.Int64:
						return ((long) left).CompareTo(Convert.ToInt64(right));
					case TypeCode.UInt64:
						return ((ulong) left).CompareTo(Convert.ToUInt64(right));
					case TypeCode.String:
						if (left is string && right is bool)
							return ToBoolean(left).CompareTo((bool) right);
						if (left is string && right is string)
							return ((string) left).CompareTo((string) right);
						return ApplyCompare(left, right);
					case TypeCode.Decimal:
						return ((Decimal) left).CompareTo(Convert.ToDecimal(right, NumberFormatInfo.InvariantInfo));
					case TypeCode.Single:
						return ((float) left).CompareTo(Convert.ToSingle(right, NumberFormatInfo.InvariantInfo));
					case TypeCode.Double:
						return ((double) left).CompareTo(Convert.ToDouble(right, NumberFormatInfo.InvariantInfo));
					case TypeCode.Boolean:
						return ((bool) left).CompareTo(ToBoolean(right));
					case TypeCode.Char:
						return ((char) left).CompareTo(Convert.ToChar(right));
					case TypeCode.SByte:
						return ((sbyte) left).CompareTo(Convert.ToSByte(right));
					case TypeCode.Byte:
						return ((byte) left).CompareTo(Convert.ToByte(right));
					case TypeCode.Empty:
					case TypeCode.DBNull:
						if (right == null)
							return 0;
						else
							return -1;
					default:	// ok we do this based on the actual type of the arguments
						return ApplyCompare(left, right);
				}
			}
			catch
			{	// do based on actual type of arguments
				return ApplyCompare(left, right);
			}
		}

		static private bool IsNumber(object value)
		{
			return value is int or double or decimal or long or float or short or byte or uint or ulong or ushort or sbyte;
		}

		// Compares two numbers of different types, with the same result from both sides. Integers and Decimals keep all
		// their digits. A Double or Single holds most fractions only nearly, so the other number is rounded to its
		// type: a Decimal 0.1 equals the Double 0.1 and the Single 0.1.
		static private int CompareNumbers(object left, object right)
		{
			if (left is float leftSingle)
				return CompareSingle(leftSingle, right);
			if (right is float rightSingle)
				return -CompareSingle(rightSingle, left);
			if (left is double leftDouble)
				return CompareDouble(leftDouble, right);
			if (right is double rightDouble)
				return -CompareDouble(rightDouble, left);
			return Convert.ToDecimal(left).CompareTo(Convert.ToDecimal(right));
		}

		static private int CompareSingle(float number, object other)
		{
			// Rounding the other number to a Single that is always whole could lose digits.
			if (Math.Abs(number) < SingleWholeFrom)
				return number.CompareTo(Convert.ToSingle(other));
			return other is double otherDouble ? ((double) number).CompareTo(otherDouble) : CompareDouble(number, other, SingleWholeFrom);
		}

		private const float SingleWholeFrom = 16777216f;			// 2^24: from here a Single is always whole
		private const double DoubleWholeFrom = 9007199254740992d;	// 2^53: and a Double from here

		// other is an integer or a Decimal. From wholeFrom the number is whole, and compared without rounding the other.
		static private int CompareDouble(double number, object other, double wholeFrom = DoubleWholeFrom)
		{
			const double beyondDecimal = 79228162514264337593543950336d;	// 2^96

			double size = Math.Abs(number);
			if (size >= beyondDecimal)
				return Math.Sign(number);
			if (!(size >= wholeFrom))
				return number.CompareTo(Convert.ToDouble(other));

			return WholeDecimal(number).CompareTo(Convert.ToDecimal(other));
		}

		// Converting a Double to a Decimal keeps 15 digits only, so a whole one below 2^96 is done in two parts.
		static private decimal WholeDecimal(double number)
		{
			const double highPart = 4294967296d;					// 2^32

			double size = Math.Abs(number);
			ulong high = (ulong) (size / highPart);
			decimal whole = high * (decimal) highPart + (decimal) (size - high * highPart);
			return number < 0 ? -whole : whole;
		}

		/// <summary>
		/// Compares two values of a group expression. Numbers of different types are the same group where they have the
		/// same digits: a Decimal, a Double and a Single 0.3 are, a Double 0.1 + 0.2 (0.30000000000000004) is not.
		/// ApplyCompare has that Double equal to the Single 0.3 but not to the Double 0.3, so which rows were together
		/// would depend on their order.
		/// </summary>
		static internal int CompareGroupValues(TypeCode tc, object left, object right)
		{
			if (left != null && right != null && left.GetType() != right.GetType() && IsNumber(left) && IsNumber(right))
				return ApplyCompare(TypeCode.Object, GroupNumber(left), GroupNumber(right));
			return ApplyCompare(tc, left, right);
		}

		/// <summary>
		/// A number as a Decimal of the digits it prints with, which is the same for a number of any type; a Double
		/// that a Decimal does not hold stays one.
		/// </summary>
		static internal object GroupNumber(object number)
		{
			const double beyondDecimal = 79228162514264337593543950336d;	// 2^96

			string digits;
			double value;
			switch (number)
			{
				case float f:
					value = f;
					digits = Math.Abs(f) < SingleWholeFrom ? f.ToString("R", NumberFormatInfo.InvariantInfo) : null;
					break;
				case double d:
					value = d;
					digits = Math.Abs(d) < DoubleWholeFrom ? d.ToString("R", NumberFormatInfo.InvariantInfo) : null;
					break;
				default:
					return Convert.ToDecimal(number);
			}
			if (digits == null)
				return Math.Abs(value) < beyondDecimal ? WholeDecimal(value) : value;

			// A Decimal has 28 decimals at most: the digits of a very small number would be cut off
			double shortest = double.Parse(digits, NumberFormatInfo.InvariantInfo);
			return decimal.TryParse(digits, NumberStyles.Float, NumberFormatInfo.InvariantInfo, out decimal exact)
				&& double.Parse(exact.ToString(NumberFormatInfo.InvariantInfo), NumberFormatInfo.InvariantInfo) == shortest
				? exact : shortest;
		}

		static internal bool AreNumbers(object[] values)
		{
			return Array.TrueForAll(values, v => v == null || IsNumber(v));
		}

		static internal int ApplyCompare(object left, object right) 
		{
			if (left is string)
			{
				if (right is bool)
					return ToBoolean(left).CompareTo((bool) right);
				if (right is Guid or TimeSpan or DateTimeOffset)
					return -CompareOwnOrder(right, left);
				return ((string) left).CompareTo(Convert.ToString(right));
			}
			if (right is string text && FunctionPlusUntyped.IsNumber(left))
				return CompareWithText(left, text);
			if (left is decimal)
				return ((Decimal) left).CompareTo(Convert.ToDecimal(right, NumberFormatInfo.InvariantInfo));
			if (left is Single)
				return ((float) left).CompareTo(Convert.ToSingle(right, NumberFormatInfo.InvariantInfo));
			if (left is double)
				return ((double) left).CompareTo(Convert.ToDouble(right, NumberFormatInfo.InvariantInfo));
				if (left is DateTime)
				{
					if (right is TimeSpan or DateTimeOffset)
						return -CompareOwnOrder(right, left);
					return ((DateTime) left).CompareTo(Convert.ToDateTime(right));
				}
				if (left is short or ushort or int or uint or long or ulong or sbyte or byte)
				{
					if (right is decimal rightDecimal)
						return Convert.ToDecimal(left, NumberFormatInfo.InvariantInfo).CompareTo(rightDecimal);
					if (right is double rightDouble)
						return Convert.ToDouble(left, NumberFormatInfo.InvariantInfo).CompareTo(rightDouble);
					if (right is float rightFloat)
						return Convert.ToDouble(left, NumberFormatInfo.InvariantInfo).CompareTo(rightFloat);
				}
				if (left is short)
				return ((short) left).CompareTo(Convert.ToInt16(right));
			if (left is ushort)
				return ((ushort) left).CompareTo(Convert.ToUInt16(right));
			if (left is int)
				return ((int) left).CompareTo(Convert.ToInt32(right));
			if (left is uint)
				return ((uint) left).CompareTo(Convert.ToUInt32(right));
			if (left is long)
				return ((long) left).CompareTo(Convert.ToInt64(right));
			if (left is ulong)
				return ((ulong) left).CompareTo(Convert.ToUInt64(right));
			if (left is bool)
				return ((bool) left).CompareTo(ToBoolean(right));
			if (left is char)
				return ((char) left).CompareTo(Convert.ToChar(right));
			if (left is sbyte)
				return ((sbyte) left).CompareTo(Convert.ToSByte(right));
			if (left is byte)
				return ((byte) left).CompareTo(Convert.ToByte(right));
			if (left is DBNull)
			{
				if (right == null)
					return 0;
				else
					return -1;
			}
			return CompareOwnOrder(left, right);
		}

		// Compares a number with a text: by value where the text is a number, else as texts, as from the other side.
		// So a number is not equal to "", and does not fail.
		static private int CompareWithText(object number, string text)
		{
			NumberFormatInfo invariant = NumberFormatInfo.InvariantInfo;
			const NumberStyles floating = NumberStyles.Float | NumberStyles.AllowThousands;

			if (number is float single)
			{
				if (float.TryParse(text, floating, invariant, out float other))
					return single.CompareTo(other);
			}
			else if (number is not double && decimal.TryParse(text, NumberStyles.Number, invariant, out decimal exact))
				return Convert.ToDecimal(number).CompareTo(exact);
			else if (double.TryParse(text, floating, invariant, out double other))
				return Convert.ToDouble(number).CompareTo(other);
			return -text.CompareTo(Convert.ToString(number));
		}

		// Compares a value of a type that has no TypeCode, such as the TimeSpan, Guid and DateTimeOffset of SQL
		// Server's time, uniqueidentifier and datetimeoffset columns: with one of its own type by their order, and
		// with the text or date a parameter holds by what that says. Values with nothing in common compare as text.
		static private int CompareOwnOrder(object left, object right)
		{
			if (left is IComparable own && left.GetType() == right.GetType())
				return own.CompareTo(right);

			switch (left)
			{
				case Guid id when Guid.TryParse(right as string, out Guid otherId):	// with or without braces, in any case
					return id.CompareTo(otherId);
				case TimeSpan time when right is DateTime at:
					return time.CompareTo(at.TimeOfDay);
				case TimeSpan time when TimeSpan.TryParse(right as string, out TimeSpan otherTime):
					return time.CompareTo(otherTime);
				case DateTimeOffset moment when right is DateTime at:
					return CompareMoment(moment, at);
				case DateTimeOffset moment when DateTime.TryParse(right as string, CultureInfo.CurrentCulture, DateTimeStyles.RoundtripKind, out DateTime at):
					return CompareMoment(moment, at);
			}
			return string.Compare(Convert.ToString(left), Convert.ToString(right));
		}

		// A date that names no time zone is compared with the date and time the moment prints with, so that the
		// result does not depend on the time zone of the machine. One in UTC or local time is a moment itself.
		static private int CompareMoment(DateTimeOffset moment, DateTime date)
		{
			return date.Kind == DateTimeKind.Unspecified
				? moment.DateTime.CompareTo(date)
				: moment.UtcDateTime.CompareTo(date.ToUniversalTime());
		}

		static bool ToBoolean(object value)
		{
			if (value is string s)
			{
				s = s.Trim();
				double number;
				if (double.TryParse(s, NumberStyles.Any, NumberFormatInfo.InvariantInfo, out number))
					return number != 0;
				if (bool.TryParse(s, out bool parsed))
					return parsed;
				return false;
			}
			return Convert.ToBoolean(value);
		}

		internal Expression FilterExpression
		{
			get { return  _FilterExpression; }
			set {  _FilterExpression = value; }
		}

		internal FilterOperatorEnum FilterOperator
		{
			get { return  _FilterOperator; }
			set {  _FilterOperator = value; }
		}

		internal FilterValues FilterValues
		{
			get { return  _FilterValues; }
			set {  _FilterValues = value; }
		}

		internal bool FilterOperatorSingleRow
		{
			get { return  _FilterOperatorSingleRow; }
		}
	}
}
