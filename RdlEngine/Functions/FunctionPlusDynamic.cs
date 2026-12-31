using System;
using System.Collections;
using System.Globalization;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
    /// <summary>
    /// Runtime + for operands whose type is only known when the report evaluates: two runtime
    /// strings concatenate, anything else adds numerically.
    /// </summary>
    [Serializable]
    internal class FunctionPlusDynamic : IExpr
    {
        private readonly IExpr _lhs;
        private readonly IExpr _rhs;

        public FunctionPlusDynamic(IExpr lhs, IExpr rhs)
        {
            _lhs = lhs;
            _rhs = rhs;
        }

        public TypeCode GetTypeCode() => TypeCode.Object;

        public Task<bool> IsConstant() => Task.FromResult(false);

        public async Task<IExpr> ConstantOptimization()
        {
            await _lhs.ConstantOptimization().ConfigureAwait(false);
            await _rhs.ConstantOptimization().ConfigureAwait(false);
            return this;
        }

        public async Task<object> Evaluate(Report rpt, Row row)
        {
            object left = await _lhs.Evaluate(rpt, row).ConfigureAwait(false);
            object right = await _rhs.Evaluate(rpt, row).ConfigureAwait(false);
            if (left is string ls && right is string rs)
                return ls + rs;

            // A non-primitive object (RunningValue's list, for example) has no numeric value;
            // the string form of each operand is what + joins.
            if (IsNonPrimitive(left) || IsNonPrimitive(right))
                return await TextOf(left, rpt, row).ConfigureAwait(false)
                    + await TextOf(right, rpt, row).ConfigureAwait(false);

            CultureInfo culture = await NumericText.GetCulture(rpt, row).ConfigureAwait(false);
            try
            {
                if (left is decimal || right is decimal)
                    return ToDecimal(left, culture) + ToDecimal(right, culture);
                return ToDouble(left, culture) + ToDouble(right, culture);
            }
            catch (Exception ex) when (ex is FormatException || ex is InvalidCastException)
            {
                return await TextOf(left, rpt, row).ConfigureAwait(false)
                    + await TextOf(right, rpt, row).ConfigureAwait(false);
            }
        }

        // Convert values already evaluated: re-evaluating an operand here called a side-effecting
        // function twice. A running list still becomes the same joined text as EvaluateString.
        private static async Task<string> TextOf(object value, Report rpt, Row row)
        {
            if (value is IEnumerable && value is not string)
                return VBFunctions.Join(value, "");
            return await ValueText.ToString(value, rpt, row).ConfigureAwait(false);
        }

        private static bool IsNonPrimitive(object value)
        {
            return value != null && value is not DBNull && value is not IConvertible;
        }

        private static double ToDouble(object value, CultureInfo culture)
        {
            if (value == null || value is DBNull)
                return 0d;
            if (value is string s)
                return NumericText.ParseDouble(s, culture);
            return Convert.ToDouble(value, culture);
        }

        private static decimal ToDecimal(object value, CultureInfo culture)
        {
            if (value == null || value is DBNull)
                return 0m;
            if (value is string s)
                return NumericText.ParseDecimal(s, culture);
            return Convert.ToDecimal(value, culture);
        }

        public async Task<bool> EvaluateBoolean(Report rpt, Row row)
            => Convert.ToBoolean(await Evaluate(rpt, row).ConfigureAwait(false), CultureInfo.CurrentCulture);

        public async Task<double> EvaluateDouble(Report rpt, Row row)
            => Convert.ToDouble(await Evaluate(rpt, row).ConfigureAwait(false), CultureInfo.CurrentCulture);

        public async Task<decimal> EvaluateDecimal(Report rpt, Row row)
            => Convert.ToDecimal(await Evaluate(rpt, row).ConfigureAwait(false), CultureInfo.CurrentCulture);

        public async Task<int> EvaluateInt32(Report rpt, Row row)
            => Convert.ToInt32(await Evaluate(rpt, row).ConfigureAwait(false), CultureInfo.CurrentCulture);

        public async Task<string> EvaluateString(Report rpt, Row row)
            => await ValueText.ToString(await Evaluate(rpt, row).ConfigureAwait(false), rpt, row).ConfigureAwait(false);

        public async Task<DateTime> EvaluateDateTime(Report rpt, Row row)
            => Convert.ToDateTime(await Evaluate(rpt, row).ConfigureAwait(false), CultureInfo.CurrentCulture);
    }
}
