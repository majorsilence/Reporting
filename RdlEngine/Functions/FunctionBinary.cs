
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;


namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// Binary operator
	/// </summary>
	[Serializable]
	internal abstract class FunctionBinary
	{
		public IExpr _lhs;			// lhs 
		public IExpr _rhs;			// rhs

		/// <summary>
		/// Arbitrary binary operater; might be a
		/// </summary>
		public FunctionBinary() 
		{
			_lhs = null;
			_rhs = null;
		}

		public FunctionBinary(IExpr l, IExpr r) 
		{
			_lhs = l;
			_rhs = r;
		}

		public async Task<bool> IsConstant()
		{
			if (await _lhs.IsConstant().ConfigureAwait(false))
				return await _rhs.IsConstant().ConfigureAwait(false);

			return false;
		}

		// Visual Basic's relational comparisons treat Nothing as the other side's default value:
		// Nothing equals "", 0 and False. Filters keep using Filter.ApplyCompare unchanged.
		protected static bool IsNothingValue(object o)
		{
			return o == null || ReferenceEquals(o, Expression.NestedErrorValue)
				|| o is DBNull || (o is double d && double.IsNaN(d));
		}

		private static object DefaultOf(object o)
		{
			if (IsNothingValue(o))
				return null;
			if (o is string) return "";
			if (o is char) return '\0';
			if (o is bool) return false;
			if (o is DateTime) return default(DateTime);
			if (o is byte) return (byte)0;
			if (o is sbyte) return (sbyte)0;
			if (o is short) return (short)0;
			if (o is ushort) return (ushort)0;
			if (o is int) return 0;
			if (o is uint) return 0u;
			if (o is long) return 0L;
			if (o is ulong) return 0UL;
			if (o is float) return 0f;
			if (o is double) return 0d;
			if (o is decimal) return 0m;
			return "";
		}

		protected static int RelopCompare(TypeCode tc, object left, object right)
		{
			if (IsNothingValue(left))
				left = DefaultOf(right);
			if (IsNothingValue(right))
				right = DefaultOf(left);
			if (IsNothingValue(left))
				left = null;
			if (IsNothingValue(right))
				right = null;
			return Filter.ApplyCompare(tc, left, right);
		}

//		virtual public bool EvaluateBoolean(Report rpt, Row row)
//		{
//			return false;
//		}

		public IExpr Lhs
		{
			get { return  _lhs; }
			set {  _lhs = value; }
		}

		public IExpr Rhs
		{
			get { return  _rhs; }
			set {  _rhs = value; }
		}
	}
}
