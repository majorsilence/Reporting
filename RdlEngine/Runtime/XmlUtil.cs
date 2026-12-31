

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Xml;
using System.Xml.Xsl;
using System.Text;
using System.IO;
using System.Drawing;   // Color, and its ColorTranslator: Majorsilence.Forms.Drawing deliberately
                        // does not reimplement the System.Drawing.Primitives value types
using ColorTranslator = Majorsilence.Forms.Drawing.ColorTranslator;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// Some utility classes consisting entirely of static routines.
	///</summary>
	public sealed class XmlUtil
	{
		static internal bool Boolean(string tf, ReportLog rl)
		{
			string low_tf = tf.ToLower();
			if (low_tf.CompareTo("true") == 0)
				return true;
			if (low_tf.CompareTo("false") == 0)
				return false;
			rl.LogError(4, "Unknown True/False value '" + tf + "'.  False assumed.");
			return false;
		}
		
		static internal Color ColorFromHtml(string sc, Color dc)
		{
			return ColorFromHtml(sc, dc, null);
		}

		static internal Color ColorFromHtml(string sc, Color dc, Report rpt)
		{
			Color c;
			if (TryColorFromHtml(sc, out c))
				return c;

			// Reports written in British English say LightGrey, and the CLR knows only
			// LightGray -- 180 times in a single real-world report. Worth trying before
			// giving up, because the failure is ugly: the name resolves to nothing and the
			// renderers paint that as black, so a table row asking for LightGrey came out as
			// a black band with its own text lost inside it.
			string gray = GrayForGrey(sc);
			if (gray != null && TryColorFromHtml(gray, out c))
				return c;

			if (rpt != null)
				rpt.rl.LogError(4, string.Format("'{0}' is an invalid HTML color.", sc));
			return dc;
		}

		/// <summary>
		/// Whether a colour string names a colour, across both drawing back ends — which fail
		/// differently, and neither of them usefully. System.Drawing's translator throws on a
		/// name it does not know; the Majorsilence.Forms.Drawing one returns an unnamed, fully
		/// transparent colour, so the caller cannot tell a failed parse from a real colour.
		/// Both are failures and both have to be caught here, or a repair that works under one
		/// back end silently does nothing under the other.
		/// </summary>
		private static bool TryColorFromHtml(string sc, out Color c)
		{
			// No string is no colour. Both translators hand back Color.Empty for one rather
			// than throwing, which would otherwise be taken for a transparent colour.
			if (string.IsNullOrWhiteSpace(sc))
			{
				c = Color.Empty;
				return false;
			}

			try
			{
				c = ColorTranslator.FromHtml(sc);
			}
			catch
			{
				c = Color.Empty;
				return false;
			}

			return !NameFailedToResolve(c, sc);
		}

		/// <summary>
		/// ColorTranslator.FromHtml does not throw on an unrecognised colour NAME: it hands
		/// back an unnamed, fully transparent colour, so the catch above never fires and the
		/// caller cannot tell a failed parse from a real colour. This is that signature.
		/// <para>
		/// A '#' literal is taken at its word: #00FFFFFF is transparent on purpose and must
		/// not be second-guessed.
		/// </para>
		/// </summary>
		private static bool NameFailedToResolve(Color c, string sc)
		{
			return c.A == 0
				&& !c.IsKnownColor
				&& !string.IsNullOrWhiteSpace(sc)
				&& sc.TrimStart()[0] != '#';
		}

		/// <summary>The same name with the British spelling swapped, or null if it has none.</summary>
		private static string GrayForGrey(string sc)
		{
			// A colour expression that evaluates to nothing arrives here as null.
			if (sc == null)
				return null;
			int i = sc.IndexOf("grey", StringComparison.OrdinalIgnoreCase);
			return i < 0 ? null : sc.Substring(0, i) + "gray" + sc.Substring(i + 4);
		}

		static internal int Integer(string i)
		{
			return Convert.ToInt32(i);
		}

		/// <summary>
		/// Takes an arbritrary string and returns a string that can be embedded in an
		/// XML element.  For example, '&lt;' is changed to '&amp;lt;'
		/// </summary>
		/// <param name="s"></param>
		/// <returns></returns>
		static public string XmlAnsi(string s)
		{
			// most text needs no change at all, and then it is returned as it is
			int firstChange = 0;
			while (firstChange < s.Length && s[firstChange] <= 127 && s[firstChange] != '<' && s[firstChange] != '&')
				firstChange++;
			if (firstChange == s.Length)
				return s;

			StringBuilder rs = new StringBuilder(s.Length + 16);
			rs.Append(s, 0, firstChange);

			for (int i = firstChange; i < s.Length; i++)
			{
				char c = s[i];
				if (c == '<')
					rs.Append("&lt;");
				else if (c == '&')
					rs.Append("&amp;");
				else if ((int) c <= 127)	// in ANSI range
					rs.Append(c);
				else
					rs.Append("&#").Append((int) c).Append(';');
			}

			return rs.ToString();
		}
        /// <summary>
        /// Takes an arbritrary string and returns a string that can be handles unicode
        /// </summary>
        /// <param name="s"></param>
        /// <returns></returns>
        static public string HtmlAnsi(string s)
        {
            // most text needs no change at all, and then it is returned as it is
            int firstChange = 0;
            while (firstChange < s.Length && s[firstChange] <= 127)
                firstChange++;
            if (firstChange == s.Length)
                return s;

            StringBuilder rs = new StringBuilder(s.Length + 16);
            rs.Append(s, 0, firstChange);

            for (int i = firstChange; i < s.Length; i++)
            {
                char c = s[i];
                if ((int)c <= 127)	// in ANSI range
                    rs.Append(c);
                else
                    rs.Append("&#").Append((int)c).Append(';');
            }

            return rs.ToString();
        }

		[UnconditionalSuppressMessage("AOT", "IL3050",
			Justification = "Guarded by RuntimeFeature.IsDynamicCodeSupported; the analyzer only recognises that guard when targeting net9.0 or later.")]
		static internal void XslTrans(string xslFile, string inXml, Stream outResult)
		{
			XmlDocument xDoc = new XmlDocument();
			xDoc.LoadXml(inXml);

            if (!RuntimeFeature.IsDynamicCodeSupported)
                throw new PlatformNotSupportedException(
                    "XSLT data transforms compile the stylesheet to IL at runtime, which Native AOT does not support.");
            XslCompiledTransform xslt = new XslCompiledTransform();

			//Load the stylesheet.
			xslt.Load(xslFile);

			xslt.Transform(xDoc,null,outResult);
           
			return;
		}

		static internal string EscapeXmlAttribute(string s)
		{
			string result;

			result = s.Replace("'", "&#39;");

			return result;
		}
		/// <summary>
		/// Loads assembly from file; tries up to 3 time; load with name, load from BaseDirectory,
		/// and load from BaseDirectory concatenated with Relative directory.
		/// </summary>
		/// <param name="s"></param>
		/// <returns></returns>
		// The one place a report- or config-named assembly is loaded (<CodeModules>, config-file data
		// providers, custom report items, compression). That is impossible under Native AOT, so it
		// fails there with a clear message; AOT apps register what they need instead
		// (RdlEngineConfig.RegisterType / RegisterInstanceFactory / RegisterCustomReportItem).
		[UnconditionalSuppressMessage("Trimming", "IL2026",
			Justification = "Loading an assembly by path is dynamic by nature: the app owns preserving what the loaded assembly needs, and under Native AOT this throws before loading.")]
		static internal Assembly AssemblyLoadFrom(string s)
		{
			if (!RuntimeFeature.IsDynamicCodeSupported)
				throw new PlatformNotSupportedException(
					"Loading the assembly '" + s + "' at runtime is not supported under Native AOT. " +
					"Register the types the report uses with RdlEngineConfig.RegisterType, RegisterInstanceFactory " +
					"or RegisterCustomReportItem instead of naming a <CodeModule>.");
			Assembly ra=null;
			try
			{	// try 1) loading just from name
                if (System.IO.File.Exists(s))
                {
                    ra = Assembly.LoadFrom(s);
                }
                else
                {
                    string path = System.IO.Path.Combine(RdlEngineConfig.DirectoryLoadedFrom, s);
                    ra = Assembly.LoadFrom(path);
                }
			}
			catch
			{	// try 2) loading from the various directories available
                string d0 = RdlEngineConfig.DirectoryLoadedFrom;
                string d1 = AppDomain.CurrentDomain.BaseDirectory;
                string d2 = AppDomain.CurrentDomain.RelativeSearchPath;
                if (d2 == null || d2 == string.Empty)
                    ra = AssemblyLoadFromPvt(Path.GetFileName(s), d0, d1);
                else
                    ra = AssemblyLoadFromPvt(Path.GetFileName(s), d0, d1, d2);
			}

			return ra;
		}

        [UnconditionalSuppressMessage("Trimming", "IL2026",
            Justification = "Only called from AssemblyLoadFrom, which throws before this under Native AOT.")]
        [UnconditionalSuppressMessage("SingleFile", "IL3002",
            Justification = "Only called from AssemblyLoadFrom, which throws before this under Native AOT; Module.Name is only used to match an already loaded assembly by file name.")]
        static Assembly AssemblyLoadFromPvt(string file, params string[] dir)
        {
            Assembly ra = null;
            // EBN: check if the assembly is already loaded
            foreach (Assembly loadedAssembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (loadedAssembly.ManifestModule.Name == file)
                {
                    ra = loadedAssembly;
                    return ra;
                }
            }


            for (int i = 0; i < dir.Length; i++)
            {
                if (dir[i] == null)
                    continue;

                string f = dir[i] + file;
                try
                {
                    ra = Assembly.LoadFile(f);
                    if (ra != null)             // don't really need this as call will throw exception when it fails
                        break;
                }
                catch 
                {
                    if (i + 1 == dir.Length)
                    {  // on last try just plain load of the file
                        ra = Assembly.Load(file);
                    }
                }
            }
            return ra;
        }

        // Base-type walk: the trimmer keeps inherited public methods of a type annotated with
        // PublicMethods, so BaseType.GetMethod is covered by the annotation on 't'.
        [UnconditionalSuppressMessage("Trimming", "IL2075",
            Justification = "Public methods of base types are preserved along with the annotated derived type.")]
        [UnconditionalSuppressMessage("Trimming", "IL2070",
            Justification = "Every lookup here uses BindingFlags.Public only; the analyzer asks for NonPublicMethods because of the IgnoreCase flag.")]
        static internal MethodInfo GetMethod(
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] Type t,
            string method, Type[] argTypes)
        {
            if (t == null || method == null)
                return null;

			MethodInfo mInfo = t.GetMethod(method,
               BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static, null,       // TODO: use Laxbinder class
               argTypes, null);
            if (mInfo == null)
                mInfo = t.GetMethod(method, argTypes);  // be less specific and try again (Code VB functions don't always get caught?)
            if (mInfo == null)
            {
                // Try to find method in base classes --- fix thanks to jonh
                Type b = t.BaseType;
                while (b != null)
                {
                    //                    mInfo = b.GetMethod(method, argTypes);
                    mInfo = b.GetMethod(method,
                        BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly,
                        null, argTypes, null);
                    if (mInfo != null)
                        break;
                    b = b.BaseType;
                }
            }
			return mInfo;
		}

		// A Code function called the way Visual Basic calls it: if the exact argument types do
		// not match, accept a public method whose name differs only in case and whose parameters
		// the arguments can convert to (for example integer literals passed to Decimal), with
		// optional arguments left out and a trailing ParamArray packed.
		static internal MethodInfo GetCodeMethod(Type t, string method, Type[] argTypes)
		{
			MethodInfo mInfo = GetMethod(t, method, argTypes);
			if (mInfo != null || t == null || method == null || argTypes == null)
				return mInfo;
			MethodInfo best = null;
			int bestScore = -1;
			foreach (MethodInfo m in t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
			{
				if (!string.Equals(m.Name, method, StringComparison.OrdinalIgnoreCase) || m.ContainsGenericParameters)
					continue;
				if (ScoreCodeMethod(m, argTypes, out int score) && score > bestScore)
				{
					best = m;
					bestScore = score;
				}
			}
			return best;
		}

		static bool ScoreCodeMethod(MethodInfo m, Type[] argTypes, out int score)
		{
			score = 0;
			ParameterInfo[] ps = m.GetParameters();
			bool hasVarArgs = ps.Length > 0 && ps[ps.Length - 1].IsDefined(typeof(ParamArrayAttribute), false);
			int fixedCount = hasVarArgs ? ps.Length - 1 : ps.Length;
			int required = 0;
			for (int i = 0; i < fixedCount; i++)
				if (!ps[i].IsOptional && !ps[i].HasDefaultValue)
					required++;
			if (argTypes.Length < required || (!hasVarArgs && argTypes.Length > ps.Length))
				return false;
			for (int i = 0; i < argTypes.Length; i++)
			{
				Type parameterType;
				if (hasVarArgs && i >= fixedCount)
					parameterType = ps[ps.Length - 1].ParameterType.GetElementType() ?? typeof(object);
				else if (i < ps.Length)
					parameterType = ps[i].ParameterType;
				else
					return false;
				if (!CanConvertArgument(argTypes[i], parameterType))
					return false;
				score += ExactScore(argTypes[i], parameterType);
			}
			if (hasVarArgs || argTypes.Length < ps.Length)
				score--;
			return true;
		}

		static int ExactScore(Type from, Type to)
		{
			from = Nullable.GetUnderlyingType(from) ?? from;
			Type target = Nullable.GetUnderlyingType(to) ?? to;
			if (from == target)
				return 5;
			if (target.IsAssignableFrom(from))
				return target == typeof(object) ? 1 : 3;
			return from == typeof(object) ? 2 : 1;
		}

		static bool CanConvertArgument(Type from, Type to)
		{
			if (from == null || to == null)
				return true;
			to = Nullable.GetUnderlyingType(to) ?? to;
			from = Nullable.GetUnderlyingType(from) ?? from;
			if (from == typeof(object) || to == typeof(object) || to.IsAssignableFrom(from) || to == from)
				return true;
			if (to == typeof(string))
				return true;
			if (to.IsEnum)
				return from == typeof(string) || IsNumericType(from);
			if (from == typeof(string))
				return to == typeof(DateTime) || to == typeof(bool) || to == typeof(char) || IsNumericType(to);
			return IsNumericType(from) && IsNumericType(to);
		}

		static internal bool IsNumericType(Type t)
		{
			switch (Type.GetTypeCode(t))
			{
				case TypeCode.SByte:
				case TypeCode.Byte:
				case TypeCode.Int16:
				case TypeCode.UInt16:
				case TypeCode.Int32:
				case TypeCode.UInt32:
				case TypeCode.Int64:
				case TypeCode.UInt64:
				case TypeCode.Single:
				case TypeCode.Double:
				case TypeCode.Decimal:
					return true;
				default:
					return false;
			}
		}

        static internal bool HasCompatibleMethod(
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] Type t,
            string method, int argCount)
        {
            if (t == null || method == null)
                return false;
            foreach (MethodInfo m in t.GetMethods(BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance))
            {
                if (string.Equals(m.Name, method, StringComparison.OrdinalIgnoreCase)
                    && m.GetParameters().Length == argCount)
                    return true;
            }
            return false;
        }

        // Finds a public method by name and argument count whose parameters accept the run-time
        // argument values, widening or converting them the way Visual Basic does. Used when a
        // parse-time argument type was Object (a mixed-type IIf, Switch or Choose).
        static internal MethodInfo GetCompatibleMethod(
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] Type t,
            string method, object[] args)
        {
            if (t == null || method == null)
                return null;
            MethodInfo loose = null;
            foreach (MethodInfo m in t.GetMethods(BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance))
            {
                if (!string.Equals(m.Name, method, StringComparison.OrdinalIgnoreCase))
                    continue;
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length != args.Length)
                    continue;
                bool assignable = true;
                bool compatible = true;
                for (int i = 0; i < ps.Length; i++)
                {
                    object a = args[i];
                    if (a == null)
                    {
                        assignable = false;
                        continue;
                    }
                    Type pt = ps[i].ParameterType;
                    Type underlying = Nullable.GetUnderlyingType(pt) ?? pt;
                    if (pt.IsInstanceOfType(a) || underlying.IsInstanceOfType(a))
                        continue;
                    assignable = false;
                    if (!CanConvert(a.GetType(), underlying))
                    {
                        compatible = false;
                        break;
                    }
                }
                if (compatible && assignable)
                    return m;
                if (compatible && loose == null)
                    loose = m;
            }
            return loose;
        }

        private static bool CanConvert(Type from, Type to)
        {
            if (to == typeof(object))
                return true;
            if (to.IsEnum)
                return from == typeof(string) || IsNumericType(from);
            if (to == typeof(string) || to == typeof(DateTime))
                return typeof(IConvertible).IsAssignableFrom(from);
            if (to == typeof(decimal) || to.IsPrimitive)
                return typeof(IConvertible).IsAssignableFrom(from) && from != typeof(object);
            return false;
        }

        private static bool IsNumericType(Type t)
        {
            switch (Type.GetTypeCode(t))
            {
                case TypeCode.Byte:
                case TypeCode.SByte:
                case TypeCode.Int16:
                case TypeCode.UInt16:
                case TypeCode.Int32:
                case TypeCode.UInt32:
                case TypeCode.Int64:
                case TypeCode.UInt64:
                case TypeCode.Single:
                case TypeCode.Double:
                case TypeCode.Decimal:
                    return true;
                default:
                    return false;
            }
        }

        static internal object[] ConvertArguments(object[] args, ParameterInfo[] ps)
        {
            object[] converted = args;
            for (int i = 0; i < ps.Length; i++)
            {
                object a = args[i];
                if (a == null)
                    continue;
                Type pt = ps[i].ParameterType;
                if (pt.IsInstanceOfType(a))
                    continue;
                Type underlying = Nullable.GetUnderlyingType(pt) ?? pt;
                if (underlying.IsInstanceOfType(a))
                    continue;
                if (converted == args)
                    converted = (object[])args.Clone();
                if (underlying.IsEnum)
                    converted[i] = a is string s ? Enum.Parse(underlying, s, true) : Enum.ToObject(underlying, a);
                else
                    converted[i] = Convert.ChangeType(a, underlying, NumberFormatInfo.InvariantInfo);
            }
            return converted;
        }

        static internal Type GetTypeFromTypeCode(TypeCode tc)
		{
			return tc switch
			{
				TypeCode.Boolean  => typeof(bool),
				TypeCode.Byte     => typeof(byte),
				TypeCode.Char     => typeof(char),
				TypeCode.DateTime => typeof(DateTime),
				TypeCode.Decimal  => typeof(decimal),
				TypeCode.Double   => typeof(double),
				TypeCode.Int16    => typeof(short),
				TypeCode.Int32    => typeof(int),
				TypeCode.Int64    => typeof(long),
				TypeCode.Object   => typeof(object),
				TypeCode.SByte    => typeof(sbyte),
				TypeCode.Single   => typeof(float),
				TypeCode.String   => typeof(string),
				TypeCode.UInt16   => typeof(ushort),
				TypeCode.UInt32   => typeof(uint),
				TypeCode.UInt64   => typeof(ulong),
				_                 => typeof(object),
			};
		}
    
        static internal object GetConstFromTypeCode(TypeCode tc)
        {
            object t = null;
            switch (tc)
            {
                case TypeCode.Boolean:
                    t = (object)true;
                    break;
                case TypeCode.Byte:
                    t = (object) Byte.MinValue;
                    break;
                case TypeCode.Char:
                    t = (object)Char.MinValue;
                    break;
                case TypeCode.DateTime:
                    t = (object)DateTime.MinValue;
                    break;
                case TypeCode.Decimal:
                    t = (object)Decimal.MinValue;
                    break;
                case TypeCode.Double:
                    t = (object)Double.MinValue;
                    break;
                case TypeCode.Int16:
                    t = (object)Int16.MinValue;
                    break;
                case TypeCode.Int32:
                    t = (object)Int32.MinValue;
                    break;
                case TypeCode.Int64:
                    t = (object)Int64.MinValue;
                    break;
                case TypeCode.Object:
                    t = (object) "";
                    break;
                case TypeCode.SByte:
                    t = (object)SByte.MinValue;
                    break;
                case TypeCode.Single:
                    t = (object)Single.MinValue;
                    break;
                case TypeCode.String:
                    t = (object)"";
                    break;
                case TypeCode.UInt16:
                    t = (object)UInt16.MinValue;
                    break;
                case TypeCode.UInt32:
                    t = (object)UInt32.MinValue;
                    break;
                case TypeCode.UInt64:
                    t = (object)UInt64.MinValue;
                    break;
                default:
                    t = (object)"";
                    break;
            }
            return t;
        }

        internal static string XmlFileExists(string type)
        {
            if (!type.EndsWith("xml", StringComparison.InvariantCultureIgnoreCase))
                type += ".xml";

            string d0 = RdlEngineConfig.DirectoryLoadedFrom;
            string d1 = AppDomain.CurrentDomain.BaseDirectory;
            string d2 = AppDomain.CurrentDomain.RelativeSearchPath;
            return FileExistsFrom(type, d0, d1, d2);
		}
        
        static string FileExistsFrom(string file, params string[] dir)
        {
            for (int i = 0; i < dir.Length; i++)
            {
                if (dir[i] == null || dir[i] == string.Empty)
                    continue;

                string f = Path.Combine(dir[i], file);  // Issue #37
                if (File.Exists(f))
                    return f;
            }
            // ok check to see if we can load without any directory
            return File.Exists(file)? file: null;
        }
    }
}
