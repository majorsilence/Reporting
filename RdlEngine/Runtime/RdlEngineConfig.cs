using System;
using System.Runtime.CompilerServices;
using System.Diagnostics.CodeAnalysis;
using System.Xml;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Reflection;
using System.Data;
using System.Data.SqlClient;
using System.Data.OleDb;
using System.Data.Odbc;
using System.IO;
using Majorsilence.Reporting.RdlEngine.Resources;
using Majorsilence.Reporting.Rdl;

namespace Majorsilence.Reporting.Rdl
{
    ///<summary> 
    /// Handle SQL configuration and connections 
    ///</summary> 
    public class RdlEngineConfig
    {
        // SqlEntries is what everything checks to know the config has been read, so it is published
        // last (see RdlEngineConfigInit) and is volatile so a thread that sees it also sees the rest.
        static internal volatile IDictionary SqlEntries = null;
        // list of entries
        static internal volatile Dictionary<string, CustomReportItemEntry> CustomReportItemEntries = null;
        static DateTime _InitFileCreationTime = DateTime.MinValue;

        // Compression entries
        static volatile CompressionConfig _Compression = null;
        static volatile string _DirectoryLoadedFrom = null;

        // Reading the config file is serialised: concurrent first requests would otherwise each
        // parse it and overwrite the statics above while others read them.
        static readonly object _initLock = new object();

        // AOT registration state
        static Func<Report, RdlCodeFunctions>? _codeProviderFactory = null;
        static Dictionary<string, Type>? _registeredTypes = null;
        static Dictionary<string, Func<object>>? _instanceFactories = null;
        static Dictionary<string, RegisteredDataProvider>? _dataProviders = null;

        sealed class RegisteredDataProvider
        {
            internal RegisteredDataProvider(Func<string, IDbConnection> factory, string tableSelect, bool replaceParameters)
            {
                Factory = factory; TableSelect = tableSelect; ReplaceParameters = replaceParameters;
            }
            internal readonly Func<string, IDbConnection> Factory;
            internal readonly string TableSelect;
            internal readonly bool ReplaceParameters;
        }

        static RegisteredDataProvider? FindRegisteredProvider(string provider) =>
            _dataProviders != null && provider != null && _dataProviders.TryGetValue(provider, out var p) ? p : null;

        /// <summary>
        /// AOT-safe: registers a database provider by name, so reports that name it in
        /// &lt;DataProvider&gt; get their connection from <paramref name="factory"/> instead of the
        /// provider's assembly being loaded by file name from the config file (which Native AOT cannot do).
        /// A registered provider takes precedence over a config-file entry of the same name.
        /// </summary>
        /// <param name="provider">The &lt;DataProvider&gt; value, e.g. "Microsoft.Data.Sqlite". Case-insensitive.</param>
        /// <param name="factory">Creates the connection from the report's connection string, e.g. <c>cs =&gt; new SqliteConnection(cs)</c>.</param>
        /// <param name="tableSelect">Optional query that lists tables, used by the designer's data source dialog.</param>
        /// <param name="replaceParameters">True when the driver cannot bind named parameters and the engine should substitute literals (as the config does for MySQL).</param>
        public static void RegisterDataProvider(string provider, Func<string, IDbConnection> factory,
            string? tableSelect = null, bool replaceParameters = false)
        {
            if (string.IsNullOrEmpty(provider)) throw new ArgumentException("A provider name is required.", nameof(provider));
            if (factory == null) throw new ArgumentNullException(nameof(factory));
            _dataProviders ??= new Dictionary<string, RegisteredDataProvider>(StringComparer.OrdinalIgnoreCase);
            _dataProviders[provider] = new RegisteredDataProvider(factory,
                tableSelect ?? "SELECT TABLE_NAME, TABLE_TYPE FROM INFORMATION_SCHEMA.TABLES ORDER BY 2, 1", replaceParameters);
        }

        static public string DirectoryLoadedFrom
        {
            get
            {
                return _DirectoryLoadedFrom;
            }
        }
        // initializes when no init available
        static public void RdlEngineConfigInit()
        {
            // Register legacy code-page encodings (e.g. Windows-1252) so MHTML
            // conversion works on non-Windows platforms.
#if NET8_0_OR_GREATER
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
#endif
            string d1, d2;
            d1 = AppDomain.CurrentDomain.BaseDirectory;
            d2 = AppDomain.CurrentDomain.RelativeSearchPath;
            if (d2 != null && d2 != string.Empty)
                d2 = (d2.Contains(":") ? "" : AppDomain.CurrentDomain.BaseDirectory) + d2 + Path.DirectorySeparatorChar;
            RdlEngineConfigInit(d1, d2);
        }

        // initialize configuration
        static public void RdlEngineConfigInit(params string[] dirs)
        {
            lock (_initLock)
            {
                RdlEngineConfigInitLocked(dirs);
            }
        }

        static void RdlEngineConfigInitLocked(string[] dirs)
        {
            bool bLoaded = false;
            XmlDocument xDoc = new XmlDocument();
            xDoc.PreserveWhitespace = false;
            string file = null;
            DateTime fileTime = DateTime.MinValue;

            foreach (string dir in dirs)
            {
                if (dir == null)
                    continue;

                file = System.IO.Path.Combine(dir, "RdlEngineConfig.xml");
                 
                try
                {
                    FileInfo fi = new FileInfo(file);
                    fileTime = fi.CreationTime;
                    if (_InitFileCreationTime == fileTime && SqlEntries != null)
                        return;         // we've already inited with this file 
                    xDoc.Load(file);
                    bLoaded = true;
                    _DirectoryLoadedFrom = dir;
                }
                catch (Exception ex) when (ex is not FileNotFoundException && ex is not DirectoryNotFoundException)
                {   // can't do much about failures; no place to report them
                    System.Console.WriteLine("Error opening RdlEngineConfig.xml: {0}", ex.Message);
                }
                catch
                {
                    // file not found is expected; built-in config will be used
                }
                if (bLoaded)
                    break;
            }
            if (!bLoaded)   // we couldn't find the configuration so we'll use internal one 
            {
                if (SqlEntries != null)         // we don't need to reinit with internal one 
                    return;
                xDoc.InnerXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<config>
	<DataSources>
		<DataSource>
			<DataProvider>SQL</DataProvider>
			<TableSelect>SELECT TABLE_NAME, TABLE_TYPE FROM INFORMATION_SCHEMA.TABLES ORDER BY 2, 1</TableSelect>
			<Interface>SQL</Interface>
		</DataSource>
		<DataSource>
			<DataProvider>Microsoft.Data.SqlClient</DataProvider>
			<CodeModule>Microsoft.Data.SqlClient.dll</CodeModule>
			<ClassName>Microsoft.Data.SqlClient.SqlConnection</ClassName>
			<TableSelect>SELECT TABLE_NAME, TABLE_TYPE FROM INFORMATION_SCHEMA.TABLES ORDER BY 2, 1</TableSelect>
			<Interface>SQL</Interface>
		</DataSource>
		<DataSource>
			<DataProvider>SQLce</DataProvider>
			<CodeModule>C:\Program Files\Microsoft SQL Server Compact Edition\v4.0\Desktop\System.Data.SqlServerCe.dll</CodeModule>
			<ClassName>System.Data.SqlServerCe.SqlCeConnection</ClassName>
			<TableSelect>SELECT TABLE_NAME, TABLE_TYPE FROM INFORMATION_SCHEMA.TABLES ORDER BY TABLE_NAME, TABLE_TYPE</TableSelect>
			<Interface>SQL</Interface>
		</DataSource>
		<DataSource>
			<DataProvider>ODBC</DataProvider>
			<TableSelect>SELECT TABLE_NAME, TABLE_TYPE FROM INFORMATION_SCHEMA.TABLES ORDER BY 2, 1</TableSelect>
			<Interface>SQL</Interface>
			<ReplaceParameters>true</ReplaceParameters>
		</DataSource>
		<DataSource>
			<DataProvider>OLEDB</DataProvider>
			<TableSelect>SELECT TABLE_NAME, TABLE_TYPE FROM INFORMATION_SCHEMA.TABLES ORDER BY 2, 1</TableSelect>
			<Interface>SQL</Interface>
			<ReplaceParameters>true</ReplaceParameters>
		</DataSource>
		<DataSource>
			<DataProvider>Oracle</DataProvider>
			<CodeModule>F:\oracle\product\10.2.0\db_2\BIN\Oracle.DataAccess.dll</CodeModule>
			<ClassName>Oracle.DataAccess.Client.OracleConnection</ClassName>
			<TableSelect>select OWNER || '.' || TABLE_NAME from ALL_TABLES WHERE TABLESPACE_NAME NOT IN ('SYSTEM', 'SYSAUX')</TableSelect>
			<Interface>SQL</Interface>
		</DataSource>
		<DataSource>
			<DataProvider>Oracle.ManagedDataAccess</DataProvider>
			<CodeModule>Oracle.ManagedDataAccess.dll</CodeModule>
			<ClassName>Oracle.ManagedDataAccess.Client.OracleConnection</ClassName>
			<TableSelect>select OWNER || '.' || TABLE_NAME from ALL_TABLES WHERE TABLESPACE_NAME NOT IN ('SYSTEM', 'SYSAUX')</TableSelect>
			<Interface>SQL</Interface>
		</DataSource>
		<DataSource>
			<DataProvider>MySQL.NET</DataProvider>
			<CodeModule>MySql.Data.dll</CodeModule>
			<ClassName>MySql.Data.MySqlClient.MySqlConnection</ClassName>
			<TableSelect>show tables</TableSelect>
			<Interface>SQL</Interface>
			<ReplaceParameters>true</ReplaceParameters>
		</DataSource>
		<DataSource>
			<DataProvider>Firebird.NET</DataProvider>
			<CodeModule>C:\Program Files\FirebirdNETProvider1.7\FirebirdSql.Data.Firebird.dll</CodeModule>
			<ClassName>FirebirdSql.Data.Firebird.FbConnection</ClassName>
			<TableSelect>SELECT RDB$RELATION_NAME FROM RDB$RELATIONS WHERE RDB$RELATION_NAME NOT LIKE 'RDB$%' ORDER BY 1</TableSelect>
			<Interface>SQL</Interface>
		</DataSource>
		<DataSource>
			<DataProvider>Firebird.NET 2.0</DataProvider>
			<CodeModule>FirebirdSql.Data.FirebirdClient.dll</CodeModule>
			<ClassName>FirebirdSql.Data.FirebirdClient.FbConnection</ClassName>
			<TableSelect>SELECT RDB$RELATION_NAME FROM RDB$RELATIONS WHERE RDB$SYSTEM_FLAG = 0 ORDER BY 1</TableSelect>
			<Interface>SQL</Interface>
		</DataSource>
		<DataSource>
			<DataProvider>SQLite</DataProvider>
			<CodeModule>System.Data.SQLite.dll</CodeModule>
			<ClassName>System.Data.SQLite.SQLiteConnection</ClassName>
			<TableSelect>SELECT name FROM sqlite_master WHERE type = 'table'</TableSelect>
			<Interface>SQL</Interface>
		</DataSource>
		<DataSource>
			<DataProvider>Microsoft.Data.Sqlite</DataProvider>
			<CodeModule>Microsoft.Data.Sqlite.dll</CodeModule>
			<ClassName>Microsoft.Data.Sqlite.SqliteConnection</ClassName>
			<TableSelect>SELECT name FROM sqlite_master WHERE type = 'table'</TableSelect>
			<Interface>SQL</Interface>
		</DataSource>
		<DataSource>
			<DataProvider>iAnywhere.NET</DataProvider>
			<CodeModule>F:\Sybase\SQL Anywhere Studio 9\win32\iAnywhere.Data.AsaClient.dll</CodeModule>
			<ClassName>iAnywhere.Data.AsaClient.AsaConnection</ClassName>
			<TableSelect>
				select table_name from systable
				where table_type = 'BASE' and table_name not like 'SYS%'
				and table_name not like 'ix_%'
				and table_name not like 'ml_%'
				and table_name not like 'ul_%'
				and table_name not like 'rl_%'
				and table_name not like 'rs_%'
				and table_name not like 'migrate_%'
				and table_name not like 'spt_%'
				and table_name not like 'jdbc_%'
				and table_name not in ('DUMMY', 'RowGenerator', 'EXCLUDEOBJECT')
			</TableSelect>
			<Interface>SQL</Interface>
		</DataSource>
		<DataSource>
			<DataProvider>XML</DataProvider>
			<CodeModule>Majorsilence.Reporting.DataProviders.dll</CodeModule>
			<ClassName>Majorsilence.Reporting.Data.XmlConnection</ClassName>
			<TableSelect />
			<Interface>File</Interface>
		</DataSource>
		<DataSource>
			<DataProvider>WebService</DataProvider>
			<CodeModule>Majorsilence.Reporting.DataProviders.dll</CodeModule>
			<ClassName>Majorsilence.Reporting.Data.WebServiceConnection</ClassName>
			<TableSelect />
			<Interface>WebService</Interface>
		</DataSource>
		<DataSource>
			<DataProvider>WebLog</DataProvider>
			<CodeModule>Majorsilence.Reporting.DataProviders.dll</CodeModule>
			<ClassName>Majorsilence.Reporting.Data.LogConnection</ClassName>
			<TableSelect />
			<Interface>File</Interface>
		</DataSource>
		<DataSource>
			<DataProvider>Text</DataProvider>
			<CodeModule>Majorsilence.Reporting.DataProviders.dll</CodeModule>
			<ClassName>Majorsilence.Reporting.Data.TxtConnection</ClassName>
			<TableSelect />
			<Interface>File</Interface>
		</DataSource>
        <DataSource>
			<DataProvider>Json</DataProvider>
			<CodeModule>Majorsilence.Reporting.DataProviders.dll</CodeModule>
			<ClassName>Majorsilence.Reporting.Data.JsonConnection</ClassName>
			<TableSelect />
			<Interface>File</Interface>
		</DataSource>
		<DataSource>
			<DataProvider>iTunes</DataProvider>
			<CodeModule>Majorsilence.Reporting.DataProviders.dll</CodeModule>
			<ClassName>Majorsilence.Reporting.Data.iTunesConnection</ClassName>
			<TableSelect />
			<Interface>File</Interface>
		</DataSource>
		<DataSource>
			<DataProvider>FileDirectory</DataProvider>
			<CodeModule>Majorsilence.Reporting.DataProviders.dll</CodeModule>
			<ClassName>Majorsilence.Reporting.Data.FileDirConnection</ClassName>
			<TableSelect />
			<Interface>File</Interface>
		</DataSource>
		<DataSource>
			<DataProvider>OracleSp</DataProvider>
			<CodeModule>OracleSp.dll</CodeModule>
			<ClassName>fyiReporting.OracleSp.OracleSpConnection</ClassName>
			<TableSelect>select OWNER || '.' || TABLE_NAME from ALL_TABLES WHERE TABLESPACE_NAME NOT IN ('SYSTEM', 'SYSAUX')</TableSelect>
			<Interface>SQL</Interface>
		</DataSource>
		<DataSource>
			<DataProvider>PostgreSQL</DataProvider>
			<CodeModule>Npgsql.dll</CodeModule>
			<ClassName>Npgsql.NpgsqlConnection</ClassName>
			<TableSelect>SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME NOT LIKE 'pg_%' ORDER BY 1</TableSelect>
			<Interface>SQL</Interface>
		</DataSource>
		<DataSource>
			<DataProvider>PostgreSQL_Devart</DataProvider>
			<CodeModule>Devart.Data.PostgreSql.dll</CodeModule>
			<ClassName>Devart.Data.PostgreSql.PgSqlConnection</ClassName>
			<TableSelect>SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME NOT LIKE 'pg_%' ORDER BY 1</TableSelect>
			<Interface>SQL</Interface>
		</DataSource>

	</DataSources>
	<Compression>
		<CodeModule>ICSharpCode.SharpZipLib.dll</CodeModule>
		<ClassName>ICSharpCode.SharpZipLib.Zip.Compression.Streams.DeflaterOutputStream</ClassName>
		<Finish>Finish</Finish>
		<Enable>true</Enable>
	</Compression>
	<CustomReportItems>
		<CustomReportItem>
			<Type>Gauge Radial</Type>
			<CodeModule>Majorsilence.Reporting.RdlCri.dll</CodeModule>
			<ClassName>Majorsilence.Reporting.Cri.GaugeRadial</ClassName>
		</CustomReportItem>
		<CustomReportItem>
			<Type>Gauge Linear</Type>
			<CodeModule>Majorsilence.Reporting.RdlCri.dll</CodeModule>
			<ClassName>Majorsilence.Reporting.Cri.GaugeLinear</ClassName>
		</CustomReportItem>
		<CustomReportItem>
			<Type>BarCode EAN-13</Type>
			<CodeModule>Majorsilence.Reporting.RdlCri.dll</CodeModule>
			<ClassName>Majorsilence.Reporting.Cri.BarCodeEAN13</ClassName>
		</CustomReportItem>
		<CustomReportItem>
			<Type>BarCode Bookland</Type>
			<CodeModule>Majorsilence.Reporting.RdlCri.dll</CodeModule>
			<ClassName>Majorsilence.Reporting.Cri.BarCodeBookland</ClassName>
		</CustomReportItem>
		<CustomReportItem>
			<Type>QR Code</Type>
			<CodeModule>Majorsilence.Reporting.RdlCri.dll</CodeModule>
			<ClassName>Majorsilence.Reporting.Cri.QrCode</ClassName>
		</CustomReportItem>
        <CustomReportItem>
            <Type>QRCode</Type>
            <CodeModule>Majorsilence.Reporting.RdlCri.dll</CodeModule>
            <ClassName>Majorsilence.Reporting.Cri.QrCode</ClassName>
        </CustomReportItem>
		<CustomReportItem>
			<Type>ITF-14</Type>
			<CodeModule>Majorsilence.Reporting.RdlCri.dll</CodeModule>
			<ClassName>Majorsilence.Reporting.Cri.BarCodeITF14</ClassName>
		</CustomReportItem>
		<CustomReportItem>
			<Type>AztecCode</Type>
			<CodeModule>Majorsilence.Reporting.RdlCri.dll</CodeModule>
			<ClassName>Majorsilence.Reporting.Cri.AztecCode</ClassName>
		</CustomReportItem>
		<CustomReportItem>
			<Type>BarCode39</Type>
			<CodeModule>Majorsilence.Reporting.RdlCri.dll</CodeModule>
			<ClassName>Majorsilence.Reporting.Cri.BarCode39</ClassName>
		</CustomReportItem>
		<CustomReportItem>
			<Type>BarCode128</Type>
			<CodeModule>Majorsilence.Reporting.RdlCri.dll</CodeModule>
			<ClassName>Majorsilence.Reporting.Cri.BarCode128</ClassName>
		</CustomReportItem>
		<CustomReportItem>
			<Type>BarCodeEAN8</Type>
			<CodeModule>Majorsilence.Reporting.RdlCri.dll</CodeModule>
			<ClassName>Majorsilence.Reporting.Cri.BarCodeEAN8</ClassName>
		</CustomReportItem>
        <CustomReportItem>
            <Type>Pdf417</Type>
            <CodeModule>Majorsilence.Reporting.RdlCri.dll</CodeModule>
            <ClassName>Majorsilence.Reporting.Cri.Pdf417Barcode</ClassName>
        </CustomReportItem>
	</CustomReportItems>
</config>";
            }
            XmlNode xNode;
            xNode = xDoc.SelectSingleNode("//config");
             
            IDictionary dsDir = new ListDictionary();
            Dictionary<string, CustomReportItemEntry> crieDir =
                new Dictionary<string, CustomReportItemEntry>(StringComparer.OrdinalIgnoreCase);   // list of entries 

            // Loop thru all the child nodes 
            foreach (XmlNode xNodeLoop in xNode.ChildNodes)
            {
                if (xNodeLoop.NodeType != XmlNodeType.Element)
                    continue;
                switch (xNodeLoop.Name)
                {
                    case "DataSources":
                        GetDataSources(dsDir, xNodeLoop);
                        break;
                    case "Compression":
                        GetCompression(xNodeLoop);
                        break;
                    case "CustomReportItems":
                        GetCustomReportItems(crieDir, xNodeLoop);
                        break;
                    default:
                        break;
                }
            }

            CustomReportItemEntries = crieDir;
            _InitFileCreationTime = fileTime;           // save initialization time 
            SqlEntries = dsDir;                         // last: this is the "initialised" flag

            return;
        }

        internal static CompressionConfig GetCompression()
        {
            if (SqlEntries == null)
                RdlEngineConfigInit();      // init if necessary 

            return _Compression;
        }

        static void GetCompression(XmlNode xNode)
        {
            // loop thru looking to process all the datasource elements 
            string cm = null;
            string cn = null;
            string fn = null;
            bool bEnable = true;
            foreach (XmlNode xNodeLoop in xNode.ChildNodes)
            {

                if (xNodeLoop.NodeType != XmlNodeType.Element)
                    continue;
                switch (xNodeLoop.Name)
                {
                    case "CodeModule":
                        if (xNodeLoop.InnerText.Length > 0)
                            cm = xNodeLoop.InnerText;
                        break;
                    case "ClassName":
                        if (xNodeLoop.InnerText.Length > 0)
                            cn = xNodeLoop.InnerText;
                        break;
                    case "Finish":
                        if (xNodeLoop.InnerText.Length > 0)
                            fn = xNodeLoop.InnerText;
                        break;
                    case "Enable":
                        if (xNodeLoop.InnerText.ToLower() == "false")
                            bEnable = false;
                        break;
                }

            }
            if (bEnable)
                _Compression = new CompressionConfig(cm, cn, fn);
            else
                _Compression = null;
        }

        static void GetDataSources(IDictionary dsDir, XmlNode xNode)
        {
            // loop thru looking to process all the datasource elements 
            foreach (XmlNode xNodeLoop in xNode.ChildNodes)
            {
                if (xNodeLoop.NodeType != XmlNodeType.Element)
                    continue;
                if (xNodeLoop.Name != "DataSource")
                    continue;
                GetDataSource(dsDir, xNodeLoop);
            }
        }

        static void GetDataSource(IDictionary dsDir, XmlNode xNode)
        {
            string provider = null;
            string codemodule = null;
            string cname = null;
            string inter = "SQL";
            string tselect = null;
            bool replaceparameters = false;
            foreach (XmlNode xNodeLoop in xNode.ChildNodes)
            {
                if (xNodeLoop.NodeType != XmlNodeType.Element)
                    continue;
                switch (xNodeLoop.Name)
                {
                    case "DataProvider":
                        provider = xNodeLoop.InnerText;
                        break;
                    case "CodeModule":
                        codemodule = xNodeLoop.InnerText;
                        break;
                    case "Interface":
                        inter = xNodeLoop.InnerText;
                        break;
                    case "ClassName":
                        cname = xNodeLoop.InnerText;
                        break;
                    case "TableSelect":
                        tselect = xNodeLoop.InnerText;
                        break;
                    case "ReplaceParameters":
                        if (xNodeLoop.InnerText.ToLower() == "true")
                            replaceparameters = true;
                        break;
                    default:
                        break;
                }
            }
            if (provider == null)
                return;         // nothing to do if no provider specified 

            SqlConfigEntry sce;
            try
            {   // load the module early; saves problems with concurrency later 
                string msg = null;
                Assembly la = null;
                if (codemodule != null && cname != null)
                {

                    // When running report server and RdlEngineConfig is configured for local directy
                    // The file cannot be found without adding the current directoyr
                    if (System.IO.File.Exists(codemodule) == false && System.IO.Path.GetFileName(codemodule) == codemodule)
                    {
                        
                        if (AppDomain.CurrentDomain.RelativeSearchPath != null)
                        {
                            codemodule = System.IO.Path.Combine(AppDomain.CurrentDomain.RelativeSearchPath, codemodule);
                        }
                        else if (AppDomain.CurrentDomain.BaseDirectory != null)
                        {
                            codemodule = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, codemodule);
                        }
                    }

                    if (System.IO.File.Exists(codemodule) == false)
                    {
                        sce = new SqlConfigEntry(provider, codemodule, cname, null, tselect, string.Format(Strings.RdlEngineConfig_Error_CashModuleNotFound, codemodule));
                        dsDir.Add(provider, sce);
                        return;
                    }

                    // check to see if the DLL has been previously loaded 
                    //   many of the DataProvider done by fyiReporting are in a single code module 
                    foreach (SqlConfigEntry sc in dsDir.Values)
                    {
                        if (sc.FileName == codemodule &&
                            sc.CodeModule != null)
                        {
                            la = sc.CodeModule;
                            break;
                        }
                    }
                    if (la == null)
                    {
                        la = XmlUtil.AssemblyLoadFrom(codemodule);
                    }
                    if (la == null)
                    {
                        msg = string.Format(Strings.RdlEngineConfig_Error_CashModuleNotFound, codemodule);
                    }
                }
                sce = new SqlConfigEntry(provider, codemodule, cname, la, tselect, msg);
                dsDir.Add(provider, sce);
            }
            catch (Exception e)
            {      // keep exception;  if this DataProvided is ever useed we will see the message 
                sce = new SqlConfigEntry(provider, codemodule, cname, null, tselect, e.Message);
                dsDir.Add(provider, sce);
            }
            sce.ReplaceParameters = replaceparameters;
        }

        [UnconditionalSuppressMessage("Trimming", "IL2058",
            Justification = "Only for a provider declared in the config file, whose assembly XmlUtil.AssemblyLoadFrom loads at runtime (impossible under Native AOT). Built-in providers are created above.")]
        public static IDbConnection GetConnection(string provider, string cstring)
        {
            IDbConnection cn = null;
            var registered = FindRegisteredProvider(provider);
            if (registered != null)
                return registered.Factory(cstring);
            switch (provider.ToLower())
            {
                case "odbc":
                    cn = new OdbcConnection(cstring);
                    break;
                case "oledb":
                    cn = new OleDbConnection(cstring);
                    break;
                case "filedirectory":
                    cn = new Majorsilence.Reporting.Data.FileDirConnection(cstring);
                    break;
                case "xml":
                    cn = new Majorsilence.Reporting.Data.XmlConnection(cstring);
                    break;
                case "webservice":
                    cn = new Majorsilence.Reporting.Data.WebServiceConnection(cstring);
                    break;
                case "weblog":
                    cn = new Majorsilence.Reporting.Data.LogConnection(cstring);
                    break;
                case "text":
                    cn = new Majorsilence.Reporting.Data.TxtConnection(cstring);
                    break;
                case "json":
                    cn = new Majorsilence.Reporting.Data.JsonConnection(cstring);
                    break;
                case "itunes":
                    cn = new Majorsilence.Reporting.Data.iTunesConnection(cstring);
                    break;
                default:
                    if (SqlEntries == null)
                    {         // if never initialized; we should init 
                        RdlEngineConfigInit();
                    }

                    SqlConfigEntry sce = SqlEntries[provider] as SqlConfigEntry;
                    if (sce == null || sce.CodeModule == null)
                    {
                        if (sce != null && sce.ErrorMsg != null)
                        {   // error during initialization?? 
                            throw new Exception(sce.ErrorMsg);
                        }
                        break;
                    }

                    object[] args = new object[] { cstring };
                    Assembly asm = sce.CodeModule;
                    object o = asm.CreateInstance(sce.ClassName, false,
                                   BindingFlags.CreateInstance, null, args, null, null);
                    if (o == null)
                        throw new Exception(string.Format(Strings.RdlEngineConfig_Error_UnableCreateInstance, sce.ClassName, provider));
                    cn = o as IDbConnection ?? throw new InvalidCastException($"Unable to cast instance of {sce.ClassName} to IDbConnection.");
                    break;
            }

            return cn;
        }

        static public string GetTableSelect(string provider)
        {
            return GetTableSelect(provider, null);
        }

        static public bool DoParameterReplacement(string provider, IDbConnection cn)
        {
            var registered = FindRegisteredProvider(provider);
            if (registered != null)
                return registered.ReplaceParameters;
            if (SqlEntries == null)
                RdlEngineConfigInit();
            SqlConfigEntry sce = SqlEntries[provider] as SqlConfigEntry;
            return sce == null ? false : sce.ReplaceParameters;
        }

        static public string GetTableSelect(string provider, IDbConnection cn)
        {
            var registered = FindRegisteredProvider(provider);
            if (registered != null)
                return registered.TableSelect;
            if (SqlEntries == null)
                RdlEngineConfigInit();
            SqlConfigEntry sce = SqlEntries[provider] as SqlConfigEntry;
            if (sce == null)
            {
                if (cn != null)
                {
                    OdbcConnection oc = cn as OdbcConnection;
                    if (oc != null && oc.Driver.ToLower().IndexOf("my") >= 0)   // not a good way but ... 
                        return "show tables";               // mysql syntax is non-standard 
                }
                return "SELECT TABLE_NAME, TABLE_TYPE FROM INFORMATION_SCHEMA.TABLES ORDER BY 2, 1";
            }
            if (cn != null)
            {
                OdbcConnection oc = cn as OdbcConnection;
                if (oc != null && oc.Driver.ToLower().IndexOf("my") >= 0)   // not a good way but ... 
                    return "show tables";               // mysql syntax is non-standard 
            }
            return sce.TableSelect;
        }

        // The config file's providers that work in a browser, which has no database drivers and no sockets.
        static readonly string[] _browserProviders = { "XML", "Text", "WebLog", "Json" };

        /// <summary>
        /// The names a report can use as &lt;DataProvider&gt;. In a browser (WebAssembly) these are the ones that read
        /// files, and those registered with <see cref="RegisterDataProvider"/>.
        /// </summary>
        static public string[] GetProviders()
        {
            if (SqlEntries == null)
                RdlEngineConfigInit();
            var names = new List<string>();
            foreach (SqlConfigEntry sce in SqlEntries.Values)
            {
                if (!OperatingSystem.IsBrowser() || Array.IndexOf(_browserProviders, sce.Provider) >= 0)
                    names.Add(sce.Provider);
            }
            if (_dataProviders != null)
            {
                foreach (string registered in _dataProviders.Keys)
                {
                    if (!names.Exists(n => string.Equals(n, registered, StringComparison.OrdinalIgnoreCase)))
                        names.Add(registered);
                }
            }
            return names.Count == 0 ? null : names.ToArray();
        }

        static public string[] GetCustomReportTypes()
        {
            if (CustomReportItemEntries == null)
                RdlEngineConfigInit();
            if (CustomReportItemEntries.Count == 0)
                return null;
            string[] items = new string[CustomReportItemEntries.Count];
            int i = 0;
            foreach (CustomReportItemEntry crie in CustomReportItemEntries.Values)
            {
                items[i++] = crie.ItemName;
            }
            return items;
        }

        static void GetCustomReportItems(Dictionary<string, CustomReportItemEntry> crieDir, XmlNode xNode)
        {
            // loop thru looking to process all the datasource elements 
            foreach (XmlNode xNodeLoop in xNode.ChildNodes)
            {
                if (xNodeLoop.NodeType != XmlNodeType.Element)
                    continue;
                if (xNodeLoop.Name != "CustomReportItem")
                    continue;
                GetCustomReportItem(crieDir, xNodeLoop);
            }
        }

        // The custom report item type named in the config file is found by loading its assembly at
        // runtime (already flagged at XmlUtil.AssemblyLoadFrom), so there is no way to annotate it.
        [UnconditionalSuppressMessage("Trimming", "IL2072",
            Justification = "The type comes from an assembly loaded at runtime from the config file; AOT apps register custom report items with RegisterCustomReportItem instead.")]
        [UnconditionalSuppressMessage("SingleFile", "IL3000",
            Justification = "Assembly.Location is only compared against a configured CodeModule path; an empty string (single-file/AOT) just means no match.")]
        [UnconditionalSuppressMessage("Trimming", "IL2026",
            Justification = "Assembly.GetType on an assembly loaded from the config file at runtime; AOT apps register custom report items instead.")]
        static void GetCustomReportItem(Dictionary<string, CustomReportItemEntry> crieDir, XmlNode xNode)
        {
            string friendlyTypeName = null;
            string codemodule = null;
            string classname = null;
            foreach (XmlNode xNodeLoop in xNode.ChildNodes)
            {
                if (xNodeLoop.NodeType != XmlNodeType.Element)
                    continue;
                switch (xNodeLoop.Name)
                {
                    case "Type":
                        friendlyTypeName = xNodeLoop.InnerText;
                        break;
                    case "CodeModule":
                        codemodule = xNodeLoop.InnerText;
                        break;
                    case "ClassName":
                        classname = xNodeLoop.InnerText;
                        break;
                    default:
                        break;
                }
            }
            if (friendlyTypeName == null)
                return;         // nothing to do if no provider specified 

            CustomReportItemEntry crie;
            try
            {   // load the module early; saves problems with concurrency later 
                string msg = null;
                Type dotNetType = null;
                Assembly la = null;
                if (codemodule != null && classname != null)
                {
                    // Check to see if previously loaded.  Many CustomReportItems share same CodeModule. 
                    Assembly[] allLoadedAss = AppDomain.CurrentDomain.GetAssemblies();
                    foreach (Assembly ass in allLoadedAss)
                    {
                        try
                        {
                            if (ass.Location.Equals(codemodule, StringComparison.CurrentCultureIgnoreCase))
                            {
                                la = ass;
                                break;
                            }
                        }
                        catch { }
                    }

                    if (la == null)     // not previously loaded? 
                        la = XmlUtil.AssemblyLoadFrom(codemodule);
                    if (la == null)
                        msg = string.Format(Strings.RdlEngineConfig_Error_CodeModuleNotLoaded, codemodule);
                    else
                        dotNetType = la.GetType(classname);
                }

                crie = new CustomReportItemEntry(friendlyTypeName, dotNetType, msg);
                crieDir.Add(friendlyTypeName, crie);
            }
            catch (Exception e)
            {      // keep exception;  if this CustomReportItem is ever used we will see the message 
                crie = new CustomReportItemEntry(friendlyTypeName, null, e.Message);
                crieDir.Add(friendlyTypeName, crie);
            }
        }

        public static ICustomReportItem CreateCustomReportItem(string friendlyTypeName)
        {
            CustomReportItemEntry crie = null;
            if (!CustomReportItemEntries.TryGetValue(friendlyTypeName, out crie))
                throw new Exception(string.Format(Strings.RdlEngineConfig_Error_NotKnownCustomReportItemType, friendlyTypeName));

            if (crie.Factory != null)
                return crie.Factory();

            if (crie.Type == null)
                throw new Exception(crie.ErrorMsg ??
                    string.Format(Strings.RdlEngineConfig_Error_NotKnownCustomReportItemType, friendlyTypeName));

            return (ICustomReportItem)Activator.CreateInstance(crie.Type)!;
        }

        public static void DeclareNewCustomReportItem(
            string itemName,
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type type)
        {
            if (!typeof(ICustomReportItem).IsAssignableFrom(type))
                throw new ArgumentException("The type does not implement the ICustomReportItem interface: " +
                    type == null ? "null" : type.Name);

            if (CustomReportItemEntries == null)
                RdlEngineConfigInit();

            // Let's manage doublons, if any.
            CustomReportItemEntry item;
            if (!CustomReportItemEntries.TryGetValue(itemName, out item))
                CustomReportItemEntries[itemName] = new CustomReportItemEntry(itemName, type, null);
            else if (!item.Type.Equals(type))
                throw new ArgumentException("A different type of CustomReportItem with the same has already been declared.");
        }

        /// <summary>
        /// AOT-safe: registers a custom report item using a generic constraint so the trimmer
        /// can see the concrete type at compile time.
        /// </summary>
        public static void RegisterCustomReportItem<
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] T>(
            string friendlyName)
            where T : ICustomReportItem, new()
            => RegisterCustomReportItem(friendlyName, () => new T());

        /// <summary>
        /// AOT-safe: registers a custom report item using a factory delegate.
        /// </summary>
        public static void RegisterCustomReportItem(string friendlyName, Func<ICustomReportItem> factory)
        {
            if (CustomReportItemEntries == null)
                RdlEngineConfigInit();

            if (!CustomReportItemEntries.TryGetValue(friendlyName, out var existing))
                CustomReportItemEntries[friendlyName] = new CustomReportItemEntry(friendlyName, null, null) { Factory = factory };
            else
                existing.Factory = factory;
        }

        /// <summary>
        /// AOT-safe: registers a delegate-based replacement for the RDL &lt;Code&gt; element,
        /// used instead of runtime VB compilation via VBCodeProvider.
        /// </summary>
        public static void RegisterCodeProvider(Func<Report, RdlCodeFunctions> factory)
            => _codeProviderFactory = factory;

        static IRdlCodeCompiler? _codeCompiler;

        /// <summary>
        /// Registers the compiler a report's &lt;Code&gt; element is compiled with at runtime,
        /// in place of <c>VBCodeProvider</c>, which only exists on .NET Framework. A precompiled
        /// block (<see cref="RegisterPrecompiledCode"/>) and a registered code provider
        /// (<see cref="RegisterCodeProvider"/>) still take precedence. Not used under Native AOT,
        /// where nothing can be compiled at runtime. Pass null to remove it.
        /// </summary>
        public static void RegisterCodeCompiler(IRdlCodeCompiler? compiler)
            => _codeCompiler = compiler;

        internal static IRdlCodeCompiler? CodeCompiler => _codeCompiler;

        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Func<Report, RdlCodeFunctions>> _precompiledCode =
            new(StringComparer.Ordinal);

        /// <summary>
        /// AOT-safe: registers the build-time compiled form of one report &lt;Code&gt; block, keyed by
        /// <see cref="RdlCodeHash.Compute"/> of its text. Generated by the RdlCodeGen build task;
        /// not normally called by hand. A matching block takes precedence over runtime VB
        /// compilation and over <see cref="RegisterCodeProvider"/>.
        /// </summary>
        public static void RegisterPrecompiledCode(string sourceHash, Func<Report, RdlCodeFunctions> factory)
            => _precompiledCode[sourceHash] = factory;

        internal static bool TryGetPrecompiledCode(string source, out Func<Report, RdlCodeFunctions>? factory)
            => _precompiledCode.TryGetValue(RdlCodeHash.Compute(source), out factory);

        /// <summary>
        /// Compiles the text of a report's &lt;Code&gt; element, without running it, for a process that cannot: give the
        /// result to <see cref="RegisterCompiledCode"/> there. Needs a registered compiler that is an
        /// <see cref="IRdlCodeImageCompiler"/>, as that of Majorsilence.Reporting.RoslynCode. Null without one, and when
        /// <paramref name="errors"/> has the reasons. CodeModules are not available to the code.
        /// </summary>
        public static byte[]? CompileCode(string code, IList<string> errors)
            => _codeCompiler is IRdlCodeImageCompiler compiler ? Code.CompileImage(compiler, code, errors) : null;

        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> _compiledCode =
            new(StringComparer.Ordinal);

        /// <summary>
        /// Registers what <see cref="CompileCode"/> made of a report's &lt;Code&gt; element, which is then not compiled here.
        /// The code runs with all the rights of this process: only for an assembly from where the reports are from.
        /// </summary>
        /// <param name="sourceHash"><see cref="RdlCodeHash.Compute"/> of the element's text.</param>
        [RequiresUnreferencedCode("The code can use any member of the libraries it was compiled against.")]
        [DynamicDependency(DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.PublicProperties, typeof(CodeReport))]
        [DynamicDependency(DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.PublicProperties, typeof(CodeGlobals))]
        [DynamicDependency(DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.PublicProperties, typeof(CodeParameters))]
        [DynamicDependency(DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.PublicProperties, typeof(CodeUser))]
        [DynamicDependency(DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.PublicProperties, typeof(UserReportParameter))]
        public static void RegisterCompiledCode(string sourceHash, byte[] assembly)
            => _compiledCode[sourceHash] = assembly;

        // Loaded again for each report: the code's Shared variables are its own, as when it is compiled here.
        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "There is only one to load after RegisterCompiledCode, which warns.")]
        internal static bool TryLoadCompiledCode(string source, out Assembly? assembly)
        {
            assembly = !_compiledCode.IsEmpty && _compiledCode.TryGetValue(RdlCodeHash.Compute(source), out byte[]? image) ? Assembly.Load(image) : null;
            return assembly != null;
        }

        internal static bool HasPrecompiledCode => !_precompiledCode.IsEmpty;

        /// <summary>
        /// AOT-safe: pre-registers a type by its fully-qualified class name so the CodeModules
        /// subsystem can resolve it without scanning loaded assemblies.
        /// The <see cref="DynamicallyAccessedMembersAttribute"/> tells the trimmer to keep all
        /// public methods and constructors on the type.
        /// </summary>
        public static void RegisterType(
            string fullyQualifiedClassName,
            [DynamicallyAccessedMembers(
                DynamicallyAccessedMemberTypes.PublicMethods |
                DynamicallyAccessedMemberTypes.PublicConstructors)] Type type)
        {
            _registeredTypes ??= new Dictionary<string, Type>(StringComparer.Ordinal);
            _registeredTypes[fullyQualifiedClassName] = type;
        }

        /// <summary>
        /// AOT-safe: pre-registers a factory for instance types used by ReportClass
        /// and FunctionCustomInstance, keyed by fully-qualified class name.
        /// </summary>
        public static void RegisterInstanceFactory(string fullyQualifiedClassName, Func<object> factory)
        {
            _instanceFactories ??= new Dictionary<string, Func<object>>(StringComparer.Ordinal);
            _instanceFactories[fullyQualifiedClassName] = factory;
        }

        internal static bool TryGetRegisteredType(string name, out Type? type)
        {
            if (_registeredTypes != null && _registeredTypes.TryGetValue(name, out type))
                return true;
            type = null;
            return false;
        }

        /// <summary>
        /// Returns the type pre-registered with <see cref="RegisterType"/>, or null. The return
        /// carries the same annotation as RegisterType's parameter, so callers can reflect over
        /// it without trim warnings.
        /// </summary>
        [return: DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicMethods |
            DynamicallyAccessedMemberTypes.PublicConstructors)]
        [UnconditionalSuppressMessage("Trimming", "IL2073",
            Justification = "Types only enter _registeredTypes through RegisterType, whose parameter has this annotation.")]
        internal static Type? GetRegisteredType(string name)
        {
            if (_registeredTypes != null && _registeredTypes.TryGetValue(name, out Type? type))
                return type;
            return null;
        }

        internal static bool TryGetInstanceFactory(string name, out Func<object>? factory)
        {
            if (_instanceFactories != null && _instanceFactories.TryGetValue(name, out factory))
                return true;
            factory = null;
            return false;
        }

        internal static Func<Report, RdlCodeFunctions>? CodeProviderFactory => _codeProviderFactory;
    }

    internal class CompressionConfig
    {
        int _UseCompression = -1;
        Assembly _Assembly = null;
        string _CodeModule;
        string _ClassName;
        string _Finish;
        MethodInfo _FinishMethodInfo;
        //   if there is a finish method
        string _ErrorMsg;
        // error encountered loading compression

        internal CompressionConfig(string cm, string cn, string fn)
        {
            _CodeModule = cm;
            _ClassName = cn;
            _Finish = fn;
            if (cm == null || cn == null || fn == null)
                _UseCompression = 2;
        }

        internal bool CanCompress
        {
            get
            {
                if (_UseCompression >= 1)   // we've already successfully inited 
                    return true;
                if (_UseCompression == 0)   // we've tried to init and failed 
                    return false;
                EnsureInit();            // initialize compression 
                return _UseCompression == 1;   // and return the status 
            }
        }

        internal void CallStreamFinish(Stream strm)
        {
            if (_UseCompression == 2)
            {
                strm.Close();
                return;
            }

            if (_FinishMethodInfo == null)
                return;

            object returnVal = _FinishMethodInfo.Invoke(strm, null);

            return;
        }

        internal byte[] GetArray(MemoryStream ms)
        {
            byte[] cmpData = ms.ToArray();

            if (_UseCompression == 1)
                return cmpData;

            // we're using the MS routines;  need to prefix by 2 bytes; 
            //  see http://connect.microsoft.com/VisualStudio/feedback/ViewFeedback.aspx?FeedbackID=97064 
            //  see http://www.faqs.org/rfcs/rfc1950.html 
            //   bit of magic: 
            // DeflateStream follows RFC1951, so the info I have is based on what I've read about RFC1950. 
            //First byte: 
            //Bits 0-3: those will always be 8 for the Deflate compression method. 
            //Bits 4-7: Our window size is 8K so I think this should be 5. The compression info value is 
            // log base 2 of the window size minus 8 => 8K = 2^13, so 13-8. If you're having problems with 
            // this, note that I've seen some comments indicating this is interpreted as max window size, 
            // so you might also try setting this to 7, corresponding to a window size of 32K. 
            //The next byte consists of some checksums and flags which may be optional? 

            byte[] wa = new byte[cmpData.Length + 2 + 4];   // length = data length + prefix length + checksum length 
            // These values don't actally work for all since some compressions go wrong??? 
            //   (may have been corrected: kas 9/16/08 but didn't do exhaustive tests since ziplib is better in any case) 
            wa[0] = 0x58;   // 78 
            wa[1] = 0x85;   // 9c 
            cmpData.CopyTo(wa, 2);

            uint c = adler(cmpData);       // this is the checksum 
            wa[2 + cmpData.Length + 0] = (byte)(c >> 24);
            wa[2 + cmpData.Length + 1] = (byte)(c >> 16);
            wa[2 + cmpData.Length + 2] = (byte)(c >> 8);
            wa[2 + cmpData.Length + 3] = (byte)(c);

            return wa;
        }

        /// <summary> 
        /// Adler 32 checksum routine comes from http://en.wikipedia.org/wiki/Adler-32 
        /// </summary> 
        /// <param name="cmpData"></param> 
        /// <returns></returns> 
        private uint adler(byte[] cmpData)
        {
            const int MOD_ADLER = 65521;
            int len = cmpData.Length;
            uint a = 1, b = 0;
            int i = 0;
            while (len > 0)
            {
                int tlen = len > 5552 ? 5552 : len;
                len -= tlen;
                do
                {
                    a += cmpData[i++];
                    b += a;
                } while (--tlen > 0);

                a %= MOD_ADLER;
                b %= MOD_ADLER;
            }

            return (b << 16) | a;
        }

        [UnconditionalSuppressMessage("Trimming", "IL2058",
            Justification = "_Assembly is only set for a compression module named in the config file, loaded at runtime (never under Native AOT, where the built-in Deflate stream is used).")]
        internal Stream GetStream(Stream str)
        {
            if (_UseCompression == 2)
            {   // use the built-in compression .NET 2 provides 
                //System.IO.Compression.GZipStream cs = 
                //    new System.IO.Compression.GZipStream(str, System.IO.Compression.CompressionMode.Compress); 
                System.IO.Compression.DeflateStream cs =
                    new System.IO.Compression.DeflateStream(str, System.IO.Compression.CompressionMode.Compress);
                return cs;
            }

            if (_UseCompression == 0)
                return null;
            if (_UseCompression == -1)   // make sure we're init'ed 
            {
                EnsureInit();
                if (_UseCompression != 1)
                    return null;
            }

            try
            {
                object[] args = new object[] { str };

                Stream so = _Assembly.CreateInstance(_ClassName, false,
                                BindingFlags.CreateInstance, null, args, null, null) as Stream;
                return so;
            }
            catch
            {
                return null;
            }
        }

        internal string ErrorMsg
        {
            get { return _ErrorMsg; }
        }

        // A compression module named in the config file is loaded from an assembly at runtime, which
        // Native AOT cannot do; there the built-in Deflate stream is used instead (state 2).
        [UnconditionalSuppressMessage("Trimming", "IL2026",
            Justification = "Only runs when a compression CodeModule is configured, and only when dynamic code is supported; the AOT path never loads it.")]
        [UnconditionalSuppressMessage("AOT", "IL3050",
        	Justification = "Guarded by RuntimeFeature.IsDynamicCodeSupported; the analyzer only recognises that guard when targeting net9.0 or later.")]
        void EnsureInit()
        {
            if (!RuntimeFeature.IsDynamicCodeSupported)
            {
                lock (this)
                {
                    if (_UseCompression == -1)
                        _UseCompression = 2;
                }
                return;
            }
            Init();
        }

        [RequiresDynamicCode("Loads compression assemblies at runtime; not AOT-compatible")]
        [RequiresUnreferencedCode("Compression types are resolved from config at runtime and may be trimmed")]
        void Init()
        {
            lock (this)
            {
                if (_UseCompression != -1)
                    return;
                _UseCompression = 0;      // assume failure; and use the builtin MS routines 

                try
                {
                    // Load the assembly 
                    _Assembly = XmlUtil.AssemblyLoadFrom(_CodeModule);

                    // Load up a test stream to make sure it will work 
                    object[] args = new object[] { new MemoryStream() };

                    Stream so = _Assembly.CreateInstance(_ClassName, false,
                                    BindingFlags.CreateInstance, null, args, null, null) as Stream;

                    if (so != null)
                    {      // we've successfully inited 
                        so.Close();
                        _UseCompression = 1;
                    }
                    else
                        _Assembly = null;

                    if (_Finish != null)
                    {
                        Type theClassType = so.GetType();
                        this._FinishMethodInfo = theClassType.GetMethod(_Finish);
                    }
                }
                catch (Exception e)
                {
                    _ErrorMsg = e.InnerException == null ? e.Message : e.InnerException.Message;
                    _UseCompression = 0;      // failure; force use the builtin MS routines 
                }

            }
        }
    }

    internal class SqlConfigEntry
    {
        internal string Provider;
        internal Assembly CodeModule;
        internal string ClassName;
        internal string TableSelect;
        internal string ErrorMsg;
        internal bool ReplaceParameters;
        internal string FileName;

        internal SqlConfigEntry(string provider, string file, string cname, Assembly codemodule, string tselect, string msg)
        {
            Provider = provider;
            CodeModule = codemodule;
            ClassName = cname;
            TableSelect = tselect;
            ErrorMsg = msg;
            ReplaceParameters = false;
            FileName = file;
        }
    }

    internal class CustomReportItemEntry
    {
        internal string ItemName;
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
        internal Type? Type;
        internal Func<ICustomReportItem>? Factory;
        internal string? ErrorMsg;

        internal CustomReportItemEntry(
            string itemName,
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type? type,
            string? msg)
        {
            Type = type;
            ItemName = itemName;
            ErrorMsg = msg;
        }
    }

}
