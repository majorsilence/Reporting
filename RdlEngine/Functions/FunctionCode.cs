

using System;
using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using Majorsilence.Reporting.RdlEngine.Resources;
using Majorsilence.Reporting.Rdl;
using System.Threading.Tasks;


namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// Handles calling function in the Code element
	/// </summary>
	[Serializable]
	internal class FunctionCode : IExpr
	{
		string _Func;		// function/operator
		IExpr[] _Args;		// arguments 
		TypeCode _ReturnTypeCode;	// the return type
		Type[] _ArgTypes;	// argument types

		/// <summary>
		/// passed ReportClass, function name, and args for evaluation
		/// </summary>
		public FunctionCode(string f, IExpr[] a, TypeCode type) 
		{
			_Func = f;
			_Args = a;
			_ReturnTypeCode = type;

			_ArgTypes = new Type[a.Length];
			int i=0;
			foreach (IExpr ex in a)
			{
				_ArgTypes[i++] = XmlUtil.GetTypeFromTypeCode(ex.GetTypeCode());
			}

		}

		public TypeCode GetTypeCode()
		{
			return _ReturnTypeCode;
		}

		public Task<bool> IsConstant()
		{
			return Task.FromResult(false);		// Can't know what the function does
		}

		public async Task<IExpr> ConstantOptimization()
		{
			// Do constant optimization on all the arguments
			for (int i=0; i < _Args.GetLength(0); i++)
			{
				IExpr e = (IExpr)_Args[i];
				_Args[i] = await e.ConstantOptimization().ConfigureAwait(false);
			}

			// Can't assume that the function doesn't vary
			//   based on something other than the args e.g. Now()
			return this;
		}

		// Evaluate is for interpretation  (and is relatively slow)
		public async Task<object> Evaluate(Report rpt, Row row)
		{
			if (rpt == null || rpt.CodeInstance == null)
				return null;

			// get the results
			object[] argResults = new object[_Args.Length];
			int i=0;
			bool bUseArg=true;
            bool bNull = false;
			foreach(IExpr a  in _Args)
			{
				argResults[i] = await a.Evaluate(rpt, row).ConfigureAwait(false);
                if (argResults[i] == null)
                    bNull = true;
				else if (argResults[i].GetType() != _ArgTypes[i])
					bUseArg = false;
				i++;
			}
			Type[] argTypes = bUseArg || bNull? _ArgTypes: Type.GetTypeArray(argResults);

			// We can definitely optimize this by caching some info TODO

			// Get ready to call the function
			object inst = rpt.CodeInstance;

			// AOT path: delegate-dictionary registered via RdlEngineConfig.RegisterCodeProvider
			if (inst is RdlCodeFunctions rcf)
			{
				if (rcf.TryInvoke(_Func, argResults!, out var task))
					return await task.ConfigureAwait(false);
				throw new Exception(string.Format(Strings.FunctionCode_Error_MethodNotFound, _Func));
			}

			// Non-AOT path: reflection over the VBCodeProvider-compiled assembly. Such an instance
			// only exists when the VB source was compiled at runtime, which Native AOT cannot do
			// (Code.cs refuses to compile there), so this is unreachable under AOT.
			if (!RuntimeFeature.IsDynamicCodeSupported)
				throw new PlatformNotSupportedException(
					"The report's <Code> element was compiled at runtime, which Native AOT does not support. " +
					"Register a code provider with RdlEngineConfig.RegisterCodeProvider instead.");
			return InvokeCompiledCode(inst, argTypes, argResults);
		}

		[UnconditionalSuppressMessage("Trimming", "IL2026",
			Justification = "Only reached with an instance compiled at runtime from the report's <Code> element, which is itself a non-trimmable, non-AOT path (Code.GetAssembly).")]
		[UnconditionalSuppressMessage("Trimming", "IL2075",
			Justification = "Same instance as above: a type created by the runtime VB compiler.")]
		[UnconditionalSuppressMessage("Trimming", "IL2072",
			Justification = "Same instance as above: a type created by the runtime VB compiler.")]
		object InvokeCompiledCode(object inst, Type[] argTypes, object[] argResults)
		{
			Type theClassType = inst.GetType();
			MethodInfo mInfo = XmlUtil.GetCodeMethod(theClassType, _Func, argTypes);
			if (mInfo == null)
			{
				throw new Exception(string.Format(Strings.FunctionCode_Error_MethodNotFound, _Func));
			}
			ParameterInfo[] ps = mInfo.GetParameters();
			if (ps.Length > 0 && ps[ps.Length - 1].IsDefined(typeof(ParamArrayAttribute), false))
			{
				int fixedCount = ps.Length - 1;
				int varCount = Math.Max(0, argResults.Length - fixedCount);
				Type elementType = ps[ps.Length - 1].ParameterType.GetElementType() ?? typeof(object);
				Array array = Array.CreateInstance(elementType, varCount);
				for (int i = 0; i < varCount; i++)
					array.SetValue(ConvertArgument(argResults[fixedCount + i], elementType), i);
				object[] invokeArgs = new object[ps.Length];
				for (int i = 0; i < fixedCount; i++)
					invokeArgs[i] = ConvertArgument(argResults[i], ps[i].ParameterType);
				invokeArgs[fixedCount] = array;
				return mInfo.Invoke(inst, invokeArgs);
			}
			object[] converted = new object[argResults.Length];
			for (int i = 0; i < converted.Length; i++)
				converted[i] = ConvertArgument(argResults[i], ps[i].ParameterType);
			return mInfo.Invoke(inst, converted);
		}

		static object ConvertArgument(object value, Type parameterType)
		{
			if (value == null || parameterType.IsInstanceOfType(value))
				return value;
			Type target = Nullable.GetUnderlyingType(parameterType) ?? parameterType;
			if (target.IsInstanceOfType(value))
				return value;
			if (target == typeof(string))
				return value.ToString();
			if (value is IConvertible && typeof(IConvertible).IsAssignableFrom(target))
				return Convert.ChangeType(value, target, System.Globalization.CultureInfo.InvariantCulture);
			return value;
		}

		public async Task<double> EvaluateDouble(Report rpt, Row row)
		{
			return Convert.ToDouble(await Evaluate(rpt, row).ConfigureAwait(false));
		}
		
		public async Task<decimal> EvaluateDecimal(Report rpt, Row row)
		{
			return Convert.ToDecimal(await Evaluate(rpt, row).ConfigureAwait(false));
		}

        public async Task<int> EvaluateInt32(Report rpt, Row row)
        {
            return Convert.ToInt32(await Evaluate(rpt, row).ConfigureAwait(false));
        }

		public async Task<string> EvaluateString(Report rpt, Row row)
		{
			return Convert.ToString(await Evaluate(rpt, row).ConfigureAwait(false));
		}

		public async Task<DateTime> EvaluateDateTime(Report rpt, Row row)
		{
			return Convert.ToDateTime(await Evaluate(rpt, row).ConfigureAwait(false));
		}


		public async Task<bool> EvaluateBoolean(Report rpt, Row row)
		{
			return Convert.ToBoolean(await Evaluate(rpt, row).ConfigureAwait(false));
		}

		public string Func
		{
			get { return  _Func; }
			set {  _Func = value; }
		}

		public IExpr[] Args
		{
			get { return  _Args; }
			set {  _Args = value; }
		}
	}
}
