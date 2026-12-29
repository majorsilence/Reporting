using System;
using System.Collections.Generic;
using System.Data;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Rdl
{
	/// <summary>
	/// Runs the query of one data set of a report, for an application elsewhere that shows the report and has no
	/// connection to the database: see MapReportViewer in Majorsilence.Reporting.WebDesigner.
	/// </summary>
	internal static class ReportDataSetReader
	{
		/// <summary>The connection of a data set did not open. The message can name the server or the account.</summary>
		internal sealed class UnavailableException : Exception
		{
			internal UnavailableException(string message) : base(message) { }
		}

		/// <summary>The columns the query has for the data set's fields, with their types as the report knows them.</summary>
		internal static List<(string Name, Type Type)> Columns(Report report, string dataSet)
		{
			var columns = new List<(string, Type)>();
			foreach (Field field in FromQuery(Find(report, dataSet)))
				columns.Add((field.DataField, TypeOf(field.RunType)));
			return columns;
		}

		/// <summary>
		/// The rows of the query, one value for each of <see cref="Columns"/>. The filters of the data set are not
		/// applied: whoever shows the report does.
		/// </summary>
		/// <param name="report">A report nothing else uses at the same time.</param>
		/// <param name="parameters">Values of report parameters: an <see cref="System.Collections.ArrayList"/> for one with several.</param>
		internal static async Task<List<object[]>> ReadAsync(Report report, string dataSet, IEnumerable<KeyValuePair<string, object>> parameters, int mostRows, int mostSeconds)
		{
			DataSetDefn definition = Find(report, dataSet);
			foreach (var (name, value) in parameters)
			{
				// Not ReportParameters.SetRuntimeValues: that takes the label of a value for the value.
				if (report.ReportDefinition.ReportParameters?.Items[name] is not ReportParameter parameter)
					throw new ArgumentException($"The report has no parameter '{name}'.");
				parameter.SetRuntimeValue(report, value);
			}
			await report.ResolveClientLanguageAsync().ConfigureAwait(false);

			var rows = new List<object[]>();
			DataSourceDefn source = definition.Query.DataSourceDefn;
			try
			{
				if (source != null)
					await source.ConnectDataSource(report).ConfigureAwait(false);
				if (source == null || !source.IsConnected(report))
					throw new UnavailableException(string.Join("\n", report.rl.ErrorItems ?? new List<string>()));

				await definition.Query.GetData(report, definition.Fields, null, mostRows, mostSeconds).ConfigureAwait(false);
				List<Field> fields = FromQuery(definition);
				foreach (Row row in definition.Query.GetMyData(report)?.Data ?? new List<Row>())
				{
					var values = new object[fields.Count];
					for (int i = 0; i < values.Length; i++)
						values[i] = row.Data[fields[i].ColumnNumber];
					rows.Add(values);
				}
			}
			finally
			{
				source?.CleanUp(report);
			}
			return rows;
		}

		private static DataSetDefn Find(Report report, string dataSet) =>
			report.ReportDefinition.DataSetsDefn?[dataSet] is { Query: not null, Fields: not null } found
				? found
				: throw new ArgumentException($"The report has no data set '{dataSet}'.");

		// The fields that are columns of the query: the others are worked out from them. Two fields can share a column.
		private static List<Field> FromQuery(DataSetDefn dataSet)
		{
			var names = new HashSet<string>();
			var fields = new List<Field>();
			foreach (Field field in dataSet.Fields)
				if (field.DataField != null && names.Add(field.DataField))
					fields.Add(field);
			return fields;
		}

		// byte[] stands for whatever is not a simple type, as it is one the report calls TypeCode.Object too.
		private static Type TypeOf(TypeCode type) => type is TypeCode.Object or TypeCode.Empty or TypeCode.DBNull
			? typeof(byte[])
			: Type.GetType("System." + type) ?? typeof(string);
	}
}
