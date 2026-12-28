

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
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
			for (int i = 0; i < _Args.Length; i++)
				argResults[i] = await _Args[i].Evaluate(rpt, row).ConfigureAwait(false);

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
			return InvokeCompiledCode(inst, argResults);
		}

		[UnconditionalSuppressMessage("Trimming", "IL2026",
			Justification = "Only reached with an instance compiled at runtime from the report's <Code> element, which is itself a non-trimmable, non-AOT path (Code.GetAssembly).")]
		[UnconditionalSuppressMessage("Trimming", "IL2075",
			Justification = "Same instance as above: a type created by the runtime VB compiler.")]
		[UnconditionalSuppressMessage("Trimming", "IL2072",
			Justification = "Same instance as above: a type created by the runtime VB compiler.")]
		object InvokeCompiledCode(object inst, object[] argResults)
		{
			Type theClassType = inst.GetType();
			var candidates = new List<(MethodInfo Method, int Score, object[] Args)>();
			foreach (MethodInfo m in theClassType.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
			{
				if (!string.Equals(m.Name, _Func, StringComparison.OrdinalIgnoreCase) || m.ContainsGenericParameters)
					continue;
				if (TryBind(m, argResults, out object[] bound, out int score))
					candidates.Add((m, score, bound));
			}
			candidates.Sort((a, b) =>
			{
				int byScore = b.Score.CompareTo(a.Score);
				return byScore != 0 ? byScore : a.Method.MetadataToken.CompareTo(b.Method.MetadataToken);
			});
			Exception last = null;
			foreach (var candidate in candidates)
			{
				try
				{
					return candidate.Method.Invoke(inst, candidate.Args);
				}
				catch (TargetInvocationException tie)
				{
					throw tie.InnerException ?? tie;
				}
				catch (Exception ex) when (ex is ArgumentException || ex is InvalidCastException || ex is FormatException || ex is OverflowException)
				{
					last = ex;
				}
			}
			if (last != null)
				throw last;
			throw new Exception(string.Format(Strings.FunctionCode_Error_MethodNotFound, _Func));
		}

		static bool TryBind(MethodInfo method, object[] values, out object[] invokeArgs, out int score)
		{
			invokeArgs = null;
			score = 0;
			ParameterInfo[] ps = method.GetParameters();
			bool hasVarArgs = ps.Length > 0 && ps[ps.Length - 1].IsDefined(typeof(ParamArrayAttribute), false);
			int fixedCount = hasVarArgs ? ps.Length - 1 : ps.Length;
			int required = 0;
			for (int i = 0; i < fixedCount; i++)
				if (!ps[i].IsOptional && !ps[i].HasDefaultValue)
					required++;
			if (values.Length < required || (!hasVarArgs && values.Length > ps.Length))
				return false;
			invokeArgs = new object[ps.Length];
			if (hasVarArgs)
			{
				if (values.Length == fixedCount + 1 && values[fixedCount] is Array direct && ps[ps.Length - 1].ParameterType.IsInstanceOfType(direct))
				{
					invokeArgs[ps.Length - 1] = direct;
				}
				else
				{
					Type elementType = ps[ps.Length - 1].ParameterType.GetElementType() ?? typeof(object);
					int varCount = Math.Max(0, values.Length - fixedCount);
					Array array = Array.CreateInstance(elementType, varCount);
					for (int i = 0; i < varCount; i++)
					{
						if (!TryConvert(values[fixedCount + i], elementType, out object item, out int itemScore))
							return false;
						array.SetValue(item, i);
						score += itemScore;
					}
					invokeArgs[ps.Length - 1] = array;
				}
			}
			for (int i = 0; i < fixedCount; i++)
			{
				if (i < values.Length)
				{
					if (!TryConvert(values[i], ps[i].ParameterType, out object converted, out int argScore))
						return false;
					invokeArgs[i] = converted;
					score += argScore;
				}
				else if (ps[i].IsOptional || ps[i].HasDefaultValue)
					invokeArgs[i] = DefaultArgument(ps[i]);
				else
					return false;
			}
			if (hasVarArgs || values.Length < ps.Length)
				score--;
			return true;
		}

		static object DefaultArgument(ParameterInfo p)
		{
			if (p.HasDefaultValue)
			{
				object dv = p.DefaultValue;
				if (dv != DBNull.Value && dv != Missing.Value)
					return dv;
			}
			Type target = Nullable.GetUnderlyingType(p.ParameterType) ?? p.ParameterType;
			return target.IsValueType ? Activator.CreateInstance(target) : null;
		}

		static bool TryConvert(object value, Type parameterType, out object converted, out int score)
		{
			converted = null;
			score = 0;
			Type underlying = Nullable.GetUnderlyingType(parameterType);
			Type target = underlying ?? parameterType;
			if (value == null || value is DBNull)
			{
				if (parameterType == typeof(object))
				{
					score = 1;
					return true;
				}
				if (underlying != null || !target.IsValueType)
				{
					score = 2;
					return true;
				}
				converted = Activator.CreateInstance(target);
				score = 1;
				return true;
			}
			Type actual = value.GetType();
			if (actual == parameterType || actual == target)
			{
				converted = value;
				score = 5;
				return true;
			}
			if (parameterType.IsAssignableFrom(actual))
			{
				converted = value;
				score = parameterType == typeof(object) ? 1 : 4;
				return true;
			}
			if (target == typeof(object))
			{
				converted = value;
				score = 1;
				return true;
			}
			if (target == typeof(string))
			{
				converted = value is IFormattable formattable
					? formattable.ToString(null, CultureInfo.InvariantCulture)
					: value.ToString();
				score = 2;
				return true;
			}
			if (target.IsEnum)
			{
				try
				{
					converted = value is string enumText
						? Enum.Parse(target, enumText, true)
						: Enum.ToObject(target, Convert.ChangeType(value, Enum.GetUnderlyingType(target), CultureInfo.InvariantCulture));
					score = 2;
					return true;
				}
				catch { }
			}
			if (value is string s)
			{
				if (target == typeof(bool) && bool.TryParse(s, out bool b))
				{
					converted = b;
					score = 2;
					return true;
				}
				if (target == typeof(char) && s.Length > 0)
				{
					converted = s[0];
					score = 2;
					return true;
				}
				if (target == typeof(DateTime) && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt))
				{
					converted = dt;
					score = 2;
					return true;
				}
				if (XmlUtil.IsNumericType(target) && decimal.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal dec))
				{
					try
					{
						converted = Convert.ChangeType(dec, target, CultureInfo.InvariantCulture);
						score = 2;
						return true;
					}
					catch { }
				}
			}
			if (value is IConvertible && typeof(IConvertible).IsAssignableFrom(target))
			{
				try
				{
					converted = Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
					score = 2;
					return true;
				}
				catch { }
			}
			return false;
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
