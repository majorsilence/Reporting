// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Data;
using System.Threading;
using Majorsilence.Reporting.Rdl;

namespace Majorsilence.Reporting.RdlViewer.Tests
{
    /// <summary>
    /// A data provider ("TestSlow") whose query answers when the test lets it, with one row. There is no
    /// database: it stands for one that takes its time.
    /// </summary>
    internal static class SlowData
    {
        private static readonly ManualResetEventSlim s_answer = new ManualResetEventSlim(true);
        private static int s_queries;

        /// <summary>How many queries were begun.</summary>
        internal static int Queries => Volatile.Read(ref s_queries);

        /// <summary>Queries wait from now on; disposing the result answers them, and all later ones.</summary>
        internal static IDisposable Hold()
        {
            s_answer.Reset();
            return new Release();
        }

        internal static void Register() =>
            RdlEngineConfig.RegisterDataProvider("TestSlow", _ => new Connection());

        /// <summary>A report that lists the query's row: "answered".</summary>
        internal static string Rdl(string parameters = "") => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <Width>400pt</Width>{parameters}
  <Body><Height>100pt</Height><ReportItems>
    <List Name=""Rows""><DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>300pt</Width><Height>14pt</Height>
      <ReportItems>
        <Textbox Name=""Name""><Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>14pt</Height>
          <Value>=Fields!Name.Value</Value></Textbox>
      </ReportItems>
    </List>
  </ReportItems></Body>
  <DataSources>
    <DataSource Name=""DS1""><ConnectionProperties><DataProvider>TestSlow</DataProvider><ConnectString>none</ConnectString></ConnectionProperties></DataSource>
  </DataSources>
  <DataSets>
    <DataSet Name=""Data"">
      <Query><DataSourceName>DS1</DataSourceName><CommandText>rows</CommandText></Query>
      <Fields><Field Name=""Name""><DataField>Name</DataField><TypeName>String</TypeName></Field></Fields>
    </DataSet>
  </DataSets>
  <PageHeight>300pt</PageHeight><PageWidth>500pt</PageWidth>
</Report>";

        private sealed class Release : IDisposable
        {
            public void Dispose() => s_answer.Set();
        }

        private sealed class Connection : IDbConnection
        {
            public string ConnectionString { get; set; } = "";
            public int ConnectionTimeout => 0;
            public string Database => "";
            public ConnectionState State { get; private set; } = ConnectionState.Closed;
            public void Open() => State = ConnectionState.Open;
            public void Close() => State = ConnectionState.Closed;
            public void ChangeDatabase(string databaseName) { }
            public IDbTransaction BeginTransaction() => throw new NotSupportedException();
            public IDbTransaction BeginTransaction(IsolationLevel il) => throw new NotSupportedException();
            public IDbCommand CreateCommand() => new Command { Connection = this };
            public void Dispose() => Close();
        }

        private sealed class Command : IDbCommand
        {
            public string CommandText { get; set; } = "";
            public int CommandTimeout { get; set; }
            public CommandType CommandType { get; set; } = CommandType.Text;
            public IDbConnection Connection { get; set; }
            public IDataParameterCollection Parameters => throw new NotSupportedException();
            public IDbTransaction Transaction { get; set; }
            public UpdateRowSource UpdatedRowSource { get; set; }
            public void Cancel() { }
            public IDbDataParameter CreateParameter() => throw new NotSupportedException();
            public int ExecuteNonQuery() => throw new NotSupportedException();
            public object ExecuteScalar() => throw new NotSupportedException();
            public void Prepare() { }
            public void Dispose() { }
            public IDataReader ExecuteReader() => ExecuteReader(CommandBehavior.Default);

            public IDataReader ExecuteReader(CommandBehavior behavior)
            {
                if ((behavior & CommandBehavior.SchemaOnly) == 0)       // the parser only asks for the columns
                {
                    Interlocked.Increment(ref s_queries);
                    s_answer.Wait(TimeSpan.FromSeconds(60));
                }
                var table = new DataTable();
                table.Columns.Add("Name", typeof(string));
                table.Rows.Add("answered");
                return table.CreateDataReader();
            }
        }
    }
}
