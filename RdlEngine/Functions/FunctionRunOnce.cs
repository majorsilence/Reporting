using System;
using System.Globalization;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
    /// <summary>
    /// Evaluates one rich-text run's expression once per textbox and row, so the plain Value and
    /// the HtmlValue that are built from the same runs see the same snapshot.
    /// </summary>
    [Serializable]
    internal class FunctionRunOnce : IExpr
    {
        private readonly Textbox _owner;
        private readonly IExpr _index;
        private readonly IExpr _expr;

        public FunctionRunOnce(Textbox owner, IExpr index, IExpr expr)
        {
            _owner = owner;
            _index = index;
            _expr = expr;
        }

        private async Task<object> Get(Report rpt, Row row)
        {
            if (_owner == null || rpt == null)
                return await _expr.Evaluate(rpt, row).ConfigureAwait(false);

            int index = await _index.EvaluateInt32(rpt, row).ConfigureAwait(false);
            TextboxRuntime runtime = TextboxRuntime.GetTextboxRuntime(rpt, _owner);
            if (!ReferenceEquals(runtime.RunRow, row))
            {
                runtime.RunRow = row;
                runtime.RunValues.Clear();
            }
            if (!runtime.RunValues.TryGetValue(index, out object value))
            {
                value = await _expr.Evaluate(rpt, row).ConfigureAwait(false);
                runtime.RunValues[index] = value;
            }
            return value;
        }

        public TypeCode GetTypeCode() => _expr.GetTypeCode();

        public Task<bool> IsConstant() => Task.FromResult(false);

        public Task<IExpr> ConstantOptimization() => Task.FromResult<IExpr>(this);

        public async Task<object> Evaluate(Report rpt, Row row) => await Get(rpt, row).ConfigureAwait(false);

        public async Task<double> EvaluateDouble(Report rpt, Row row) =>
            Convert.ToDouble(await Get(rpt, row).ConfigureAwait(false), NumberFormatInfo.InvariantInfo);

        public async Task<decimal> EvaluateDecimal(Report rpt, Row row)
        {
            object value = await Get(rpt, row).ConfigureAwait(false);
            if (value is double d && double.IsNaN(d))
                return decimal.MinValue;
            return Convert.ToDecimal(value, NumberFormatInfo.InvariantInfo);
        }

        public async Task<int> EvaluateInt32(Report rpt, Row row) =>
            Convert.ToInt32(await Get(rpt, row).ConfigureAwait(false), NumberFormatInfo.InvariantInfo);

        public async Task<string> EvaluateString(Report rpt, Row row) =>
            Convert.ToString(await Get(rpt, row).ConfigureAwait(false));

        public async Task<DateTime> EvaluateDateTime(Report rpt, Row row) =>
            Convert.ToDateTime(await Get(rpt, row).ConfigureAwait(false));

        public async Task<bool> EvaluateBoolean(Report rpt, Row row) =>
            Convert.ToBoolean(await Get(rpt, row).ConfigureAwait(false));
    }
}
