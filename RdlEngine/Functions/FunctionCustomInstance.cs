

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
	/// Process a custom instance method request.
	/// </summary>
	[Serializable]
	internal class FunctionCustomInstance : IExpr
	{
		string _Cls;		// class name
		string _Func;		// function/operator
		IExpr[] _Args;		// arguments 
		ReportClass _Rc;	// ReportClass
		TypeCode _ReturnTypeCode;	// the return type
		Type[] _ArgTypes;	// argument types

		/// <summary>
		/// passed ReportClass, function name, and args for evaluation
		/// </summary>
		public FunctionCustomInstance(ReportClass rc, string f, IExpr[] a, TypeCode type) 
		{
			_Cls = null;
			_Func = f;
			_Args = a;
			_Rc = rc;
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
			// we build the arguments based on the type
			Type[] argTypes = bUseArg || bNull? _ArgTypes: Type.GetTypeArray(argResults);

			// Get ready to call the function
			object inst = _Rc.Instance(rpt);
			MethodInfo mInfo = ResolveMethod(inst, argTypes);
			object[] invokeArgs = argResults;
            if (mInfo == null)
            {
                mInfo = ResolveCompatibleMethod(inst, argResults);
                if (mInfo != null)
                    invokeArgs = XmlUtil.ConvertArguments(argResults, mInfo.GetParameters());
            }
            if (mInfo == null)
            {
                throw new Exception(string.Format(Strings.FunctionCustomInstance_Error_MethodNotFoundInClass, _Func, _Cls));
            }

            object returnVal = mInfo.Invoke(inst, invokeArgs);

			return returnVal;
		}

		[UnconditionalSuppressMessage("Trimming", "IL2072",
			Justification = "Registered types are annotated for reflection; other instance types are guarded by RuntimeFeature.IsDynamicCodeSupported.")]
		MethodInfo? ResolveCompatibleMethod(object inst, object[] argResults)
		{
			Type? registered = _Rc.ClassName == null ? null : RdlEngineConfig.GetRegisteredType(_Rc.ClassName);
			if (registered != null)
				return XmlUtil.GetCompatibleMethod(registered, _Func, argResults);

			if (!RuntimeFeature.IsDynamicCodeSupported)
				throw new PlatformNotSupportedException(
					"Instance class '" + _Rc.ClassName + "' is not registered. Under Native AOT call RdlEngineConfig.RegisterType for it as well as RegisterInstanceFactory.");
			return ResolveFromInstanceTypeCompatible(inst, argResults);
		}

		[RequiresDynamicCode("Reflects over an unregistered instance type; not AOT-compatible")]
		[RequiresUnreferencedCode("Type members may be removed by the trimmer")]
		MethodInfo? ResolveFromInstanceTypeCompatible(object inst, object[] argResults)
			=> XmlUtil.GetCompatibleMethod(inst.GetType(), _Func, argResults);

		// A class registered with RdlEngineConfig.RegisterType carries the trimmer annotation, so it
		// is reflected over without warnings. Any other instance type has to be inspected through
		// inst.GetType(), whose members the trimmer may have removed.
		[UnconditionalSuppressMessage("Trimming", "IL2026",
			Justification = "Unregistered instance types only occur for classes loaded from <CodeModules> or created by an unannotated factory; the registered-type path is trim-safe and the fallback is guarded by IsDynamicCodeSupported.")]
		[UnconditionalSuppressMessage("AOT", "IL3050",
			Justification = "Guarded by RuntimeFeature.IsDynamicCodeSupported; the analyzer only recognises that guard when targeting net9.0 or later.")]
		MethodInfo? ResolveMethod(object inst, Type[] argTypes)
		{
			Type? registered = _Rc.ClassName == null ? null : RdlEngineConfig.GetRegisteredType(_Rc.ClassName);
			if (registered != null)
				return XmlUtil.GetMethod(registered, _Func, argTypes);

			if (!RuntimeFeature.IsDynamicCodeSupported)
				throw new PlatformNotSupportedException(
					"Instance class '" + _Rc.ClassName + "' is not registered. Under Native AOT call RdlEngineConfig.RegisterType for it as well as RegisterInstanceFactory.");
			return ResolveFromInstanceType(inst, argTypes);
		}

		[RequiresDynamicCode("Reflects over an unregistered instance type; not AOT-compatible")]
		[RequiresUnreferencedCode("Type members may be removed by the trimmer")]
		MethodInfo? ResolveFromInstanceType(object inst, Type[] argTypes)
			=> XmlUtil.GetMethod(inst.GetType(), _Func, argTypes);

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

#if DEBUG
	internal class TestFunction		// for testing CodeModules, Classes, and the Function class
	{
		int counter=0;
		public TestFunction()		
		{
			counter=0;
		}

		public int count()
		{
			return counter++;
		}
		
		public int count(string s)
		{
			counter++;
			return Convert.ToInt32(s) + counter; 
		}

		static public double sqrt(double x)
		{
			return Math.Sqrt(x);
		}
	}
#endif

}
