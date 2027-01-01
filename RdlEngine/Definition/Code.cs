//This file has been modified based on forum user suggestions.



using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Xml;
using System.Reflection;
using System.CodeDom;
using System.CodeDom.Compiler;
using Microsoft.VisualBasic;
using System.Text;
using System.IO;
using System.Threading;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// Code represents the Code report element. 
	///</summary>
	[Serializable]
	internal class Code : ReportLink
	{
		string _Source;			// The source code
		string _Classname;		// Class name of generated class
		Assembly _Assembly;		// the compiled assembly
		bool _HasRegisteredProvider;	// true when an RdlCodeFunctions factory is registered (AOT path)
		Func<Report, RdlCodeFunctions> _Factory;	// the factory to use; precompiled block, else the global provider

		[UnconditionalSuppressMessage("Trimming", "IL2026",
			Justification = "GetAssembly compiles VB source and loads the result from disk; it is only called when dynamic code is supported (never under Native AOT).")]
		[UnconditionalSuppressMessage("AOT", "IL3050",
			Justification = "Guarded by RuntimeFeature.IsDynamicCodeSupported; the analyzer only recognises that guard when targeting net9.0 or later.")]
		internal Code(ReportDefn r, ReportLink p, XmlNode xNode) : base(r, p)
		{
			_Source = xNode.InnerText;
			if (RdlEngineConfig.TryGetPrecompiledCode(_Source, out var precompiled))
			{
				_HasRegisteredProvider = true;
				_Factory = precompiled;
			}
			else if (RdlEngineConfig.TryLoadCompiledCode(_Source, out _Assembly))
				_Classname = ImageClass;
			else if (RdlEngineConfig.CodeProviderFactory != null)
			{
				_HasRegisteredProvider = true;
				_Factory = RdlEngineConfig.CodeProviderFactory;
			}
			else
			{
				try
				{
					if (!RuntimeFeature.IsDynamicCodeSupported)
						throw new PlatformNotSupportedException();
					_Assembly = GetAssembly();
				}
				catch (PlatformNotSupportedException)
				{
					// CodeDOM VB compilation only exists on .NET Framework. Surface a report
					// error rather than crashing the parse: callers can then refuse or degrade
					// per their own policy, and every other report keeps rendering.
					OwnerReport.rl.LogError(8,
						"The report's <Code> element requires VB.NET compilation, which is not " +
						"supported on this platform (code hash " + RdlCodeHash.Compute(_Source) + "); precompile it with " +
						"the RdlCodeGen build task, register a CodeProviderFactory or a code compiler (RdlEngineConfig.RegisterCodeCompiler; " +
						"the Majorsilence.Reporting.RoslynCode package supplies one), or remove the Code element.");
				}
			}
		}
		
		override internal Task FinalPass()
		{
			return Task.CompletedTask;
		}

		[RequiresDynamicCode("Compiles and loads VB source at runtime via VBCodeProvider; not AOT-compatible")]
		[UnconditionalSuppressMessage("Trimming", "IL2026",
			Justification = "Compiles VB source and loads the result by path; inherently dynamic and unavailable under Native AOT.")]
		private Assembly GetAssembly()
		{
			// .NET Framework always supports dynamic code (JIT); the property only
			// exists on net6.0+, where Native AOT can report it as false.
			// The browser interpreter reports dynamic code as supported, but there is no compiler to run.
			if (!RuntimeFeature.IsDynamicCodeSupported || OperatingSystem.IsBrowser())
				throw new PlatformNotSupportedException(
					"The <Code> element in RDL reports requires dynamic code compilation (VBCodeProvider) " +
					"which is not supported under Native AOT or in the browser. Remove the <Code> element or use a pre-compiled CodeModule instead.");

			_Classname = "MyClass" + Interlocked.Increment(ref Parser.Counter);
			string vbcode = Generate(_Source, _Classname, out List<string> lines, out int firstSourceLine);

			// debug code !!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!
//						StreamWriter tsw = File.CreateText(@"c:\temp\vbcode.txt");
//						tsw.Write(vbcode);
//						tsw.Close();
			// debug code !!!!!!!!!!!!!!!!!!!!!!!!!!!!!!   

			// A registered compiler (RdlEngineConfig.RegisterCodeCompiler) is the way to compile
			// on .NET 5 and later, where VBCodeProvider cannot.
			if (RdlEngineConfig.CodeCompiler is { } compiler)
				return CompileWithRegistered(compiler, vbcode, firstSourceLine);

			// Create Assembly
			VBCodeProvider vbcp = new VBCodeProvider();
			CompilerParameters cp = new CompilerParameters();
			cp.ReferencedAssemblies.Add("System.dll");
            string re;
            //AJM GJL 250608 - Try the Bin Directory too, for websites
            if (RdlEngineConfig.DirectoryLoadedFrom == null) {
                if (System.IO.File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Majorsilence.Reporting.RdlEngine.dll"))) {
                    re = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Majorsilence.Reporting.RdlEngine.dll");   // this can fail especially in web scenarios
                }
                else
                {
                    re = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Bin");   // this can work especially in web scenarios
                    re = Path.Combine(re, "Majorsilence.Reporting.RdlEngine.dll");  
                }
            }
            else
                re = Path.Combine(RdlEngineConfig.DirectoryLoadedFrom, "Majorsilence.Reporting.RdlEngine.dll");     // use RdlEngineConfig.xml directory when available

			cp.ReferencedAssemblies.Add(re);
            // also allow access to classes that have been added to report
            if (this.OwnerReport.CodeModules != null)
            {
                foreach(CodeModule cm in this.OwnerReport.CodeModules.Items)
                {
                    string modulePath = Path.Combine(Path.GetDirectoryName(re), cm.CdModule); 
                    cp.ReferencedAssemblies.Add(modulePath); 
                }
            }
			cp.GenerateExecutable = false;
			cp.GenerateInMemory = false;			// just loading into memory causes problems when instantiating
			cp.IncludeDebugInformation = false; 
			CompilerResults cr = vbcp.CompileAssemblyFromSource(cp, vbcode);
			if(cr.Errors.Count > 0)
			{
				StringBuilder err = new StringBuilder(string.Format("Code element has {0} error(s).  Line numbers are relative to Code element.", cr.Errors.Count));
				foreach (CompilerError ce in cr.Errors)
				{
					string l;
					if (ce.Line >= 1 && ce.Line <= lines.Count)
						l = lines[ce.Line - 1] as string;
					else
						l = "Unknown";
					err.AppendFormat("\r\nLine {0} '{1}' : {2} {3}", ce.Line - 5, l, ce.ErrorNumber, ce.ErrorText);
				}
				this.OwnerReport.rl.LogError(4, err.ToString());
				return null;
			}

			return Assembly.LoadFrom(cr.PathToAssembly);	// We need an assembly loaded from the file system
			//   or instantiation of object complains
		}

		// The VB file around the text of a Code element.
		private static string Generate(string source, string className, out List<string> lines, out int firstSourceLine)
		{
			// Generate the proxy source code
            lines = new List<string>();		// hold lines in array in case of error

			StringBuilder sb = new StringBuilder();
			//  Generate code with the following general form

			//Imports System
            //Imports Microsoft.VisualBasic
            //Imports System.Convert
            //Imports System.Math
            //Namespace Majorsilence.Reporting.vbgen
			//Public Class MyClassn	   // where n is a uniquely generated integer
			//Sub New()
			//End Sub
			//  ' this is the code in the <Code> tag
			//End Class
			//End Namespace
			lines.Add("Imports System");
            lines.Add("Imports Microsoft.VisualBasic");
            lines.Add("Imports System.Convert");
            lines.Add("Imports System.Math");
            lines.Add("Imports Majorsilence.Reporting.Rdl");
            lines.Add("Namespace Majorsilence.Reporting.vbgen");
			lines.Add("Public Class " + className);
            lines.Add("Private Shared _report As CodeReport");
			lines.Add("Sub New()");
			lines.Add("End Sub");
            lines.Add("Sub New(byVal def As Report)");
            lines.Add(className + "._report = New CodeReport(def)");
            lines.Add("End Sub");
            lines.Add("Public Shared ReadOnly Property Report As CodeReport");
            lines.Add("Get");
            lines.Add("Return " + className + "._report");
            lines.Add("End Get");
            lines.Add("End Property");
			// Read and write code as lines
			firstSourceLine = lines.Count + 1;		// the 1-based line the <Code> text starts on
			StringReader tr = new StringReader(source);
			while (tr.Peek() >= 0)
			{
				string line = tr.ReadLine();
				lines.Add(line);
			}
			tr.Close();
			lines.Add("End Class");
			lines.Add("End Namespace");
            foreach (string l in lines)
            {
                sb.Append(l);
                sb.Append("\r\n");
            }

			return sb.ToString();
		}

		// The class of a Code element compiled for another process, which has one of its own.
		private const string ImageClass = "ReportCode";

		/// <summary>Compiles the text of a Code element to an assembly for another process. See RdlEngineConfig.CompileCode.</summary>
		internal static byte[] CompileImage(IRdlCodeImageCompiler compiler, string source, IList<string> errors)
		{
			string vbcode = Generate(source, ImageClass, out _, out int firstSourceLine);
			var found = new List<string>();
			byte[] image = compiler.CompileImage(vbcode, new List<Assembly> { typeof(Report).Assembly }, found);
			foreach (string e in found)
				errors.Add(RelativeError(e, firstSourceLine));
			return image;
		}

		// An error of a compiler, "line: message", with the line as it is in the Code element.
		private static string RelativeError(string error, int firstSourceLine)
		{
			int colon = error.IndexOf(':');
			return colon > 0 && int.TryParse(error.Substring(0, colon), out int line)
				? string.Format("Line {0}: {1}", line - firstSourceLine + 1, error.Substring(colon + 1).Trim())
				: error;
		}

		[RequiresDynamicCode("Compiles and loads VB source at runtime; not AOT-compatible")]
		[UnconditionalSuppressMessage("Trimming", "IL2026",
			Justification = "Loads CodeModule assemblies by path; inherently dynamic and unavailable under Native AOT.")]
		private Assembly CompileWithRegistered(IRdlCodeCompiler compiler, string vbcode, int firstSourceLine)
		{
			var references = new List<Assembly> { typeof(Report).Assembly };
			if (this.OwnerReport.CodeModules != null)
			{
				string engineDir = Path.GetDirectoryName(typeof(Report).Assembly.Location) ?? AppContext.BaseDirectory;
				foreach (CodeModule cm in this.OwnerReport.CodeModules.Items)
				{
					try
					{
						references.Add(Assembly.LoadFrom(Path.Combine(engineDir, cm.CdModule)));
					}
					catch (Exception e)
					{
						this.OwnerReport.rl.LogError(4, string.Format("Code element: CodeModule {0} could not be loaded: {1}", cm.CdModule, e.Message));
					}
				}
			}

			var errors = new List<string>();
			Assembly assembly = null;
			try
			{
				assembly = compiler.Compile(vbcode, references, errors);
			}
			catch (Exception e)
			{
				errors.Add("0: " + e.Message);
			}
			if (assembly != null)
				return assembly;

			// Line numbers relative to the Code element, as the VBCodeProvider path reports them.
			StringBuilder err = new StringBuilder(string.Format("Code element has {0} error(s).  Line numbers are relative to Code element.", Math.Max(1, errors.Count)));
			foreach (string e in errors)
				err.Append("\r\n").Append(RelativeError(e, firstSourceLine));
			this.OwnerReport.rl.LogError(4, err.ToString());
			return null;
		}

		[UnconditionalSuppressMessage("Trimming", "IL2058",
			Justification = "_Assembly only exists when the VB source was compiled at runtime (Native AOT uses a registered code provider and returns before this).")]
		internal Type CodeType()
		{
			// The RdlCodeFunctions path doesn't need a Type — FunctionCode dispatches by name
			if (_HasRegisteredProvider)
				return null;

			if (_Assembly == null)
				return null;

			Type t=null;
			try
			{
				object instance = _Assembly.CreateInstance("Majorsilence.Reporting.vbgen." + this._Classname, false);
				t = instance.GetType();
			}
			catch (Exception e)
			{
				OwnerReport.rl.LogError(4,
					string.Format("Unable to load instance of Code\r\n{0}", e.Message));
			}
			return t;
		}

		[UnconditionalSuppressMessage("Trimming", "IL2058",
			Justification = "_Assembly only exists when the VB source was compiled at runtime (Native AOT uses a registered code provider and returns before this).")]
		internal object Load(Report rpt)
		{
			WorkClass wc = GetWC(rpt);
			if (wc.bCreateFailed)		// We only try to create once.
				return wc.Instance;

			if (wc.Instance != null)	// Already loaded
				return wc.Instance;

			// AOT path: use the registered RdlCodeFunctions factory instead of VBCodeProvider
			if (_HasRegisteredProvider)
			{
				var rcf = _Factory(rpt);
				rcf.Report = new CodeReport(rpt);
				wc.Instance = rcf;
				return rcf;
			}

			if (_Assembly == null)
			{
				wc.bCreateFailed = true;	// we don't have an assembly
				return null;
			}

			// Load an instance of the object
			string err="";
			try
			{
                object[] args = new object[1];
                args[0] = rpt;
				wc.Instance = _Assembly.CreateInstance("Majorsilence.Reporting.vbgen." + this._Classname, false, BindingFlags.CreateInstance, null, args, null, null); 
			}
			catch (Exception e)
			{
				wc.Instance = null;
				err = e.Message;
			}

			if (wc.Instance == null)
			{
				string e = String.Format("Unable to create instance of local code class.\r\n{0}", err);
				if (rpt == null)
					OwnerReport.rl.LogError(4, e);
				else
					rpt.rl.LogError(4, e);
				wc.bCreateFailed = true;
			}
			return wc.Instance;			
		}

		internal string Source
		{
			get { return  _Source; }
		}

		internal object Instance(Report rpt)
		{
			return Load(rpt);			// load if necessary
		}

		private WorkClass GetWC(Report rpt)
		{
			if (rpt == null)
				return new WorkClass();

			WorkClass wc = rpt.Cache.Get(this, "wc") as WorkClass;
			if (wc == null)
			{
				wc = new WorkClass();
				rpt.Cache.Add(this, "wc", wc);
			}
			return wc;
		}

		private void RemoveWC(Report rpt)
		{
			rpt.Cache.Remove(this, "wc");
		}

		class WorkClass
		{
			internal object Instance;
			internal bool bCreateFailed;
			internal WorkClass()
			{
				Instance=null;	// 
				bCreateFailed=false;
			}
		}
	}

    // The CodeReport code was donated to the RDL Project by "solidstore" of the forum.
    // The classes defined below are for use by the VB code runtime.

    /// <summary>
    /// This class is only for use with the VB code generation.  
    /// </summary>
    public class CodeReport
    {
        private readonly CodeGlobals globals;
        private readonly CodeParameters parameters;
        private readonly CodeUser user;

        public CodeReport(Report report)
        {
            this.globals = new CodeGlobals(report);
            this.parameters = new CodeParameters(report);
            this.user = new CodeUser(report);
        }

        public CodeGlobals Globals
        {
            get
            {
                return this.globals;
            }
        }

        public CodeParameters Parameters
        {
            get
            {
                return this.parameters;
            }
        }

        public CodeUser User
        {
            get
            {
                return this.user;
            }
        }
    }

    /// <summary>
    /// This class is only for use with the VB code generation.  
    /// </summary>
    public class CodeParameters
    {
        private readonly Report report;

        public CodeParameters(Report report)
        {
            this.report = report;
        }

        public object this[string key]
        {
            get
            {
                foreach (UserReportParameter p in report.UserReportParameters)
                {
                    if (p.Name.Equals(key))
                    {
                        return p;
                    }
                }
                return null;
            }
        }
    }

    /// <summary>
    /// This class is only for use with the VB code generation.  
    /// </summary>
    public class CodeUser
    {
        private readonly Report report;

        public CodeUser(Report report)
        {
            this.report = report;
        }

        public object this[string key]
        {
            get
            {
                switch (key.ToLower())
                {
                    case "userid":
                        return report.UserID;
                    case "language":
                        return report.ClientLanguageResolved;
                }
                return null;
            }
        }

        public string Language
        {
            get
            {
                return report.ClientLanguageResolved;
            }
        }

        public string UserID
        {
            get
            {
                return report.UserID;
            }
        }
    }
/// <summary>
/// This class is only for use with the VB code generation.  
/// </summary>
    public class CodeGlobals
    {
        private readonly Report report;

        public CodeGlobals(Report report)
        {
            this.report = report;
        }

        public object this[string key]
        {
            get
            {
                switch (key.ToLower())
                {
                    case "pagenumber":
                        return report.PageNumber;
                    case "totalpages":
                        return report.TotalPages;
                    case "overallpagenumber":
                        return report.OverallPageNumber;
                    case "overalltotalpages":
                        return report.OverallTotalPages;
                    case "pagename":
                        return report.PageName;
                    case "executiontime":
                        return report.ExecutionTime;
                    case "reportfolder":
                        return report.Folder;
                    case "reportname":
                        return report.Name;
                    case "reportserverurl":
                        return report.ReportServerUrl;
                }
                return null;
            }
        }

        public DateTime ExecutionTime
        {
            get
            {
                return report.ExecutionTime;
            }
        }
        public int PageNumber
        {
            get
            {
                return report.PageNumber;
            }
        }

        public string ReportFolder
        {
            get
            {
                return report.Folder;
            }
        }

        public string ReportServerUrl => report.ReportServerUrl;

        public string ReportName
        {
            get
            {
                return report.Name;
            }
        }

        public int TotalPages
        {
            get
            {
                return report.TotalPages;
            }
        }
    } 

}
