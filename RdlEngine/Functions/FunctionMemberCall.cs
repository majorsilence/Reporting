using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
    /// <summary>
    /// A member call, property or index on a value expression, bound at run time to the
    /// value's own type: the String, DateTime and array members SSRS expressions use (ENG-09).
    /// </summary>
    [Serializable]
    internal class FunctionMemberCall : IExpr
    {
        private readonly IExpr _Target;
        private readonly string _Member;      // null for an index call: target(args)
        private readonly IExpr[] _Args;       // null for a property: target.Member

        public FunctionMemberCall(IExpr target, string member, IExpr[] args)
        {
            _Target = target;
            _Member = member;
            _Args = args;
        }

        public TypeCode GetTypeCode()
        {
            if (_Member == null)
                return _Target.GetTypeCode() == TypeCode.String ? TypeCode.String : TypeCode.Object;
            switch (_Member.ToLowerInvariant())
            {
                case "length":
                case "count":
                case "indexof":
                case "lastindexof":
                case "binarysearch":
                case "getupperbound":
                case "getlowerbound":
                case "year":
                case "month":
                case "day":
                case "hour":
                case "minute":
                case "second":
                case "millisecond":
                case "dayofyear":
                case "dayofweek":
                    return TypeCode.Int32;
                case "ticks":
                    return TypeCode.Int64;
                case "contains":
                case "startswith":
                case "endswith":
                case "equals":
                    return TypeCode.Boolean;
                case "tolower":
                case "tolowerinvariant":
                case "toupper":
                case "toupperinvariant":
                case "trim":
                case "trimstart":
                case "trimend":
                case "tostring":
                case "substring":
                case "replace":
                case "remove":
                case "insert":
                case "padleft":
                case "padright":
                case "toshortdatestring":
                case "tolongdatestring":
                case "toshorttimestring":
                case "tolongtimestring":
                    return TypeCode.String;
                case "adddays":
                case "addhours":
                case "addminutes":
                case "addseconds":
                case "addmilliseconds":
                case "addmonths":
                case "addyears":
                case "date":
                    return TypeCode.DateTime;
                default:
                    return TypeCode.Object;
            }
        }

        public Task<bool> IsConstant()
        {
            return Task.FromResult(false);
        }

        public Task<IExpr> ConstantOptimization()
        {
            return Task.FromResult((IExpr)this);
        }

        public async Task<object> Evaluate(Report rpt, Row row)
        {
            object target = await _Target.Evaluate(rpt, row).ConfigureAwait(false);
            object[] args = null;
            if (_Args != null)
            {
                args = new object[_Args.Length];
                for (int i = 0; i < _Args.Length; i++)
                    args[i] = await _Args[i].Evaluate(rpt, row).ConfigureAwait(false);
            }
            return Invoke(target, _Member, _Args != null, args);
        }

        private static object Invoke(object target, string member, bool hasArgs, object[] args)
        {
            if (member == null)
                return Index(target, args);
            string m = member.ToLowerInvariant();
			if (target == null || target is DBNull)
			{
				if (m == "tostring")
					return string.Empty;
				throw new InvalidOperationException($"Cannot call member '{member}' on Nothing.");
			}
            if (target is string s)
                return InvokeString(s, m, hasArgs, args);
            if (target is char ch)
                return InvokeString(ch.ToString(), m, hasArgs, args);
            if (target is DateTime dt)
                return InvokeDate(dt, m, hasArgs, args);
            if (target is Array arr)
                return InvokeArray(arr, m, hasArgs, args);
            if (target is IList list)
            {
                if (m == "count")
                    return list.Count;
                if (m == "tostring")
                    return Convert.ToString(target, CultureInfo.CurrentCulture);
                if (m == "equals" && hasArgs && args.Length == 1)
                    return object.Equals(target, args[0]);
                if (m == "contains" && hasArgs && args.Length == 1)
                    return list.Contains(args[0]);
                if (m == "indexof" && hasArgs && args.Length == 1)
                    return list.IndexOf(args[0]);
                if (hasArgs && args.Length == 1 && list is ArrayList arrayList)
                {
                    if (m == "binarysearch")
                        return arrayList.BinarySearch(args[0]);
                    if (m == "lastindexof")
                        return arrayList.LastIndexOf(args[0]);
                }
            }
            if (m == "tostring")
            {
                if (hasArgs && args.Length > 0 && target is IFormattable formattable)
                    return formattable.ToString(AsString(args[0]), CultureInfo.CurrentCulture);
                return Convert.ToString(target, CultureInfo.CurrentCulture);
            }
            if (m == "equals" && hasArgs && args.Length == 1)
                return object.Equals(target, args[0]);
            throw new Exception(string.Format("Member '{0}' is not supported on {1}.", member, target.GetType().Name));
        }

        private static object Index(object target, object[] args)
        {
            if (target == null || target is DBNull)
                return null;
            if (args == null || args.Length != 1)
                throw new Exception("An index expects one argument.");
            int i = Convert.ToInt32(args[0], CultureInfo.CurrentCulture);
            if (target is string s)
                return i >= 0 && i < s.Length ? s[i].ToString() : null;
            if (target is Array arr)
                return i >= 0 && i < arr.Length ? arr.GetValue(i) : null;
            if (target is IList list)
                return i >= 0 && i < list.Count ? list[i] : null;
            throw new Exception(string.Format("Cannot index a value of type {0}.", target.GetType().Name));
        }

        private static object InvokeString(string s, string m, bool hasArgs, object[] args)
        {
            switch (m)
            {
                case "length":
                    return s.Length;
                case "tolower":
                case "tolowerinvariant":
                    return s.ToLowerInvariant();
                case "toupper":
                case "toupperinvariant":
                    return s.ToUpperInvariant();
                case "trim":
                case "trimstart":
                case "trimend":
                    if (hasArgs && args.Length > 0)
                    {
                        char[] chars = AsString(args[0]).ToCharArray();
                        if (m == "trim") return s.Trim(chars);
                        if (m == "trimstart") return s.TrimStart(chars);
                        return s.TrimEnd(chars);
                    }
                    if (m == "trim") return s.Trim();
                    if (m == "trimstart") return s.TrimStart();
                    return s.TrimEnd();
                case "contains":
                    return hasArgs && args.Length == 1 && s.Contains(AsString(args[0]));
                case "startswith":
                    return hasArgs && args.Length == 1 && s.StartsWith(AsString(args[0]), StringComparison.Ordinal);
                case "endswith":
                    return hasArgs && args.Length == 1 && s.EndsWith(AsString(args[0]), StringComparison.Ordinal);
                case "split":
                    {
                        if (!hasArgs || args.Length == 0)
                            return s.Split((char[])null, StringSplitOptions.None);
                        string sep = AsString(args[0]);
                        if (sep.Length == 0)
                            return s.ToCharArray();
                        return s.Split(new[] { sep }, StringSplitOptions.None);
                    }
                case "substring":
                    if (hasArgs && args.Length >= 2)
                        return s.Substring(Convert.ToInt32(args[0], CultureInfo.CurrentCulture),
                            Convert.ToInt32(args[1], CultureInfo.CurrentCulture));
                    if (hasArgs && args.Length == 1)
                        return s.Substring(Convert.ToInt32(args[0], CultureInfo.CurrentCulture));
                    return s;
                case "replace":
                    if (hasArgs && args.Length >= 2)
                        return s.Replace(AsString(args[0]), AsString(args[1]));
                    return s;
                case "remove":
                    if (hasArgs && args.Length >= 2)
                        return s.Remove(Convert.ToInt32(args[0], CultureInfo.CurrentCulture),
                            Convert.ToInt32(args[1], CultureInfo.CurrentCulture));
                    if (hasArgs && args.Length == 1)
                        return s.Remove(Convert.ToInt32(args[0], CultureInfo.CurrentCulture));
                    return s;
                case "insert":
                    return hasArgs && args.Length >= 2
                        ? s.Insert(Convert.ToInt32(args[0], CultureInfo.CurrentCulture), AsString(args[1]))
                        : s;
                case "padleft":
                    return hasArgs && args.Length >= 2
                        ? s.PadLeft(Convert.ToInt32(args[0], CultureInfo.CurrentCulture), AsString(args[1])[0])
                        : hasArgs && args.Length == 1
                            ? s.PadLeft(Convert.ToInt32(args[0], CultureInfo.CurrentCulture))
                            : s;
                case "padright":
                    return hasArgs && args.Length >= 2
                        ? s.PadRight(Convert.ToInt32(args[0], CultureInfo.CurrentCulture), AsString(args[1])[0])
                        : hasArgs && args.Length == 1
                            ? s.PadRight(Convert.ToInt32(args[0], CultureInfo.CurrentCulture))
                            : s;
                case "indexof":
                    if (hasArgs && args.Length >= 2)
                        return s.IndexOf(AsString(args[0]), Convert.ToInt32(args[1], CultureInfo.CurrentCulture), StringComparison.Ordinal);
                    return hasArgs && args.Length == 1 ? s.IndexOf(AsString(args[0]), StringComparison.Ordinal) : -1;
                case "lastindexof":
                    if (hasArgs && args.Length >= 2)
                        return s.LastIndexOf(AsString(args[0]), Convert.ToInt32(args[1], CultureInfo.CurrentCulture), StringComparison.Ordinal);
                    return hasArgs && args.Length == 1 ? s.LastIndexOf(AsString(args[0]), StringComparison.Ordinal) : -1;
                case "tochararray":
                    return s.ToCharArray();
                case "equals":
                    return hasArgs && args.Length >= 1 && s.Equals(AsString(args[0]), StringComparison.Ordinal);
                case "tostring":
                    return s;
                default:
                    throw new Exception(string.Format("Member '{0}' is not supported on String.", m));
            }
        }

        private static object InvokeDate(DateTime dt, string m, bool hasArgs, object[] args)
        {
            switch (m)
            {
                case "year": return dt.Year;
                case "month": return dt.Month;
                case "day": return dt.Day;
                case "hour": return dt.Hour;
                case "minute": return dt.Minute;
                case "second": return dt.Second;
                case "millisecond": return dt.Millisecond;
                case "dayofyear": return dt.DayOfYear;
                case "dayofweek": return dt.DayOfWeek;
                case "date": return dt.Date;
                case "timeofday": return dt.TimeOfDay;
                case "ticks": return dt.Ticks;
                case "kind": return dt.Kind;
                case "adddays": return dt.AddDays(Convert.ToDouble(hasArgs && args.Length > 0 ? args[0] : 0, CultureInfo.CurrentCulture));
                case "addhours": return dt.AddHours(Convert.ToDouble(hasArgs && args.Length > 0 ? args[0] : 0, CultureInfo.CurrentCulture));
                case "addminutes": return dt.AddMinutes(Convert.ToDouble(hasArgs && args.Length > 0 ? args[0] : 0, CultureInfo.CurrentCulture));
                case "addseconds": return dt.AddSeconds(Convert.ToDouble(hasArgs && args.Length > 0 ? args[0] : 0, CultureInfo.CurrentCulture));
                case "addmilliseconds": return dt.AddMilliseconds(Convert.ToDouble(hasArgs && args.Length > 0 ? args[0] : 0, CultureInfo.CurrentCulture));
                case "addmonths": return dt.AddMonths(Convert.ToInt32(hasArgs && args.Length > 0 ? args[0] : 0, CultureInfo.CurrentCulture));
                case "addyears": return dt.AddYears(Convert.ToInt32(hasArgs && args.Length > 0 ? args[0] : 0, CultureInfo.CurrentCulture));
                case "toshortdatestring": return dt.ToShortDateString();
                case "tolongdatestring": return dt.ToLongDateString();
                case "toshorttimestring": return dt.ToShortTimeString();
                case "tolongtimestring": return dt.ToLongTimeString();
                case "tostring":
                    if (hasArgs && args.Length >= 1)
                        return dt.ToString(AsString(args[0]), CultureInfo.CurrentCulture);
                    return Convert.ToString(dt, CultureInfo.CurrentCulture);
                case "equals":
                    return hasArgs && args.Length >= 1 && dt.Equals(args[0]);
                case "compareto":
                    return hasArgs && args.Length >= 1 && args[0] is DateTime other ? dt.CompareTo(other) : 0;
                default:
                    throw new Exception(string.Format("Member '{0}' is not supported on DateTime.", m));
            }
        }

        private static object InvokeArray(Array arr, string m, bool hasArgs, object[] args)
        {
            switch (m)
            {
                case "length": return arr.Length;
                case "count": return arr.Length;
                case "getupperbound": return arr.GetUpperBound(hasArgs && args.Length > 0 ? Convert.ToInt32(args[0], CultureInfo.CurrentCulture) : 0);
                case "getlowerbound": return arr.GetLowerBound(hasArgs && args.Length > 0 ? Convert.ToInt32(args[0], CultureInfo.CurrentCulture) : 0);
                case "tostring": return Convert.ToString(arr, CultureInfo.CurrentCulture);
                case "equals": return hasArgs && args.Length >= 1 && object.Equals(arr, args[0]);
                case "contains":
                    if (hasArgs && args.Length >= 1)
                        foreach (object item in arr)
                            if (object.Equals(item, args[0]))
                                return true;
                    return false;
                case "indexof":
                    if (hasArgs && args.Length >= 1)
                        for (int i = 0; i < arr.Length; i++)
                            if (object.Equals(arr.GetValue(i), args[0]))
                                return i;
                    return -1;
                default:
                    throw new Exception(string.Format("Member '{0}' is not supported on an array.", m));
            }
        }

        private static string AsString(object value)
        {
            return value == null || value is DBNull ? string.Empty : Convert.ToString(value, CultureInfo.CurrentCulture);
        }

        public async Task<string> EvaluateString(Report rpt, Row row)
        {
            return Convert.ToString(await Evaluate(rpt, row).ConfigureAwait(false), CultureInfo.CurrentCulture);
        }

        public async Task<double> EvaluateDouble(Report rpt, Row row)
        {
            return Convert.ToDouble(await Evaluate(rpt, row).ConfigureAwait(false), CultureInfo.CurrentCulture);
        }

        public async Task<decimal> EvaluateDecimal(Report rpt, Row row)
        {
            return Convert.ToDecimal(await Evaluate(rpt, row).ConfigureAwait(false), CultureInfo.CurrentCulture);
        }

        public async Task<int> EvaluateInt32(Report rpt, Row row)
        {
            return Convert.ToInt32(await Evaluate(rpt, row).ConfigureAwait(false), CultureInfo.CurrentCulture);
        }

        public async Task<DateTime> EvaluateDateTime(Report rpt, Row row)
        {
            return Convert.ToDateTime(await Evaluate(rpt, row).ConfigureAwait(false), CultureInfo.CurrentCulture);
        }

        public async Task<bool> EvaluateBoolean(Report rpt, Row row)
        {
            return Convert.ToBoolean(await Evaluate(rpt, row).ConfigureAwait(false), CultureInfo.CurrentCulture);
        }
    }
}
