#nullable enable
using System;
using System.Collections;
using System.Data;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Data
{
    /// <summary>
    /// Runs the queries of a report on a server, for an application that cannot reach the database itself, such as one
    /// in a browser. The connection string is <c>connection=Sales</c>: the name of a connection the server has.
    /// Where the server is, is up to the application and never to the report.
    /// </summary>
    /// <remarks>
    /// The reports <c>MapReportViewer</c> hands out have <c>report=Sales</c> instead, and the name of a data set as the
    /// query: the server then runs the query its own copy of that report has.
    /// <para>
    /// The server side is <c>MapReportQueries</c> in the package Majorsilence.Reporting.WebDesigner.</para>
    /// <code>
    /// RdlEngineConfig.RegisterDataProvider("Remote",
    ///     connectionString => new RemoteConnection(connectionString, httpClient, new Uri("https://example.com/report-queries")),
    ///     RemoteConnection.ListTables);
    /// </code>
    /// Only asynchronous reading works (<see cref="IAsyncDataCommand"/>), which is what the report engine does.
    /// </remarks>
    public sealed class RemoteConnection : IDbConnection, IAsyncDataConnection
    {
        /// <summary>In place of a query: the names of the tables and views.</summary>
        public const string ListTables = "list tables";

        private readonly Func<string, CancellationToken, Task<string>> _send;
        private string _connectionString;

        /// <param name="connectionString"><c>connection=</c> and the name of one of the server's connections.</param>
        /// <param name="send">Sends a request (JSON) to the server and returns the answer, or fails with what the server said.</param>
        public RemoteConnection(string connectionString, Func<string, CancellationToken, Task<string>> send)
        {
            _connectionString = connectionString ?? "";
            _send = send ?? throw new ArgumentNullException(nameof(send));
        }

        /// <param name="connectionString"><c>connection=</c> and the name of one of the server's connections.</param>
        /// <param name="client">Signed in to the server, for instance with an Authorization header.</param>
        /// <param name="endpoint">Where the server has <c>MapReportQueries</c>.</param>
        public RemoteConnection(string connectionString, HttpClient client, Uri endpoint)
            : this(connectionString, (request, cancellation) => PostAsync(client, endpoint, request, cancellation))
        {
        }

        private static async Task<string> PostAsync(HttpClient client, Uri endpoint, string request, CancellationToken cancellation)
        {
            using var content = new StringContent(request, Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await client.PostAsync(endpoint, content, cancellation).ConfigureAwait(false);
            string answer = await response.Content.ReadAsStringAsync(cancellation).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new DataException(answer.Length > 0 ? answer : $"The server refused the query: {(int)response.StatusCode} {response.ReasonPhrase}.");
            return answer;
        }

        /// <summary>The name of the connection on the server.</summary>
        public string Name
        {
            get
            {
                foreach (string part in _connectionString.Split(';'))
                {
                    int equals = part.IndexOf('=');
                    if (equals > 0 && part.Substring(0, equals).Trim().Equals("connection", StringComparison.OrdinalIgnoreCase))
                        return part.Substring(equals + 1).Trim();
                }
                throw new ArgumentException("The connection string has to be 'connection=' and the name of a connection the server has.");
            }
        }

        /// <summary>The report whose data sets this asks for, in place of a connection.</summary>
        internal string? Report => _connectionString.StartsWith(ReportPrefix, StringComparison.Ordinal) ? _connectionString.Substring(ReportPrefix.Length) : null;

        internal const string ReportPrefix = "report=";

        internal async Task<IDataReader> QueryAsync(RemoteQuery query, CancellationToken cancellation)
        {
            query.Report = Report;
            if (query.Report == null)
                query.Connection = Name;
            return RemoteQuery.ReadRows(await _send(query.ToJson(), cancellation).ConfigureAwait(false));
        }

        /// <summary>Asks the server whether it can open the connection.</summary>
        public async Task OpenAsync(CancellationToken cancellationToken = default)
        {
            (await QueryAsync(new RemoteQuery(), cancellationToken).ConfigureAwait(false)).Dispose();
            State = ConnectionState.Open;
        }

        /// <summary>Does not ask the server: a query does.</summary>
        public void Open()
        {
            _ = Report ?? Name;
            State = ConnectionState.Open;
        }

        public void Close() => State = ConnectionState.Closed;

        public void Dispose() => Close();

        public ConnectionState State { get; private set; }

        [System.Diagnostics.CodeAnalysis.AllowNull]
        public string ConnectionString { get => _connectionString; set => _connectionString = value ?? ""; }

        public int ConnectionTimeout => 0;

        public string Database => "";

        public IDbCommand CreateCommand() => new RemoteCommand(this);

        public IDbTransaction BeginTransaction() => throw new NotSupportedException("The Remote data provider only reads.");

        public IDbTransaction BeginTransaction(IsolationLevel il) => BeginTransaction();

        public void ChangeDatabase(string databaseName) => throw new NotSupportedException();
    }

    internal sealed class RemoteCommand : IDbCommand, IAsyncDataCommand
    {
        private readonly RemoteConnection _connection;

        internal RemoteCommand(RemoteConnection connection) => _connection = connection;

        /// <summary>Whether a parameter may have several values, as an object[].</summary>
        internal bool TakesLists => _connection.Report != null;

        public Task<IDataReader> ExecuteReaderAsync(CommandBehavior behavior, CancellationToken cancellationToken = default)
        {
            CommandBehaviorSupport.Validate(behavior);
            var query = new RemoteQuery
            {
                Tables = CommandText == RemoteConnection.ListTables,
                StoredProcedure = CommandType == CommandType.StoredProcedure,
                SchemaOnly = CommandBehaviorSupport.IsSchemaOnly(behavior),
                Timeout = CommandTimeout,
            };
            if (!query.Tables)
                query.CommandText = CommandText;
            foreach (RemoteParameter p in (IEnumerable)Parameters)
            {
                object? value = p.Value is DBNull ? null : p.Value;
                if (value is object?[] list && TakesLists)
                {
                    query.Parameters.Add((p.ParameterName, Array.Find(list, v => v != null)?.GetType() ?? typeof(string), list));
                    continue;
                }
                if (value is Array and not byte[])
                    throw new NotSupportedException($"The parameter {p.ParameterName} has more than one value, which cannot be sent to the server.");
                query.Parameters.Add((p.ParameterName, value?.GetType() ?? RemoteParameter.TypeOf(p.DbType), value));
            }
            return _connection.QueryAsync(query, cancellationToken);
        }

        [System.Diagnostics.CodeAnalysis.AllowNull]
        public string CommandText { get; set; } = "";
        public int CommandTimeout { get; set; }
        public CommandType CommandType { get; set; } = CommandType.Text;
        public IDbConnection? Connection { get => _connection; set => throw new NotSupportedException(); }
        public IDataParameterCollection Parameters { get; } = new DataParameterCollection();
        public IDbTransaction? Transaction { get; set; }
        public UpdateRowSource UpdatedRowSource { get; set; }
        public IDbDataParameter CreateParameter() => new RemoteParameter();

        private static NotSupportedException OnlyAsync() =>
            new("The Remote data provider has to wait for the server: use ExecuteReaderAsync (IAsyncDataCommand).");

        public IDataReader ExecuteReader() => throw OnlyAsync();
        public IDataReader ExecuteReader(CommandBehavior behavior) => throw OnlyAsync();
        public object ExecuteScalar() => throw OnlyAsync();
        public int ExecuteNonQuery() => throw new NotSupportedException("The Remote data provider only reads.");
        public void Prepare() { }
        public void Cancel() { }
        public void Dispose() { }
    }

    internal sealed class RemoteParameter : IDbDataParameter
    {
        /// <summary>What a parameter without a value would have held.</summary>
        internal static Type TypeOf(DbType type) => type switch
        {
            DbType.Boolean => typeof(bool),
            DbType.Byte => typeof(byte),
            DbType.Int16 => typeof(short),
            DbType.Int32 => typeof(int),
            DbType.Int64 => typeof(long),
            DbType.Single => typeof(float),
            DbType.Double => typeof(double),
            DbType.Decimal or DbType.Currency => typeof(decimal),
            DbType.Date or DbType.DateTime or DbType.DateTime2 => typeof(DateTime),
            DbType.DateTimeOffset => typeof(DateTimeOffset),
            DbType.Time => typeof(TimeSpan),
            DbType.Guid => typeof(Guid),
            DbType.Binary => typeof(byte[]),
            _ => typeof(string),
        };

        public object? Value { get; set; }
        public DbType DbType { get; set; } = DbType.String;
        public ParameterDirection Direction { get; set; } = ParameterDirection.Input;
        public bool IsNullable => true;
        [System.Diagnostics.CodeAnalysis.AllowNull]
        public string ParameterName { get; set; } = "";
        [System.Diagnostics.CodeAnalysis.AllowNull]
        public string SourceColumn { get; set; } = "";
        public DataRowVersion SourceVersion { get; set; } = DataRowVersion.Current;
        public byte Precision { get; set; }
        public byte Scale { get; set; }
        public int Size { get; set; }
    }
}
