#nullable enable
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Majorsilence.Reporting.Data
{
    /// <summary>
    /// A query on its way from the <c>Remote</c> data provider to the server that runs it, and the rows on
    /// their way back. The server only learns the name of a connection; it knows the connection string.
    /// </summary>
    /// <remarks>Values travel as text beside the name of their type, so a decimal or a date arrives as it left.</remarks>
    internal sealed class RemoteQuery
    {
        internal string Connection = "";
        /// <summary>In place of a connection: a report the server has, whose data set <see cref="CommandText"/> names.</summary>
        internal string? Report;
        /// <summary>The query. Null only tries whether the connection opens.</summary>
        internal string? CommandText;
        internal bool StoredProcedure;
        /// <summary>Asks for the columns, not the rows.</summary>
        internal bool SchemaOnly;
        /// <summary>Asks for the names of the tables, in place of a query.</summary>
        internal bool Tables;
        /// <summary>Seconds; 0 leaves it to the server.</summary>
        internal int Timeout;
        /// <summary>The value of one with several is an object[].</summary>
        internal readonly List<(string Name, Type Type, object? Value)> Parameters = new();

        internal string ToJson() => Write(json =>
        {
            json.WriteStartObject();
            if (Report != null)
                json.WriteString("report", Report);
            else
                json.WriteString("connection", Connection);
            if (CommandText != null)
                json.WriteString("commandText", CommandText);
            json.WriteBoolean("storedProcedure", StoredProcedure);
            json.WriteBoolean("schemaOnly", SchemaOnly);
            json.WriteBoolean("tables", Tables);
            json.WriteNumber("timeout", Timeout);
            json.WriteStartArray("parameters");
            foreach (var (name, type, value) in Parameters)
            {
                json.WriteStartObject();
                json.WriteString("name", name);
                json.WriteString("type", RemoteValue.NameOf(type));
                if (value is object?[] list)
                {
                    json.WriteStartArray("values");
                    foreach (object? item in list)
                        json.WriteStringValue(RemoteValue.Format(item));
                    json.WriteEndArray();
                }
                else
                    json.WriteString("value", RemoteValue.Format(value));
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteEndObject();
        });

        /// <exception cref="FormatException">It is not a query.</exception>
        internal static RemoteQuery Parse(JsonElement json)
        {
            try
            {
                string? report = json.TryGetProperty("report", out var name) ? name.GetString() : null;
                var query = new RemoteQuery
                {
                    Report = report,
                    Connection = report != null ? "" : json.GetProperty("connection").GetString() ?? "",
                    CommandText = json.TryGetProperty("commandText", out var text) ? text.GetString() : null,
                    StoredProcedure = json.TryGetProperty("storedProcedure", out var procedure) && procedure.GetBoolean(),
                    SchemaOnly = json.TryGetProperty("schemaOnly", out var schema) && schema.GetBoolean(),
                    Tables = json.TryGetProperty("tables", out var tables) && tables.GetBoolean(),
                    Timeout = json.TryGetProperty("timeout", out var timeout) ? timeout.GetInt32() : 0,
                };
                if (json.TryGetProperty("parameters", out var parameters))
                {
                    foreach (JsonElement p in parameters.EnumerateArray())
                    {
                        string type = p.GetProperty("type").GetString() ?? "";
                        object? value;
                        if (p.TryGetProperty("values", out var values))
                        {
                            var list = new List<object?>();
                            foreach (JsonElement item in values.EnumerateArray())
                                list.Add(RemoteValue.Parse(type, item.GetString()));
                            value = list.ToArray();
                        }
                        else
                            value = RemoteValue.Parse(type, p.GetProperty("value").GetString());
                        query.Parameters.Add((p.GetProperty("name").GetString() ?? "", RemoteValue.TypeOf(type), value));
                    }
                }
                return query;
            }
            catch (Exception e) when (e is InvalidOperationException or KeyNotFoundException or OverflowException)
            {
                throw new FormatException(e.Message, e);
            }
        }

        /// <summary>The rows as the answer to a query.</summary>
        internal static string RowsToJson(IReadOnlyList<(string Name, Type Type)> columns, IEnumerable<object?[]> rows) => Write(json =>
        {
            json.WriteStartObject();
            json.WriteStartArray("columns");
            foreach (var (name, type) in columns)
            {
                json.WriteStartObject();
                json.WriteString("name", name);
                json.WriteString("type", RemoteValue.NameOf(type));
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteStartArray("rows");
            foreach (object?[] row in rows)
            {
                json.WriteStartArray();
                foreach (object? value in row)
                    json.WriteStringValue(RemoteValue.Format(value));
                json.WriteEndArray();
            }
            json.WriteEndArray();
            json.WriteEndObject();
        });

        /// <summary>The rows an answer has, to read like those of any query.</summary>
        internal static IDataReader ReadRows(string answer)
        {
            using JsonDocument json = JsonDocument.Parse(answer);
            var table = new DataTable { Locale = CultureInfo.InvariantCulture };
            var types = new List<string>();
            foreach (JsonElement column in json.RootElement.GetProperty("columns").EnumerateArray())
            {
                types.Add(column.GetProperty("type").GetString() ?? "");
                table.Columns.Add(column.GetProperty("name").GetString(), RemoteValue.TypeOf(types[^1]));
            }
            foreach (JsonElement row in json.RootElement.GetProperty("rows").EnumerateArray())
            {
                var values = new object[types.Count];
                int i = 0;
                foreach (JsonElement value in row.EnumerateArray())
                {
                    values[i] = RemoteValue.Parse(types[i], value.GetString()) ?? DBNull.Value;
                    i++;
                }
                table.Rows.Add(values);
            }
            return table.CreateDataReader();
        }

        private static string Write(Action<Utf8JsonWriter> write)
        {
            using var stream = new MemoryStream();
            using (var json = new Utf8JsonWriter(stream))
                write(json);
            return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
        }
    }

    /// <summary>The types a <see cref="RemoteQuery"/> carries, and their values as text.</summary>
    internal static class RemoteValue
    {
        private static readonly Type[] Types =
        {
            typeof(string), typeof(bool), typeof(byte), typeof(short), typeof(int), typeof(long), typeof(float), typeof(double),
            typeof(decimal), typeof(DateTime), typeof(DateTimeOffset), typeof(TimeSpan), typeof(Guid), typeof(byte[]),
        };

        /// <summary>The name of a type. Any other type is carried as text.</summary>
        internal static string NameOf(Type type) => Array.IndexOf(Types, type) >= 0 ? type.Name : nameof(String);

        /// <exception cref="FormatException">There is no such type.</exception>
        internal static Type TypeOf(string name) => Array.Find(Types, t => t.Name == name)
            ?? throw new FormatException($"There is no type '{name}'.");

        internal static string? Format(object? value) => value switch
        {
            null or DBNull => null,
            string s => s,
            byte[] bytes => Convert.ToBase64String(bytes),
            DateTime or DateTimeOffset => ((IFormattable)value).ToString("O", CultureInfo.InvariantCulture),
            float or double => ((IFormattable)value).ToString("R", CultureInfo.InvariantCulture),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture),
        };

        internal static object? Parse(string type, string? text)
        {
            if (text == null)
                return null;
            var c = CultureInfo.InvariantCulture;
            return type switch
            {
                "String" => text,
                "Boolean" => bool.Parse(text),
                "Byte" => byte.Parse(text, c),
                "Int16" => short.Parse(text, c),
                "Int32" => int.Parse(text, c),
                "Int64" => long.Parse(text, c),
                "Single" => float.Parse(text, c),
                "Double" => double.Parse(text, c),
                "Decimal" => decimal.Parse(text, NumberStyles.Number | NumberStyles.AllowExponent, c),
                "DateTime" => DateTime.Parse(text, c, DateTimeStyles.RoundtripKind),
                "DateTimeOffset" => DateTimeOffset.Parse(text, c, DateTimeStyles.RoundtripKind),
                "TimeSpan" => TimeSpan.Parse(text, c),
                "Guid" => Guid.Parse(text),
                "Byte[]" => Convert.FromBase64String(text),
                _ => throw new FormatException($"There is no type '{type}'."),
            };
        }
    }
}
