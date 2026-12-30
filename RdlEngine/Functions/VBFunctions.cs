
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text;


using Majorsilence.Reporting.Rdl;


namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// The VBFunctions class holds a number of static functions for support VB functions.
	/// </summary>
	sealed public class VBFunctions
	{
		/// <summary>
		/// Converts an expression to Decimal (VB.NET's CDec).
		/// </summary>
		/// <param name="value"></param>
		/// <returns></returns>
		static public decimal CDec(object value)
		{
			return Convert.ToDecimal(value);
		}

		/// <summary>
		/// Builds a "#RRGGBB" color string from RGB components (Crystal's Color(r,g,b)
		/// conditional-formatting function). Returned as a string, the same convention
		/// this codebase's own Crystal-color-constant mapping already uses (crRed ->
		/// "Red", etc.), rather than a System.Drawing/Majorsilence.Forms.Drawing Color value —
		/// BackColor/ForeColor style expressions are evaluated as strings.
		/// </summary>
		/// <param name="r"></param>
		/// <param name="g"></param>
		/// <param name="b"></param>
		/// <returns></returns>
		static public string Color(object r, object g, object b)
		{
			return $"#{Convert.ToInt32(r):X2}{Convert.ToInt32(g):X2}{Convert.ToInt32(b):X2}";
		}

		/// <summary>
		/// Obtains the year
		/// </summary>
		/// <param name="dt"></param>
		/// <returns>int year</returns>
		static public int Year(DateTime dt)
		{
			return dt.Year;
		}
		/// <summary>
		/// Returns the integer day of week: 1=Sunday, 2=Monday, ..., 7=Saturday
		/// </summary>
		/// <param name="dt"></param>
		/// <returns></returns>
		static public int Weekday(DateTime dt)
		{
			int dow;
			switch (dt.DayOfWeek)
			{
				case DayOfWeek.Sunday:
					dow=1;
					break;
				case DayOfWeek.Monday:
					dow=2;
					break;
				case DayOfWeek.Tuesday:
					dow=3;
					break;
				case DayOfWeek.Wednesday:
					dow=4;
					break;
				case DayOfWeek.Thursday:
					dow=5;
					break;
				case DayOfWeek.Friday:
					dow=6;
					break;
				case DayOfWeek.Saturday:
					dow=7;
					break;
				default:			// should never happen
					dow=1;
					break;
			}
			return dow;
		}

        // Object-typed overload -- same reason as every other one in this file: the
        // expression parser binds by the argument's *statically inferred* type, and a
        // field reference commonly arrives as Object rather than a crisp DateTime.
        static public int Weekday(object dt) => Weekday(ToDate(dt));

        /// <summary>
        /// VB's Weekday(date, firstDayOfWeek): the day's number counting firstDayOfWeek as 1
        /// (FirstDayOfWeek.Sunday = 1 ... Saturday = 7; FirstDayOfWeek.System = 0, the culture's).
        /// </summary>
        static public int Weekday(DateTime dt, int firstDayOfWeek)
        {
            int first = firstDayOfWeek == 0
                ? (int)System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek + 1
                : firstDayOfWeek;
            return (Weekday(dt) - first + 7) % 7 + 1;
        }

        static public int Weekday(object dt, object firstDayOfWeek) => Weekday(ToDate(dt), Convert.ToInt32(firstDayOfWeek));

        // Members of a DateTime that reports call on Now and Today -- Today.AddDays(-7),
        // DateTime.Now.Year -- which the parser turns into these calls on the value.
        static public DateTime DateAddDays(object dt, object n) => ToDate(dt).AddDays(Convert.ToDouble(n));
        static public DateTime DateAddHours(object dt, object n) => ToDate(dt).AddHours(Convert.ToDouble(n));
        static public DateTime DateAddMinutes(object dt, object n) => ToDate(dt).AddMinutes(Convert.ToDouble(n));
        static public DateTime DateAddSeconds(object dt, object n) => ToDate(dt).AddSeconds(Convert.ToDouble(n));
        static public DateTime DateAddMonths(object dt, object n) => ToDate(dt).AddMonths(Convert.ToInt32(n));
        static public DateTime DateAddYears(object dt, object n) => ToDate(dt).AddYears(Convert.ToInt32(n));
        static public string DateToString(object dt) => ToDate(dt).ToString();
        static public string DateToString(object dt, object format) => ToDate(dt).ToString(Convert.ToString(format));
        static public DateTime DateDate(object dt) => ToDate(dt).Date;
        static public int DateDayOfYear(object dt) => ToDate(dt).DayOfYear;
        static public int DateDayOfWeek(object dt) => (int)ToDate(dt).DayOfWeek;
        // The time between two dates, or the date a TimeSpan before one.
        static public object DateSubtract(object dt, object other)
            => other is TimeSpan span ? (object)ToDate(dt).Subtract(span) : ToDate(dt).Subtract(ToDate(other));

        // TimeSpan.FromDays ... FromMilliseconds, to the nearest millisecond, as they are documented.
        static public TimeSpan TimeSpanFromDays(object n) => ToTimeSpan(n, 24 * 60 * 60 * 1000);
        static public TimeSpan TimeSpanFromHours(object n) => ToTimeSpan(n, 60 * 60 * 1000);
        static public TimeSpan TimeSpanFromMinutes(object n) => ToTimeSpan(n, 60 * 1000);
        static public TimeSpan TimeSpanFromSeconds(object n) => ToTimeSpan(n, 1000);
        static public TimeSpan TimeSpanFromMilliseconds(object n) => ToTimeSpan(n, 1);

        // VB reads an empty value as the number 0; an empty number may also reach here as NaN.
        static private TimeSpan ToTimeSpan(object n, double milliseconds)
        {
            double value = n == null || n == DBNull.Value ? 0 : Convert.ToDouble(n);
            return double.IsNaN(value) ? TimeSpan.Zero
                : TimeSpan.FromMilliseconds(Math.Round(value * milliseconds, MidpointRounding.AwayFromZero));
        }

        // The properties of a TimeSpan: Now.Subtract(Globals!ExecutionTime).Hours.
        static public int TimeSpanDays(object span) => ((TimeSpan)span).Days;
        static public int TimeSpanHours(object span) => ((TimeSpan)span).Hours;
        static public int TimeSpanMinutes(object span) => ((TimeSpan)span).Minutes;
        static public int TimeSpanSeconds(object span) => ((TimeSpan)span).Seconds;
        static public int TimeSpanMilliseconds(object span) => ((TimeSpan)span).Milliseconds;
        static public long TimeSpanTicks(object span) => ((TimeSpan)span).Ticks;
        static public double TimeSpanTotalDays(object span) => ((TimeSpan)span).TotalDays;
        static public double TimeSpanTotalHours(object span) => ((TimeSpan)span).TotalHours;
        static public double TimeSpanTotalMinutes(object span) => ((TimeSpan)span).TotalMinutes;
        static public double TimeSpanTotalSeconds(object span) => ((TimeSpan)span).TotalSeconds;
        static public double TimeSpanTotalMilliseconds(object span) => ((TimeSpan)span).TotalMilliseconds;

        // Methods of a String that reports call in conditions -- Join(Parameters!P.Value, ", ").Contains("x")
        // -- which the parser turns into these calls. An empty text or value is an error, as it is in .NET.
        static public bool TextContains(object text, object value) => ((string)text).Contains(ToText(value));
        static public bool TextStartsWith(object text, object value) => ((string)text).StartsWith(ToText(value), StringComparison.CurrentCulture);
        static public bool TextEndsWith(object text, object value) => ((string)text).EndsWith(ToText(value), StringComparison.CurrentCulture);
        static private string ToText(object value) => value == null ? null : Convert.ToString(value);

		/// <summary>
		/// Returns the integer day of week: 1=Monday, 2=Tuesday, ..., 7=Sunday
		/// </summary>
		/// <param name="dt">DateTime</param>
		public static int WeekdayNonAmerican(DateTime dt)
		{
			var res = (int)dt.DayOfWeek;
			return res == 0 ? 7 : res;
		}
		
		/// <summary>
		/// Returns the integer day of week: 1=Monday, 2=Tuesday, ..., 7=Sunday
		/// </summary>
		/// <param name="dateString">String representation of a date and time</param>
		public static int WeekdayNonAmerican(string dateString)
		{
			if(DateTime.TryParse(dateString, out var dt)) {
				return WeekdayNonAmerican(dt);
			}
			throw new FormatException("parameter does not contain a valid string representation of a date and time");
		}

		/// <summary>
		/// Returns the name of the day of week
		/// </summary>
		/// <param name="d"></param>
		/// <returns></returns>
		static public string WeekdayName(int d)
		{
			return WeekdayName(d, false);
		}

		/// <summary>
		/// Returns the name of the day of week
		/// </summary>
		/// <param name="d"></param>
		/// <param name="bAbbreviation">true for abbreviated name</param>
		/// <returns></returns>
		static public string WeekdayName(int d, bool bAbbreviation)
		{
			DateTime dt = new DateTime(2005, 5, d);		// May 1, 2005 is a Sunday
			string wdn = bAbbreviation? string.Format("{0:ddd}", dt):string.Format("{0:dddd}", dt);
			return wdn;
		}
		/// <summary>
		/// Returns a Date value for a specified year, month, and day (VB.NET's DateSerial).
		/// </summary>
		/// <param name="year"></param>
		/// <param name="month"></param>
		/// <param name="day"></param>
		/// <returns></returns>
		static public DateTime DateSerial(object year, object month, object day)
		{
			return new DateTime(Convert.ToInt32(year), Convert.ToInt32(month), Convert.ToInt32(day));
		}

		/// <summary>
		/// Get the day of the month.
		/// </summary>
		/// <param name="dt"></param>
		/// <returns></returns>
		static public int Day(DateTime dt)
		{
			return dt.Day;
		}
		
		/// <summary>
		/// Gets the integer month
		/// </summary>
		/// <param name="dt"></param>
		/// <returns></returns>
		static public int Month(DateTime dt)
		{
            return dt.Month;
		}
		
		/// <summary>
		/// Get the month name
		/// </summary>
		/// <param name="m"></param>
		/// <returns></returns>
		static public string MonthName(object m)
		{
			return MonthName(m, false);
		}

		/// <summary>
		/// Gets the month name; optionally abbreviated
		/// </summary>
		/// <param name="m"></param>
		/// <param name="bAbbreviation"></param>
		/// <returns></returns>
		static public string MonthName(object m, bool bAbbreviation)
		{
            var monthNumber = CInt(m);

            DateTime dt = new DateTime(2005, monthNumber, 1);

			return bAbbreviation? string.Format("{0:MMM}", dt):string.Format("{0:MMMM}", dt);
		}

		/// <summary>
		/// Gets the hour
		/// </summary>
		/// <param name="dt"></param>
		/// <returns></returns>
		static public int Hour(DateTime dt)
		{
			return dt.Hour;
		}
		/// <summary>
		/// Get the minute
		/// </summary>
		/// <param name="dt"></param>
		/// <returns></returns>
		static public int Minute(DateTime dt)
		{
			return dt.Minute;
		}

		/// <summary>
		/// Get the second
		/// </summary>
		/// <param name="dt"></param>
		/// <returns></returns>
		static public int Second(DateTime dt)
		{
			return dt.Second;
		}

		/// <summary>
		/// Gets the current local date on this computer
		/// </summary>
		/// <returns></returns>
		static public DateTime Today()
		{ 
            DateTime dt = DateTime.Now;
            return new DateTime(dt.Year, dt.Month, dt.Day, 0, 0, 0, 0);
		}
		/// <summary>
		/// Converts the first letter in a string to ANSI code 
		/// </summary>
		/// <param name="o"></param>
		/// <returns></returns>
		static public int Asc(string o)
		{
			if (o == null || o.Length == 0)
				return 0;

			return Convert.ToInt32(o[0]);
		}
		/// <summary>
		/// Converts an expression to Boolean  
		/// </summary>
		/// <param name="o"></param>
		/// <returns></returns>
		static public bool CBool(object o)
		{
			return Convert.ToBoolean(o);
		}
		/// <summary>
		/// Converts an expression to type Byte
		/// </summary>
		/// <param name="o"></param>
		/// <returns></returns>
		static public Byte CByte(string o)
		{
			return Convert.ToByte(o);
		}
		/// <summary>
		/// Converts an expression to type Currency - really Decimal
		/// </summary>
		/// <param name="o"></param>
		/// <returns></returns>
		static public decimal CCur(string o)
		{
			return Convert.ToDecimal(o);
		}
		/// <summary>
		/// Converts an expression to type Date
		/// </summary>
		/// <param name="o"></param>
		/// <returns></returns>
		static public DateTime CDate(string o)
		{
			return Convert.ToDateTime(o);
		}
		/// <summary>
		/// Converts the specified ANSI code to a character
		/// </summary>
		/// <param name="o"></param>
		/// <returns></returns>
		static public char Chr(int o)
		{
			return Convert.ToChar(o);
		}
		/// <summary>
		/// Converts the expression to integer
		/// </summary>
		/// <param name="o"></param>
		/// <returns></returns>
		static public int CInt(object o)
		{
			return Convert.ToInt32(o);
		}
		/// <summary>
		/// Converts the expression to long
		/// </summary>
		/// <param name="o"></param>
		/// <returns></returns>
		static public long CLng(object o)
		{
			return Convert.ToInt64(o);
		}
		/// <summary>
		/// Converts the expression to Single
		/// </summary>
		/// <param name="o"></param>
		/// <returns></returns>
		static public Single CSng(object o)
		{
			return Convert.ToSingle(o);
		}
		/// <summary>
		/// Converts the expression to String
		/// </summary>
		/// <param name="o"></param>
		/// <returns></returns>
		static public string CStr(object o)
		{
			return ValueText.ToString(o, System.Globalization.CultureInfo.CurrentCulture);
		}
		/// <summary>
		/// Crystal's own 2-argument CStr — formats a value either to a fixed number of
		/// decimal places (numeric second argument, e.g. CStr(123.456, 2) -> "123.46") or
		/// with a .NET format string (string second argument, e.g. CStr(x, "#")). VB.NET's
		/// CStr only ever takes one argument; this overload exists purely for that Crystal
		/// usage.
		/// </summary>
		/// <param name="value"></param>
		/// <param name="format"></param>
		/// <returns></returns>
		static public string CStr(object value, object format)
		{
			if (EmptyNumber.Is(value))
				return "";
			if (format is string fmt)
				return value is IFormattable formattable ? formattable.ToString(fmt, null) : Convert.ToString(value);
			return Convert.ToDouble(value).ToString("F" + Convert.ToInt32(format));
		}
		/// <summary>
		/// Crystal's 3- and 4-argument CStr/ToText: value, decimal places, thousands
		/// separator, and optionally the decimal separator — CStr(x, 5, ",", ".") or
		/// CStr(x, 0, "") for a plain ungrouped integer. An empty thousands separator
		/// means "no grouping". Crystal also allows a format string in the second
		/// position with the separators along for the ride; that wins when present.
		/// </summary>
		/// <param name="value"></param>
		/// <param name="places"></param>
		/// <param name="thousandsSeparator"></param>
		/// <returns></returns>
		static public string CStr(object value, object places, object thousandsSeparator)
		{
			return CStr(value, places, thousandsSeparator, ".");
		}
		/// <summary>
		/// See the 3-argument overload.
		/// </summary>
		/// <param name="value"></param>
		/// <param name="places"></param>
		/// <param name="thousandsSeparator"></param>
		/// <param name="decimalSeparator"></param>
		/// <returns></returns>
		static public string CStr(object value, object places, object thousandsSeparator, object decimalSeparator)
		{
			if (EmptyNumber.Is(value))
				return "";
			if (places is string fmt)
				return value is IFormattable formattable ? formattable.ToString(fmt, null) : Convert.ToString(value);

			string thousands = Convert.ToString(thousandsSeparator) ?? "";
			string point = Convert.ToString(decimalSeparator);
			if (string.IsNullOrEmpty(point))
				point = ".";

			string s = Convert.ToDouble(value).ToString(
				(thousands.Length == 0 ? "F" : "N") + (int)Convert.ToDouble(places),
				System.Globalization.CultureInfo.InvariantCulture);
			// Invariant formatting groups with "," and points with "."; rebuild around
			// the decimal point so a "," decimal separator cannot collide with grouping.
			int dot = s.LastIndexOf('.');
			string whole = (dot < 0 ? s : s.Substring(0, dot)).Replace(",", thousands);
			return dot < 0 ? whole : whole + point + s.Substring(dot + 1);
		}
		/// <summary>
		/// Returns the hexadecimal value of a specified number
		/// </summary>
		/// <param name="o"></param>
		/// <returns></returns>
		static public string Hex(long o)
		{
			return Convert.ToString(o, 16).ToUpperInvariant();
		}
		/// <summary>
		/// Returns the octal value of a specified number
		/// </summary>
		/// <param name="o"></param>
		/// <returns></returns>
		static public string Oct(long o)
		{
			return Convert.ToString(o, 8);
		}

		/// <summary>
		/// Converts the passed parameter to double
		/// </summary>
		/// <param name="o"></param>
		/// <returns></returns>
		static public double CDbl(Object o)
		{
			return Convert.ToDouble(o);
		}
        
        static public DateTime DateAdd(string interval, double number, string date)
        {
            return DateAdd(interval, number, DateTime.Parse(date));
        }

        // Object-typed overload -- same reason as Trim/Left/Right's object overloads
        // above: the expression parser binds by the argument's *statically inferred*
        // type, and a date arithmetic expression (e.g. a DateTime field minus an Int
        // plus a literal) doesn't statically resolve to a crisp DateTime or string, so
        // neither of the two typed overloads above ever matched and the call surfaced
        // as "Function DateAdd is not known" despite DateAdd existing.
        static public DateTime DateAdd(object interval, object number, object date)
        {
            return DateAdd(Convert.ToString(interval), Convert.ToDouble(number), ToDate(date));
        }

        /// <summary>
        /// Returns a date to which a specified time interval has been added. 
        /// </summary>
        /// <param name="interval">String expression that is the interval you want to add.</param>
        /// <param name="number">Numeric expression that is the number of interval you want to add. The numeric expression can either be positive, for dates in the future, or negative, for dates in the past.</param>
        /// <param name="date">The date to which interval is added.</param>
        /// <returns></returns>
                /// <summary>
        /// VB's interval codes are case-insensitive, and reports write them both ways --
        /// "yyyy" and "YYYY", "d" and "D". Every code is lower case and none of them collide
        /// once folded, so folding here is the whole of it. An unknown code still reaches the
        /// default arm and throws, which is what tells a report author they mistyped one.
        /// </summary>
        static private string Interval(object interval)
        {
            return Convert.ToString(interval).ToLowerInvariant();
        }

        static public DateTime DateAdd(string interval, double number, DateTime date)
        {
            
            switch (Interval(interval))
            {
                case "yyyy":        // year 
                    date = date.AddYears((int) Math.Round(number, 0));
                    break;
                case "m":           // month 
                    date = date.AddMonths((int)Math.Round(number, 0));
                    break;
                case "d":           // day 
                    date = date.AddDays(number);
                    break;
                case "h":           // hour 
                    date = date.AddHours(number);
                    break;
                case "n":           // minute 
                    date = date.AddMinutes(number);
                    break;
                case "s":           // second 
                    date = date.AddSeconds(number);
                    break;
                case "y":           // day of year
                    date = date.AddDays(number);
                    break;
                case "q":           // quarter 
                    date = date.AddMonths((int)Math.Round(number, 0) * 3);
                    break;
                case "w":           // weekday 
                    date = date.AddDays(number);
                    break;
                case "ww":          // week of year
                    date = date.AddDays((int)Math.Round(number, 0) * 7);
                    break;
                default:
                    throw new ArgumentException(string.Format("Interval '{0}' is invalid or unsupported.", interval));
            }
            return date;
        }

        /// <summary>
        /// Absolute value. Object-typed so the expression parser's exact-type reflection
        /// lookup binds any numeric runtime value (same reasoning as IsNothing(object)).
        /// </summary>
        static public double Abs(object value)
        {
            return Math.Abs(Convert.ToDouble(value));
        }

        /// <summary>
        /// Repeats a string. Accepts either argument order — VB.NET's StrDup takes
        /// (count, character) while Crystal's ReplicateString, which converters map to
        /// this name, takes (text, count).
        /// </summary>
        static public string StrDup(object a, object b)
        {
            bool aIsCount = a is not string s1 || double.TryParse(s1, out _);
            object count = aIsCount ? a : b;
            object text = aIsCount ? b : a;
            int n = (int)Convert.ToDouble(count);
            if (n <= 0) return string.Empty;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < n; i++) sb.Append(Convert.ToString(text));
            return sb.ToString();
        }

        /// <summary>
        /// Crystal's ToWords: spells a number in English words, cheque-style, with the
        /// fractional part as "and NN / 100". Optional second argument sets the number
        /// of fractional digits (default 2).
        /// </summary>
        static public string ToWords(object value)
        {
            return ToWords(value, 2);
        }

        static public string ToWords(object value, object decimals)
        {
            double v = Convert.ToDouble(value);
            int dec = (int)Convert.ToDouble(decimals);
            string sign = v < 0 ? "negative " : "";
            v = Math.Abs(v);
            long whole = (long)Math.Floor(v);
            string words = SpellNumber(whole);
            if (dec <= 0)
                return sign + words;
            long frac = (long)Math.Round((v - whole) * Math.Pow(10, dec));
            return string.Format("{0}{1} and {2} / {3}", sign, words,
                frac.ToString(new string('0', dec)), Math.Pow(10, dec));
        }

        static private readonly string[] WordsOnes =
        {
            "zero", "one", "two", "three", "four", "five", "six", "seven", "eight",
            "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen",
            "sixteen", "seventeen", "eighteen", "nineteen"
        };
        static private readonly string[] WordsTens =
        {
            "", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy",
            "eighty", "ninety"
        };

        static private string SpellNumber(long n)
        {
            if (n < 20) return WordsOnes[n];
            if (n < 100) return WordsTens[n / 10] + (n % 10 != 0 ? "-" + WordsOnes[n % 10] : "");
            if (n < 1000) return WordsOnes[n / 100] + " hundred" + (n % 100 != 0 ? " " + SpellNumber(n % 100) : "");
            if (n < 1000000) return SpellNumber(n / 1000) + " thousand" + (n % 1000 != 0 ? " " + SpellNumber(n % 1000) : "");
            if (n < 1000000000) return SpellNumber(n / 1000000) + " million" + (n % 1000000 != 0 ? " " + SpellNumber(n % 1000000) : "");
            return SpellNumber(n / 1000000000) + " billion" + (n % 1000000000 != 0 ? " " + SpellNumber(n % 1000000000) : "");
        }

        /// <summary>
        /// Date-part accessors, object-typed for reflection binding when the argument's
        /// inferred TypeCode isn't DateTime (String-typed DataSet fields most commonly).
        /// </summary>
        static public int Year(object dt) { return ToDate(dt).Year; }
        static public int Month(object dt) { return ToDate(dt).Month; }
        static public int Day(object dt) { return ToDate(dt).Day; }

        static private DateTime ToDate(object o)
        {
            return o is DateTime d ? d : DateTime.Parse(Convert.ToString(o));
        }

        /// <summary>
        /// Returns the number of intervals between two dates (VB.NET DateDiff).
        /// Same interval codes as DateAdd above. Arguments are object-typed so the
        /// expression parser's exact-type reflection lookup (XmlUtil.GetMethod) binds
        /// regardless of whether the runtime values arrive as DateTime, string, or a
        /// boxed field value of unknown TypeCode — the same reasoning as IsNothing(object).
        /// </summary>
        /// <param name="interval">Interval code: yyyy, q, m, y, d, w, ww, h, n, s.</param>
        /// <param name="date1">Start date.</param>
        /// <param name="date2">End date; result is positive when date2 is later.</param>
        static public double DateDiff(object interval, object date1, object date2)
        {
            DateTime d1 = date1 is DateTime dt1 ? dt1 : DateTime.Parse(Convert.ToString(date1));
            DateTime d2 = date2 is DateTime dt2 ? dt2 : DateTime.Parse(Convert.ToString(date2));
            switch (Interval(interval))
            {
                case "yyyy": return d2.Year - d1.Year;
                case "q":    return (d2.Year - d1.Year) * 4 + (d2.Month - 1) / 3 - (d1.Month - 1) / 3;
                case "m":    return (d2.Year - d1.Year) * 12 + d2.Month - d1.Month;
                case "y":                    // day of year — same day count as "d" for a diff
                case "d":
                case "w":                    // weekday-interval count = whole days
                    return Math.Floor((d2.Date - d1.Date).TotalDays);
                case "ww":   return Math.Floor((d2.Date - d1.Date).TotalDays / 7);
                case "h":    return Math.Floor((d2 - d1).TotalHours);
                case "n":    return Math.Floor((d2 - d1).TotalMinutes);
                case "s":    return Math.Floor((d2 - d1).TotalSeconds);
                default:
                    throw new ArgumentException(string.Format("Interval '{0}' is invalid or unsupported.", interval));
            }
        }

        /// <summary>
        /// Returns the specified component of a given date (VB.NET DatePart). Same
        /// interval codes as DateAdd/DateDiff above. Object-typed for the same reflection-
        /// binding reason as Year/Month/Day.
        /// </summary>
        /// <param name="interval">Interval code: yyyy, q, m, y, d, w, ww, h, n, s.</param>
        /// <param name="date">The date to inspect.</param>
        static public int DatePart(object interval, object date)
        {
            return DatePart(interval, date, 1);  // Crystal/VB default first day of week: Sunday
        }

        /// <summary>
        /// 3-arg form: an explicit first-day-of-week (1=Sunday..7=Saturday, Crystal's own
        /// DayOfWeek constants crSunday..crSaturday, mapped to these numbers by the
        /// converter) shifts both "w" (weekday number relative to that first day) and "ww"
        /// (week number, whose boundary depends on which day starts the week).
        /// </summary>
        static public int DatePart(object interval, object date, object firstDayOfWeek)
        {
            DateTime d = ToDate(date);
            var startDay = (DayOfWeek)((Convert.ToInt32(firstDayOfWeek) - 1 + 7) % 7);
            switch (Interval(interval))
            {
                case "yyyy": return d.Year;
                case "q":    return (d.Month - 1) / 3 + 1;
                case "m":    return d.Month;
                case "y":    return d.DayOfYear;
                case "d":    return d.Day;
                case "w":    return (int)((d.DayOfWeek - startDay + 7) % 7) + 1;
                case "ww":   return System.Globalization.CultureInfo.CurrentCulture.Calendar
                                 .GetWeekOfYear(d, System.Globalization.CalendarWeekRule.FirstDay, startDay);
                case "h":    return d.Hour;
                case "n":    return d.Minute;
                case "s":    return d.Second;
                default:
                    throw new ArgumentException(string.Format("Interval '{0}' is invalid or unsupported.", interval));
            }
        }

		/// <summary>
		/// 1 based offset of string2 in string1
		/// </summary>
		/// <param name="string1"></param>
		/// <param name="string2"></param>
		/// <returns></returns>
		static public int InStr(string string1, string string2)
		{
			return InStr(1, string1, string2, 0);
		}
		/// <summary>
		/// 1 based offset of string2 in string1
		/// </summary>
		/// <param name="start"></param>
		/// <param name="string1"></param>
		/// <param name="string2"></param>
		/// <returns></returns>
		static public int InStr(int start, string string1, string string2)
		{
			return InStr(start, string1, string2, 0);
		}
		/// <summary>
		/// 1 based offset of string2 in string1; optionally case insensitive
		/// </summary>
		/// <param name="string1"></param>
		/// <param name="string2"></param>
		/// <param name="compare">1 if you want case insensitive compare</param>
		/// <returns></returns>
		static public int InStr(string string1, string string2, int compare)
		{
			return InStr(1, string1, string2, compare);
		}
		/// <summary>
		/// 1 based offset of string2 in string1; optionally case insensitive
		/// </summary>
		/// <param name="start"></param>
		/// <param name="string1"></param>
		/// <param name="string2"></param>
		/// <param name="compare"></param>
		/// <returns></returns>
		static public int InStr(int start, string string1, string string2, int compare)
		{
			if (string1 == null || string2 == null || 
				string1.Length == 0 || start > string1.Length ||
				start < 1)
				return 0;
			if (string2.Length == 0)
				return start;

			// Make start zero based
			start--;
			if (start < 0)
				start=0;

			if (compare == 1)	// Make case insensitive comparison?
			{	// yes; just make both strings lower case
				string1 = string1.ToLower();
				string2 = string2.ToLower();
			}

			int i = string1.IndexOf(string2, start);
			return i+1;			// result is 1 based
		}
		/// <summary>
		/// 1 based offset of string2 in string1 starting from end of string
		/// </summary>
		/// <param name="string1"></param>
		/// <param name="string2"></param>
		/// <returns></returns>
		static public int InStrRev(string string1, string string2)
		{
			return InStrRev(string1, string2, -1, 0);
		}
		/// <summary>
		/// 1 based offset of string2 in string1 starting from end of string - start
		/// </summary>
		/// <param name="string1"></param>
		/// <param name="string2"></param>
		/// <param name="start"></param>
		/// <returns></returns>
		static public int InStrRev(string string1, string string2, int start)
		{
			return InStrRev(string1, string2, start, 0);
		}
		/// <summary>
		/// 1 based offset of string2 in string1 starting from end of string - start optionally case insensitive
		/// </summary>
		/// <param name="string1"></param>
		/// <param name="string2"></param>
		/// <param name="start"></param>
		/// <param name="compare">1 for case insensitive comparison</param>
		/// <returns></returns>
		static public int InStrRev(string string1, string string2, int start, int compare)
		{
			if (string1 == null || string2 == null || 
				string1.Length == 0 || string2.Length > string1.Length)
				return 0;

			// TODO this is the brute force method of searching; should use better algorithm
			bool bCaseInsensitive = compare == 1;
			int inc= start == -1? string1.Length: start;
			if (inc > string1.Length)
				inc = string1.Length;
			while (inc >= string2.Length)	// go thru the string backwards; but string still needs to long enough to hold find string
			{
				int i=string2.Length-1;
				for ( ; i >= 0; i--)	// match the find string backwards as well
				{
					if (bCaseInsensitive)
					{
						if (Char.ToLower(string1[inc-string2.Length+i]) != Char.ToLower(string2[i]))
							break;
					}
					else
					{
						if (string1[inc-string2.Length+i] != string2[i])
							break;
					}
				}
				if (i < 0)		// We got a match
					return inc+1-string2.Length;
				inc--;					// No match try next character
			}
			return 0;
		}
        /// <summary>
        /// IsNumeric returns True if the data type of Expression is Boolean, Byte, Decimal, Double, Integer, Long, 
        /// SByte, Short, Single, UInteger, ULong, or UShort. 
        /// It also returns True if Expression is a Char, String, or Object that can be successfully converted to a number.
        ///
        /// IsNumeric returns False if Expression is of data type Date. It returns False if Expression is a 
        /// Char, String, or Object that cannot be successfully converted to a number.
        /// </summary>
        /// <param name="v"></param>
        /// <returns></returns>
        /// <summary>
        /// Returns whether an expression contains no valid data (VB.NET's IsNothing).
        /// Field values from a null database column surface here as .NET null or DBNull, and a
        /// null numeric column as double.NaN.
        /// </summary>
        /// <param name="value"></param>
        /// <returns></returns>
        static public bool IsNothing(object value)
        {
            return value == null || ReferenceEquals(value, Expression.NestedErrorValue)
                || value is DBNull || (value is double d && double.IsNaN(d));
        }

        static public bool IsNumeric(object expression)
        {
            if (expression == null)
                return false;
            if (expression is string || expression is char)
            {
            }
            else if (expression is bool || expression is byte || expression is sbyte ||
                expression is decimal ||
                expression is double || expression is float ||
                expression is Int16 || expression is Int32 || expression is Int64 ||
                expression is UInt16 || expression is UInt32 || expression is UInt64)
                return true;

            try
            {
                Convert.ToDouble(expression);
                return true;
            }
            catch 
            {
                return false;
            }
            
 
        }
/// <summary>
/// Returns the lower case of the passed string
/// </summary>
/// <param name="str"></param>
/// <returns></returns>
		static public string LCase(string str)
		{
			return str == null? null: str.ToLower();
		}

        // Object-typed overload -- see Left(object, object)'s comment for why (a
        // parameter value is the common case here, e.g. LCase(Parameters!X.Value)).
        static public string LCase(object str) => str == null ? null : LCase(EmptyNumber.Text(str));

		/// <summary>
		/// Returns the left n characters from the string
		/// </summary>
		/// <param name="str"></param>
		/// <param name="count"></param>
		/// <returns></returns>
		static public string Left(string str, int count)
		{
			if (str == null || count >= str.Length)
				return str;
			else
				return str.Substring(0, count);
		}

        // Object-typed overload for the same reason as Trim/LTrim/RTrim's object
        // overloads above: the expression parser binds by *exact* runtime argument
        // type, and a parameter or an untyped field arrives as Object, so the
        // string-typed overload above never matches and the call surfaces as the
        // misleading "Function Left is not known" (it exists; the argument type just
        // didn't bind).
        static public string Left(object str, object count)
        {
            return Left(EmptyNumber.Text(str), (int)Convert.ToDouble(count));
        }

		/// <summary>
		/// Returns the length of the string
		/// </summary>
		/// <param name="str"></param>
		/// <returns></returns>
		static public int Len(string str)
		{
			return str == null? 0: str.Length;
		}

		/// <summary>
		/// Removes leading blanks from string
		/// </summary>
		/// <param name="str"></param>
		/// <returns></returns>
		static public string LTrim(string str)
		{
			if (str == null || str.Length == 0)
				return str;

			return str.TrimStart(' ');
		}
        /// <summary>
        /// Crystal's own name for LTrim -- a separate function in Crystal's formula
        /// library, not just alternate casing, so it needs its own dispatch entry
        /// rather than relying on LTrim to be found.
        /// </summary>
        static public string TrimLeft(string str) => LTrim(str);
        /// <summary>
        /// Returns the portion of the string denoted by the start.
        /// </summary>
        /// <param name="str"></param>
        /// <param name="start">1 based starting position</param>
        /// <returns></returns>
        static public string Mid(string str, int start)
        {
            if (str == null)
                return null;

            if (start > str.Length)
                return "";

            return str.Substring(start - 1);
        }

		/// <summary>
		/// Returns the portion of the string denoted by the start and length.
		/// </summary>
		/// <param name="str"></param>
		/// <param name="start">1 based starting position</param>
		/// <param name="length">length to extract</param>
		/// <returns></returns>
		static public string Mid(string str, int start, int length)
		{
			if (str == null)
				return null;

			if (start > str.Length)
				return "";

            if (str.Length < start - 1 + length)
                return str.Substring(start - 1);        // Length specified is too large

			return str.Substring(start-1, length);
		}
		//Replace(string,find,replacewith[,start[,count[,compare]]])
		/// <summary>
		/// Returns string replacing all instances of the searched for text with the replace text.
		/// </summary>
		/// <param name="str"></param>
		/// <param name="find"></param>
		/// <param name="replacewith"></param>
		/// <returns></returns>
		static public string Replace(string str, string find, string replacewith)
		{
			return Replace(str, find, replacewith, 1, -1, 0);
		}
		/// <summary>
		/// Returns string replacing all instances of the searched for text starting at position 
		/// start with the replace text.
		/// </summary>
		/// <param name="str"></param>
		/// <param name="find"></param>
		/// <param name="replacewith"></param>
		/// <param name="start"></param>
		/// <returns></returns>
		static public string Replace(string str, string find, string replacewith, int start)
		{
			return Replace(str, find, replacewith, start, -1, 0);
		}
		/// <summary>
		/// Returns string replacing 'count' instances of the searched for text starting at position 
		/// start with the replace text.
		/// </summary>
		/// <param name="str"></param>
		/// <param name="find"></param>
		/// <param name="replacewith"></param>
		/// <param name="start"></param>
		/// <param name="count"></param>
		/// <returns></returns>
		static public string Replace(string str, string find, string replacewith, int start, int count)
		{
			return Replace(str, find, replacewith, start, count, 0);
		}
		/// <summary>
		/// Returns string replacing 'count' instances of the searched for text (optionally
		/// case insensitive) starting at position start with the replace text.
		/// </summary>
		/// <param name="str"></param>
		/// <param name="find"></param>
		/// <param name="replacewith"></param>
		/// <param name="start"></param>
		/// <param name="count"></param>
		/// <param name="compare">1 for case insensitive search</param>
		/// <returns></returns>
		static public string Replace(string str, string find, string replacewith, int start, int count, int compare)
		{
			if (str == null || find == null || find.Length == 0 || count == 0)
				return str;

			if (count == -1)				// user want all changed?
				count = int.MaxValue;

			StringBuilder sb = new StringBuilder(str);

			bool bCaseSensitive = compare != 0;		// determine if case sensitive; compare = 0 for case sensitive
			if (bCaseSensitive)
				find = find.ToLower();
			int inc=0;
			bool bReplace = (replacewith != null && replacewith.Length > 0);
			// TODO this is the brute force method of searching; should use better algorithm
			while (inc <= sb.Length - find.Length)
			{
				int i=0;
				for ( ; i < find.Length; i++)
				{
					if (bCaseSensitive)
					{		
						if (Char.ToLower(sb[inc+i]) != find[i])
							break;
					}
					else
					{
						if (sb[inc+i] != find[i])
							break;
					}
				}
				if (i == find.Length)		// We got a match
				{
					// replace the found string with the replacement string
					sb.Remove(inc, find.Length);
					if (bReplace)
					{
						sb.Insert(inc, replacewith);
						inc += replacewith.Length;
					}
					count--;
					if (count == 0)			// have we done as many replaces as requested?
						return sb.ToString();	// yes, return
				}
				else
					inc++;					// No match try next character
			}

			return sb.ToString();
		}

		/// <summary>
		/// Returns the rightmost length of string.
		/// </summary>
		/// <param name="str"></param>
		/// <param name="length"></param>
		/// <returns></returns>
		static public string Right(string str, int length)
		{
			if (str == null || str.Length <= length)
				return str;

			if (length <= 0)
				return "";

			return str.Substring(str.Length - length);
		}

        // Object-typed overload -- see Left(object, object)'s comment above for why.
        static public string Right(object str, object length)
        {
            return Right(EmptyNumber.Text(str), (int)Convert.ToDouble(length));
        }
		/// <summary>
		/// Removes trailing blanks from string.
		/// </summary>
		/// <param name="str"></param>
		/// <returns></returns>
		static public string RTrim(string str)
		{
			if (str == null || str.Length == 0)
				return str;

			return str.TrimEnd(' ');
		}
        /// <summary>Crystal's own name for RTrim -- see TrimLeft's comment above.</summary>
        static public string TrimRight(string str) => RTrim(str);
		/// <summary>
		/// Returns blank string of the specified length
		/// </summary>
		/// <param name="length"></param>
		/// <returns></returns>
		static public string Space(int length)
		{
			return String(length, ' ');
		}

		//StrComp(string1,string2[,compare])
		/// <summary>
		/// Compares the strings. When string1 &lt; string2: -1, string1 = string2: 0, string1 > string2: 1 
		/// </summary>
		/// <param name="string1"></param>
		/// <param name="string2"></param>
		/// <returns></returns>
		static public int StrComp(string string1, string string2)
		{
			return StrComp(string1, string2, 0);
		}
		/// <summary>
		/// Compares the strings; optionally with case insensitivity. When string1 &lt; string2: -1, string1 = string2: 0, string1 > string2: 1 
		/// </summary>
		/// <param name="string1"></param>
		/// <param name="string2"></param>
		/// <param name="compare">1 for case insensitive comparison</param>
		/// <returns></returns>
		static public int StrComp(string string1, string string2, int compare)
		{
			if (string1 == null || string2 == null)
				return 0;			// not technically correct; should return null

			return compare == 0? 
				string1.CompareTo(string2):
				string1.ToLower().CompareTo(string2.ToLower());
		}

        /// <summary>
		/// Return string with the character repeated for the length
		/// </summary>
		/// <param name="length"></param>
		/// <param name="c"></param>
		/// <returns></returns>
        static public string String(int length, string c)
        {
            if (length <= 0 || c == null || c.Length == 0)
                return "";
            return String(length, c[0]);
        }
		/// <summary>
		/// Return string with the character repeated for the length
		/// </summary>
		/// <param name="length"></param>
		/// <param name="c"></param>
		/// <returns></returns>
		static public string String(int length, char c)
		{
			if (length <= 0)
				return "";

			StringBuilder sb = new StringBuilder(length, length);
			for (int i = 0; i < length; i++)
				sb.Append(c);
			return sb.ToString();
		}

		/// <summary>
		/// Returns a string with the characters reversed.
		/// </summary>
		/// <param name="str"></param>
		/// <returns></returns>
		static public string StrReverse(string str)
		{
			if (str == null || str.Length < 2)
				return str;

			StringBuilder sb = new StringBuilder(str, str.Length);
			int i = str.Length-1;
			foreach (char c in str)
			{
				sb[i--] = c;
			}
			return sb.ToString();
		}

		/// <summary>
		/// Removes whitespace from beginning and end of string.
		/// </summary>
		/// <param name="str"></param>
		/// <returns></returns>
		static public string Trim(string str)
		{
			if (str == null || str.Length == 0)
				return str;

			return str.Trim(' ');
		}
		/// <summary>
		/// Returns the uppercase version of the string 
		/// </summary>
		/// <param name="str"></param>
		/// <returns></returns>
		static public string UCase(string str)
		{
			return str == null? null: str.ToUpper();
		}

        // Object-typed overload -- see LCase(object)'s comment above.
        static public string UCase(object str) => str == null ? null : UCase(EmptyNumber.Text(str));
        /// <summary>
        /// Rounds a number to zero decimal places
        /// </summary>
        /// <param name="n">Number to round</param>
        /// <returns></returns>
        static public double Round(double n)
        {
            return Math.Round(n);
        }
        /// <summary>
        /// Rounds a number to the specified decimal places
        /// </summary>
        /// <param name="n">Number to round</param>
        /// <param name="decimals">Number of decimal places</param>
        /// <returns></returns>
        static public double Round(double n, int decimals)
        {
            return Math.Round(n, decimals);
        }
        /// <summary>
        /// Rounds a number to zero decimal places
        /// </summary>
        /// <param name="n">Number to round</param>
        /// <returns></returns>
        static public decimal Round(decimal n)
        {
            return Math.Round(n);
        }
        /// <summary>
        /// Rounds a number to the specified decimal places
        /// </summary>
        /// <param name="n">Number to round</param>
        /// <param name="decimals">Number of decimal places</param>
        /// <returns></returns>
        static public decimal Round(decimal n, int decimals)
        {
            return Math.Round(n, decimals);
        }

        static public decimal Round(decimal n, int decimals, int rounding)
        {
            return Math.Round(n, decimals, (MidpointRounding)rounding);
        }

        /// <summary>
        /// Return Local Newline
        /// </summary>
        /// <returns></returns>
        static public string VbCrlf()
		{
			return Environment.NewLine;
		}

        // ── Object-typed overloads of existing string functions ──────────────────
        // The expression parser resolves functions by *exact* runtime argument type
        // (XmlUtil.GetMethod). A field or parameter whose type the parser could not
        // infer arrives as Object, so the String-typed overloads above never bind and
        // the call surfaces as "Function X is not known". These mirror them for that
        // case — same reasoning as Abs(object)/IsNothing(object).

        static public string Trim(object str)
        {
            return str == null || str is DBNull ? "" : EmptyNumber.Text(str).Trim(' ');
        }

        static public string LTrim(object str)
        {
            return str == null || str is DBNull ? "" : EmptyNumber.Text(str).TrimStart(' ');
        }

        static public string RTrim(object str)
        {
            return str == null || str is DBNull ? "" : EmptyNumber.Text(str).TrimEnd(' ');
        }

        static public string TrimLeft(object str) => LTrim(str);

        static public string TrimRight(object str) => RTrim(str);
        // ── VB date/format functions Report Builder emits ────────────────────────

        /// <summary>VB FormatDateTime with the DateFormat enum values (0 GeneralDate .. 4 ShortTime).</summary>
        static public string FormatDateTime(object date)
        {
            return FormatDateTime(date, 0);
        }

        static public string FormatDateTime(object date, object format)
        {
            DateTime dt = Convert.ToDateTime(date);
            switch ((int)Convert.ToDouble(format))
            {
                case 1: return dt.ToString("D");
                case 2: return dt.ToString("d");
                case 3: return dt.ToString("T");
                case 4: return dt.ToString("t");
                default: return dt.ToString("G");
            }
        }

        /// <summary>VB FormatCurrency.</summary>
        static public string FormatCurrency(object value)
        {
            return FormatCurrency(value, -1, System.Globalization.CultureInfo.CurrentCulture);
        }

		private static int Digits(object digits, int defaultDigits)
		{
			int count = (int)Convert.ToDouble(digits);
			if (count == -1)
				return defaultDigits;
			if (count < -1)
				throw new ArgumentException("The number of digits must be -1 or greater.", nameof(digits));
			return count;
		}

        static public string FormatCurrency(object value, object digits)
        {
            return FormatCurrency(value, digits, System.Globalization.CultureInfo.CurrentCulture);
        }

        internal static string FormatCurrency(object value, object digits, System.Globalization.CultureInfo culture)
        {
            if (value == null || value is DBNull || EmptyNumber.Is(value)) return "";
            culture ??= System.Globalization.CultureInfo.CurrentCulture;
            string format = "C" + Digits(digits, culture.NumberFormat.CurrencyDecimalDigits);
            return FormatVbNumber(value, format, culture);
        }

        /// <summary>VB FormatNumber.</summary>
        static public string FormatNumber(object value) => FormatNumber(value, -1, -2, -2, -2);
        static public string FormatNumber(object value, object digits) => FormatNumber(value, digits, -2, -2, -2);
        static public string FormatNumber(object value, object digits, object leadingDigits) => FormatNumber(value, digits, leadingDigits, -2, -2);
        static public string FormatNumber(object value, object digits, object leadingDigits, object useParens) => FormatNumber(value, digits, leadingDigits, useParens, -2);
        static public string FormatNumber(object value, object digits, object leadingDigits, object useParens, object groupDigits)
        {
            return FormatNumberCore(value, digits, leadingDigits, useParens, groupDigits, percent: false);
        }

        /// <summary>VB FormatPercent.</summary>
        static public string FormatPercent(object value) => FormatPercent(value, -1, -2, -2, -2);
        static public string FormatPercent(object value, object digits) => FormatPercent(value, digits, -2, -2, -2);
        static public string FormatPercent(object value, object digits, object leadingDigits) => FormatPercent(value, digits, leadingDigits, -2, -2);
        static public string FormatPercent(object value, object digits, object leadingDigits, object useParens) => FormatPercent(value, digits, leadingDigits, useParens, -2);
        static public string FormatPercent(object value, object digits, object leadingDigits, object useParens, object groupDigits)
        {
            return FormatNumberCore(value, digits, leadingDigits, useParens, groupDigits, percent: true);
        }

        private static string FormatNumberCore(object value, object digitsArg, object leadingArg, object parensArg, object groupArg, bool percent)
        {
            int digits = digitsArg == null || digitsArg is DBNull ? -1 : Convert.ToInt32(digitsArg, System.Globalization.CultureInfo.InvariantCulture);
            if (digits < 0)
                digits = 2;
            bool leading = TriState(leadingArg, true);
            bool parens = TriState(parensArg, false);
            bool group = TriState(groupArg, true);
            decimal d = ToDecimal(value);
            if (percent)
                d *= 100m;
            decimal rounded = Math.Round(d, digits, MidpointRounding.AwayFromZero);
            bool negative = rounded < 0m;
            decimal abs = Math.Abs(rounded);
            var culture = System.Globalization.CultureInfo.CurrentCulture;
            var nfi = culture.NumberFormat;
            string text = abs.ToString(group ? "N" + digits : "F" + digits, culture);
            if (!leading && text.StartsWith("0" + nfi.NumberDecimalSeparator, StringComparison.Ordinal))
                text = text.Substring(1);
            if (negative)
                text = parens ? "(" + text + ")" : nfi.NegativeSign + text;
            if (percent)
                text += nfi.PercentSymbol;
            return text;
        }

        private static bool TriState(object arg, bool defaultValue)
        {
            if (arg == null || arg is DBNull)
                return defaultValue;
            if (arg is bool b)
                return b;
            if (arg is string s && bool.TryParse(s, out bool parsed))
                return parsed;
            double v;
            try { v = Convert.ToDouble(arg, System.Globalization.CultureInfo.InvariantCulture); }
            catch { return defaultValue; }
            if (v == -2)
                return defaultValue;
            return v != 0;
        }

        private static decimal ToDecimal(object value)
        {
            if (value == null || value is DBNull)
                return 0m;
            try { return Convert.ToDecimal(value, System.Globalization.CultureInfo.CurrentCulture); }
            catch
            {
                double d;
                if (value is string s && double.TryParse(s, System.Globalization.NumberStyles.Any,
                        System.Globalization.CultureInfo.CurrentCulture, out d))
                    return (decimal)d;
                try { return Convert.ToDecimal(value, System.Globalization.CultureInfo.InvariantCulture); }
                catch { return 0m; }
            }
        }

        /// <summary>VB RSet: right-aligns text in a field of the given width.</summary>
        static public string RSet(object value, object length)
        {
            string s = Convert.ToString(value) ?? "";
            int len = Convert.ToInt32(length);
            if (len <= 0)
                return "";
            if (s.Length >= len)
                return s.Substring(0, len);
            return new string(' ', len - s.Length) + s;
        }

        /// <summary>VB LSet: left-aligns text in a field of the given width.</summary>
        static public string LSet(object value, object length)
        {
            string s = Convert.ToString(value) ?? "";
            int len = Convert.ToInt32(length);
            if (len <= 0)
                return "";
            if (s.Length >= len)
                return s.Substring(0, len);
            return s + new string(' ', len - s.Length);
        }

        /// <summary>VB Str: a number as text, with a leading space before a positive number.</summary>
        static public string Str(object value)
        {
            decimal d = ToDecimal(value);
            string s = d.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return d >= 0m ? " " + s : s;
        }

        /// <summary>VB Sign: -1, 0 or 1.</summary>
        static public int Sign(object value)
        {
            decimal d = ToDecimal(value);
            return d < 0m ? -1 : (d > 0m ? 1 : 0);
        }

        /// <summary>VB Space given a fractional value.</summary>
        static public string Space(object length)
        {
            int n = Convert.ToInt32(Convert.ToDouble(length, System.Globalization.CultureInfo.InvariantCulture));
            return new string(' ', Math.Max(0, n));
        }

        /// <summary>VB DateString: the current date in the current culture's short form.</summary>
        static public string DateString()
        {
            return DateTime.Now.ToString("d", System.Globalization.CultureInfo.CurrentCulture);
        }
		internal static string FormatNumber(object value, object digits, System.Globalization.CultureInfo culture)
		{
			if (value == null || value is DBNull || EmptyNumber.Is(value)) return "";
			culture ??= System.Globalization.CultureInfo.CurrentCulture;
			string format = "N" + Digits(digits, culture.NumberFormat.NumberDecimalDigits);
			return FormatVbNumber(value, format, culture);
		}

		/// <summary>VB FormatPercent.</summary>
		static public string FormatPercent(object value)
		{
			return FormatPercent(value, -1, System.Globalization.CultureInfo.CurrentCulture);
		}

		static public string FormatPercent(object value, object digits)
		{
			return FormatPercent(value, digits, System.Globalization.CultureInfo.CurrentCulture);
		}

		internal static string FormatPercent(object value, object digits, System.Globalization.CultureInfo culture)
		{
			if (value == null || value is DBNull || EmptyNumber.Is(value)) return "";
			culture ??= System.Globalization.CultureInfo.CurrentCulture;
			string format = "P" + Digits(digits, culture.NumberFormat.NumberDecimalDigits);
			return FormatVbNumber(value, format, culture);
		}

		private static string FormatVbNumber(object value, string format, System.Globalization.CultureInfo culture)
		{
			if (value is bool b) return (b ? -1 : 0).ToString(format, culture);
			if (value is decimal dec) return dec.ToString(format, culture);
			if (value is long or int or short or byte or sbyte or ushort or uint or ulong)
				return ((IFormattable)value).ToString(format, culture);
			if (value is string text)
				return Style.FormatDouble(Majorsilence.Reporting.Rdl.NumericText.ParseDouble(text, culture), format, culture);
			return Style.FormatDouble(Convert.ToDouble(value, culture), format, culture);
		}

        /// <summary>Microsoft.VisualBasic.Interaction.IIf, reached via qualified calls.
        /// Unlike the parser's IIF this evaluates both branches first.</summary>
        static public object IIF(object condition, object truePart, object falsePart)
        {
            return Convert.ToBoolean(condition) ? truePart : falsePart;
        }

        /// <summary>System.Uri.EscapeDataString mirror (resolved via the fallback).</summary>
        static public string EscapeDataString(object value)
        {
            return Uri.EscapeDataString(Convert.ToString(value) ?? "");
        }

        /// <summary>System.DateTime.Parse mirror (resolved via the fallback).</summary>
        static public DateTime Parse(object value)
        {
            return Convert.ToDateTime(value);
        }

        /// <summary>Environment.NewLine written as a method call (resolved via the fallback).</summary>
        static public string NewLine()
        {
            return Environment.NewLine;
        }

        /// <summary>VB TimeValue: the time-of-day portion of a date or time string.</summary>
        static public DateTime TimeValue(object value)
        {
            DateTime dt = Convert.ToDateTime(value);
            return new DateTime(1, 1, 1).Add(dt.TimeOfDay);
        }

        // ── System.Convert mirrors ────────────────────────────────────────────────
        // Object-tolerant Base64 helpers: the real System.Convert overloads take string /
        // byte[], which never bind when the parse-time argument type is Object (aggregates,
        // fields of uninferred type). Resolved via the VBFunctions fallback in the parser.

        static public byte[] FromBase64String(object encoded)
        {
            if (encoded == null || encoded is DBNull)
                return Array.Empty<byte>();
            return Convert.FromBase64String(Convert.ToString(encoded));
        }

        static public string ToBase64String(object data)
        {
            if (data == null || data is DBNull)
                return "";
            if (data is byte[] bytes)
                return Convert.ToBase64String(bytes);
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(Convert.ToString(data)));
        }

        // ── Join ──────────────────────────────────────────────────────────────────
        // VB's Join(array, delimiter). Report Builder emits it constantly for
        // multi-value parameter display (=Join(Parameters!X.Value, ", ")). A
        // multi-value parameter reference is TypeCode.Object evaluating to an
        // ArrayList, hence the object-typed first argument; a scalar argument is
        // treated as a one-element list, matching VB's tolerance.

        static public string Join(object values)
        {
            return Join(values, " ");
        }

        static public string Join(object values, string delimiter)
        {
            if (values == null || values is DBNull)
                return "";

            if (values is string s)     // string is IEnumerable; VB treats it as a scalar
                return s;

            if (values is IEnumerable list)
            {
                var sb = new StringBuilder();
                bool first = true;
                foreach (object item in list)
                {
                    if (!first)
                        sb.Append(delimiter);
                    first = false;
                    if (item != null && !(item is DBNull))
                        sb.Append(Convert.ToString(item));
                }
                return sb.ToString();
            }

            return Convert.ToString(values);
        }

        static public string Join(object values, object delimiter)
        {
            return Join(values, delimiter == null || delimiter is DBNull ? " " : Convert.ToString(delimiter));
        }

        static public string Mid(object str, object start)
        {
            return Mid(EmptyNumber.Text(str), (int)Convert.ToDouble(start));
        }

        static public string Mid(object str, object start, object length)
        {
            return Mid(EmptyNumber.Text(str), (int)Convert.ToDouble(start), (int)Convert.ToDouble(length));
        }

        static public int InStr(object string1, object string2)
        {
            return InStr(1, EmptyNumber.Text(string1), EmptyNumber.Text(string2), 0);
        }

        static public int Len(object str)
        {
            return str == null ? 0 : EmptyNumber.Text(str).Length;
        }

        /// <summary>
        /// The VB "Like" operator, used by the expression parser. The pattern language is
        /// VB's, not SQL's: "*" matches any run of characters, "?" a single one, "#" a
        /// single digit, and "[abc]" / "[!abc]" a character in or not in a set. It is
        /// translated to a regular expression rather than matched by hand so the set and
        /// range forms come out right, and the whole pattern is anchored because Like
        /// matches the entire string.
        /// </summary>
        static public bool Like(object text, object pattern)
        {
            string s = text == null ? "" : EmptyNumber.Text(text);
            string p = pattern == null ? "" : Convert.ToString(pattern);

            var re = new StringBuilder("^");
            for (int i = 0; i < p.Length; i++)
            {
                char c = p[i];
                if (c == '*')
                    re.Append(".*");
                else if (c == '?')
                    re.Append('.');
                else if (c == '#')
                    re.Append("[0-9]");
                else if (c == '[')
                {
                    int close = p.IndexOf(']', i + 1);
                    if (close < 0)                      // an unclosed set is a literal '['
                        re.Append("\\[");
                    else
                    {
                        string set = p.Substring(i + 1, close - i - 1);
                        re.Append('[');
                        if (set.StartsWith("!"))
                        {
                            re.Append('^');
                            set = set.Substring(1);
                        }
                        // Only ']' and '\' need escaping inside a character class; '-'
                        // stays as written so ranges like [a-z] keep working.
                        re.Append(set.Replace("\\", "\\\\").Replace("]", "\\]"));
                        re.Append(']');
                        i = close;
                    }
                }
                else
                    re.Append(System.Text.RegularExpressions.Regex.Escape(c.ToString()));
            }
            re.Append('$');

            return System.Text.RegularExpressions.Regex.IsMatch(s, re.ToString(),
                System.Text.RegularExpressions.RegexOptions.Singleline);
        }

        static public string Replace(object str, object find, object replacewith)
        {
            return Replace(EmptyNumber.Text(str), EmptyNumber.Text(find), EmptyNumber.Text(replacewith));
        }

        static public DateTime CDate(object value)
        {
            return value is DateTime d ? d : Convert.ToDateTime(value);
        }

        /// <summary>
        /// Crystal also spells the year/month/day constructor CDate, alongside DateSerial.
        /// </summary>
        static public DateTime CDate(object year, object month, object day)
        {
            return new DateTime(Convert.ToInt32(year), Convert.ToInt32(month), Convert.ToInt32(day));
        }

        /// <summary>
        /// Crystal's CDateTime conversion — the full value, unlike DateValue, which keeps
        /// only the date part. Crystal's synonym DateTime() is mapped to this name by the
        /// converter rather than declared here: a method called DateTime would shadow the
        /// type of the same name for every member access in this class.
        /// </summary>
        static public DateTime CDateTime(object value)
        {
            return value is DateTime d ? d : Convert.ToDateTime(value);
        }

        /// <summary>
        /// Crystal also spells the year/month/day constructor CDateTime, alongside CDate --
        /// same reasoning as CDate's own 3-arg overload above. With no time component
        /// supplied, there is no distinction from CDate's result.
        /// </summary>
        static public DateTime CDateTime(object year, object month, object day)
        {
            return new DateTime(Convert.ToInt32(year), Convert.ToInt32(month), Convert.ToInt32(day));
        }

        /// <summary>
        /// Crystal/VB's Int: rounds toward negative infinity, unlike Fix, which truncates
        /// toward zero — they differ only for negative values (Int(-2.5) = -3, Fix = -2).
        /// </summary>
        static public double Int(object value)
        {
            return Math.Floor(Convert.ToDouble(value));
        }

        /// <summary>
        /// VB's StrConv, which Crystal's ProperCase maps onto. The conversion is VB's
        /// numeric constant — 1 upper, 2 lower, 3 proper — rather than the VbStrConv enum,
        /// because the expression parser resolves a bare dotted name as an identifier and
        /// has no way to reach an enum member. Unknown codes pass the value through.
        /// </summary>
        static public string StrConv(object value, object conversion)
        {
            string s = EmptyNumber.Text(value) ?? "";
            switch ((int)Convert.ToDouble(conversion))
            {
                case 1: return s.ToUpperInvariant();
                case 2: return s.ToLowerInvariant();
                case 3: return System.Globalization.CultureInfo.InvariantCulture
                                 .TextInfo.ToTitleCase(s.ToLowerInvariant());
                default: return s;
            }
        }

        // ── Functions Crystal has that VB.NET does not ───────────────────────────

        /// <summary>
        /// Current local date and time. VB.NET spells this as a property rather than a
        /// function, so it is absent from the reflection-visible surface until declared.
        /// </summary>
        static public DateTime Now()
        {
            return DateTime.Now;
        }

        /// <summary>
        /// Crystal/VB's Val: the value of the longest leading numeric prefix of a string,
        /// ignoring embedded spaces, or 0 when there isn't one. Never throws — Val's whole
        /// purpose in these reports is coercing free-text columns to numbers safely.
        /// </summary>
        static public double Val(object value)
        {
            if (value == null || value is DBNull)
                return 0;

            if (value is string s)
            {
                var sb = new StringBuilder();
                bool seenPoint = false;
                foreach (char c in s)
                {
                    if (c == ' ')
                        continue;
                    if (char.IsDigit(c))
                        sb.Append(c);
                    else if ((c == '-' || c == '+') && sb.Length == 0)
                        sb.Append(c);
                    else if (c == '.' && !seenPoint)
                    {
                        seenPoint = true;
                        sb.Append(c);
                    }
                    else
                        break;
                }
                return double.TryParse(sb.ToString(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double d) ? d : 0;
            }

            try { return Convert.ToDouble(value); }
            catch { return 0; }
        }

        /// <summary>
        /// Crystal's NumericText: whether a string holds a number (and so can be converted
        /// without error). Typically guards a CDbl in the same expression.
        /// </summary>
        static public bool NumericText(object value)
        {
            if (value == null || value is DBNull)
                return false;
            if (value is string s)
                return s.Trim().Length > 0
                    && double.TryParse(s.Trim(), System.Globalization.NumberStyles.Any,
                        System.Globalization.CultureInfo.InvariantCulture, out _);
            return IsNumeric(value);
        }

        /// <summary>
        /// Whether a value is, or parses as, a date/time (Crystal's IsDateTime).
        /// </summary>
        static public bool IsDateTime(object value)
        {
            if (value == null || value is DBNull)
                return false;
            if (value is DateTime)
                return true;
            return DateTime.TryParse(Convert.ToString(value), out _);
        }

        /// <summary>
        /// Truncates toward zero (VB's Fix). Crystal's second argument keeps that many
        /// decimal places rather than truncating to a whole number.
        /// </summary>
        static public double Fix(object value)
        {
            return Math.Truncate(Convert.ToDouble(value));
        }

        static public double Fix(object value, object places)
        {
            double factor = Math.Pow(10, (int)Convert.ToDouble(places));
            return Math.Truncate(Convert.ToDouble(value) * factor) / factor;
        }

        /// <summary>
        /// Rounds down; Crystal's second argument rounds down to the nearest multiple of
        /// it instead of to a whole number (Floor(1250, 100) -> 1200).
        /// </summary>
        static public double Floor(object value)
        {
            return Math.Floor(Convert.ToDouble(value));
        }

        static public double Floor(object value, object multiple)
        {
            double m = Convert.ToDouble(multiple);
            double v = Convert.ToDouble(value);
            return m == 0 ? v : Math.Floor(v / m) * m;
        }

        /// <summary>
        /// Rounds up; Crystal's second argument rounds up to the nearest multiple of it
        /// instead of to a whole number (Ceiling(102.8, 100) -> 200).
        /// </summary>
        static public double Ceiling(object value)
        {
            return Math.Ceiling(Convert.ToDouble(value));
        }

        static public double Ceiling(object value, object multiple)
        {
            double m = Convert.ToDouble(multiple);
            double v = Convert.ToDouble(value);
            return m == 0 ? v : Math.Ceiling(v / m) * m;
        }

        /// <summary>
        /// Crystal's Roundup. The one-argument form is Ceiling; the two-argument form
        /// rounds up at a number of decimal places, which is not what Ceiling's second
        /// argument means (a multiple), so it gets its own function rather than a
        /// caller-side conversion that would be easy to get subtly wrong. A negative
        /// count rounds up to tens, hundreds and so on, as Crystal does.
        /// </summary>
        static public double RoundUp(object value)
        {
            return Math.Ceiling(Convert.ToDouble(value));
        }

        static public double RoundUp(object value, object decimals)
        {
            double v = Convert.ToDouble(value);
            double scale = Math.Pow(10, Convert.ToInt32(decimals));
            return scale == 0 ? v : Math.Ceiling(v * scale) / scale;
        }

        /// <summary>
        /// Crystal's Picture(text, template): walks the template, replacing each 'x'
        /// with the next character of the text and copying every other character
        /// through unchanged. Once the text runs out the remaining placeholders are
        /// dropped while the literal characters still emit, matching Crystal.
        /// </summary>
        static public string Picture(object text, object template)
        {
            string s = text == null ? "" : EmptyNumber.Text(text);
            string t = template == null ? "" : Convert.ToString(template);
            var sb = new StringBuilder(t.Length);
            int next = 0;
            foreach (char c in t)
            {
                if (c == 'x' || c == 'X')
                {
                    if (next < s.Length)
                        sb.Append(s[next++]);
                }
                else
                    sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>
        /// Crystal's Remainder — the modulus. Yields 0 rather than throwing on a zero
        /// divisor, matching how Crystal degrades rather than failing the whole report.
        /// </summary>
        static public double Remainder(object numerator, object denominator)
        {
            double d = Convert.ToDouble(denominator);
            return d == 0 ? 0 : Convert.ToDouble(numerator) % d;
        }

        /// <summary>
        /// Crystal's DateValue: the date part of a value, or a date built from
        /// year/month/day components.
        /// </summary>
        static public DateTime DateValue(object value)
        {
            return (value is DateTime d ? d : Convert.ToDateTime(value)).Date;
        }

        /// <summary>
        /// Crystal's DateTimeToDate: same operation as DateValue above (drop the time
        /// component of a DateTime), under Crystal's separate name for it.
        /// </summary>
        static public DateTime DateTimeToDate(object value) => DateValue(value);

        static public DateTime DateValue(object year, object month, object day)
        {
            return new DateTime(Convert.ToInt32(year), Convert.ToInt32(month), Convert.ToInt32(day));
        }

        /// <summary>
        /// Unicode character for a code point. Returned as a string (not a char) because
        /// every observed use concatenates it — ChrW(13) building multi-line text.
        /// </summary>
        static public string ChrW(object code)
        {
            return ((char)Convert.ToInt32(code)).ToString();
        }

        /// <summary>
        /// One field of a delimited string, 1-based — Crystal's Split(text, delimiter)[n].
        /// Split itself returns an array, which this expression language has no way to
        /// index, so converters collapse the pair into this single call. Out-of-range
        /// indexes yield an empty string rather than throwing, matching how Crystal treats
        /// a short row.
        /// </summary>
        static public string SplitPart(object text, object delimiter, object index)
        {
            string s = EmptyNumber.Text(text) ?? "";
            string d = Convert.ToString(delimiter) ?? "";
            int n = (int)Convert.ToDouble(index);
            if (d.Length == 0 || n < 1)
                return n == 1 ? s : "";
            string[] parts = s.Split(new string[] { d }, StringSplitOptions.None);
            return n <= parts.Length ? parts[n - 1] : "";
        }

        /// <summary>
        /// Unicode code point of a value's first character; 0 when empty.
        /// </summary>
        static public int AscW(object value)
        {
            string s = Convert.ToString(value);
            return string.IsNullOrEmpty(s) ? 0 : s[0];
        }
    }
}
