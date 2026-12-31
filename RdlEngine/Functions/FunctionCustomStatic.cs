
using System;
using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Majorsilence.Reporting.RdlEngine.Resources;


namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// Process a custom static method invokation.
	/// </summary>
	[Serializable]
	internal class FunctionCustomStatic : IExpr
	{
		string _Cls;		// class name
		string _Func;		// function/operator
		IExpr[] _Args;		// arguments 
		CodeModules _Cm;		// the loaded assemblies
		TypeCode _ReturnTypeCode;	// the return type
		Type[] _ArgTypes;	// argument types

		/// <summary>
		/// passed class name, function name, and args for evaluation
		/// </summary>
		public FunctionCustomStatic(CodeModules cm, string c, string f, IExpr[] a, TypeCode type) 
		{
			_Cls = c;
			_Func = f;
			_Args = a;
			_Cm = cm;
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
			// get the results
			object[] argResults = new object[_Args.Length];
			int i=0;
			bool bUseArg=true;
			foreach(IExpr a  in _Args)
			{
				argResults[i] = await a.Evaluate(rpt, row).ConfigureAwait(false);
				if (argResults[i] != null && argResults[i].GetType() != _ArgTypes[i])
					bUseArg = false;
				i++;
			}
			// we build the arguments based on the type
			Type[] argTypes = bUseArg? _ArgTypes: Type.GetTypeArray(argResults);

			// Get ready to call the function
			MethodInfo mInfo = ResolveMethod(argTypes, out Type? theClassType);
			object[] invokeArgs = argResults;
            if (mInfo == null)
            {
                mInfo = ResolveCompatibleMethod(argResults, out theClassType);
                if (mInfo != null)
                    invokeArgs = XmlUtil.ConvertArguments(argResults, mInfo.GetParameters());
            }
            if (mInfo == null)
            {
                throw new Exception(string.Format(Strings.FunctionCustomStatic_Error_MethodNotFoundInClass, _Func, _Cls));
            }

            Object returnVal = mInfo.Invoke(theClassType, invokeArgs);

			return returnVal;
		}

		[UnconditionalSuppressMessage("Trimming", "IL2072",
			Justification = "Registered types are annotated for reflection; CodeModules types are guarded by RuntimeFeature.IsDynamicCodeSupported.")]
		MethodInfo? ResolveCompatibleMethod(object[] argResults, out Type? theClassType)
		{
			if (_Cm == null)
			{
				Type? registered = RdlEngineConfig.GetRegisteredType(_Cls);
				theClassType = registered;
				return registered == null ? null : XmlUtil.GetCompatibleMethod(registered, _Func, argResults);
			}

			if (!RuntimeFeature.IsDynamicCodeSupported)
				throw new PlatformNotSupportedException(
					"Classes loaded from <CodeModules> are not supported under Native AOT. Register the class with RdlEngineConfig.RegisterType instead.");
			return ResolveFromCodeModulesCompatible(argResults, out theClassType);
		}

		[RequiresDynamicCode("Classes in loaded CodeModules are resolved at runtime; not AOT-compatible")]
		[RequiresUnreferencedCode("Type members may be removed by the trimmer")]
		MethodInfo? ResolveFromCodeModulesCompatible(object[] argResults, out Type? theClassType)
		{
			theClassType = _Cm![_Cls];
			return XmlUtil.GetCompatibleMethod(theClassType, _Func, argResults);
		}

		// A class registered with RdlEngineConfig.RegisterType carries the trimmer annotation, so it
		// is reflected over without warnings. Classes that come from <CodeModules> are loaded from
		// assemblies at runtime, which is not possible under Native AOT.
		[UnconditionalSuppressMessage("Trimming", "IL2026",
			Justification = "CodeModules classes are only reachable when the report declares <CodeModules>, which already requires an assembly load that is flagged where it happens; the registered-type path above is trim-safe.")]
		[UnconditionalSuppressMessage("AOT", "IL3050",
			Justification = "Guarded by RuntimeFeature.IsDynamicCodeSupported; the analyzer only recognises that guard when targeting net9.0 or later.")]
		MethodInfo? ResolveMethod(Type[] argTypes, out Type? theClassType)
		{
			if (_Cm == null)
			{
				Type? registered = RdlEngineConfig.GetRegisteredType(_Cls);
				theClassType = registered;
				return registered == null ? null : XmlUtil.GetMethod(registered, _Func, argTypes);
			}

			if (!RuntimeFeature.IsDynamicCodeSupported)
				throw new PlatformNotSupportedException(
					"Classes loaded from <CodeModules> are not supported under Native AOT. Register the class with RdlEngineConfig.RegisterType instead.");
			return ResolveFromCodeModules(argTypes, out theClassType);
		}

		[RequiresDynamicCode("Classes in loaded CodeModules are resolved at runtime; not AOT-compatible")]
		[RequiresUnreferencedCode("Type members may be removed by the trimmer")]
		MethodInfo? ResolveFromCodeModules(Type[] argTypes, out Type? theClassType)
		{
			theClassType = _Cm![_Cls];
			return XmlUtil.GetMethod(theClassType, _Func, argTypes);
		}

		public async Task<double> EvaluateDouble(Report rpt, Row row)
		{
			object result = await Evaluate(rpt, row).ConfigureAwait(false);
			if (result is string text)
				return NumericText.ParseDouble(text, await NumericText.GetCulture(rpt, row).ConfigureAwait(false));
			return Convert.ToDouble(result);
		}
		
		public async Task<decimal> EvaluateDecimal(Report rpt, Row row)
		{
			object result = await Evaluate(rpt, row).ConfigureAwait(false);
			if (result is string text)
				return NumericText.ParseDecimal(text, await NumericText.GetCulture(rpt, row).ConfigureAwait(false));
			return Convert.ToDecimal(result);
		}

        public async Task<int> EvaluateInt32(Report rpt, Row row)
        {
            object result = await Evaluate(rpt, row).ConfigureAwait(false);
            if (result is string text)
                return NumericText.ParseInt32(text, await NumericText.GetCulture(rpt, row).ConfigureAwait(false));
            return Convert.ToInt32(result);
        }

		public async Task<string> EvaluateString(Report rpt, Row row)
		{
			object result = await Evaluate(rpt, row).ConfigureAwait(false);
			return await ValueText.ToString(result, rpt, row).ConfigureAwait(false);
		}

		public async Task<DateTime> EvaluateDateTime(Report rpt, Row row)
		{
			return Convert.ToDateTime(await Evaluate(rpt, row).ConfigureAwait(false));
		}


		public async Task<bool> EvaluateBoolean(Report rpt, Row row)
		{
			return Convert.ToBoolean(await Evaluate(rpt, row).ConfigureAwait(false));
		}

		public string Cls
		{
			get { return  _Cls; }
			set {  _Cls = value; }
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
