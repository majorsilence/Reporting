#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Collections;
using System.Collections.Specialized;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// Parameters!X.Label in an expression. For a multi-value parameter it is the list of its values' labels, which
    /// Join prints and Label(0), Label.Count and the like read; it used to print System.Collections.ArrayList.
    /// </summary>
    [TestFixture(false)]
    [TestFixture(true)]
    public class ParameterLabelTests
    {
        private readonly bool _native;

        public ParameterLabelTests(bool native) => _native = native;

        private static string Default(params string[] values) => $"<DefaultValue><Values>{string.Concat(values.Select(v => $"<Value>{v}</Value>"))}</Values></DefaultValue>";

        // "value=label"; without the "=" the value has no label, and "null" is the null value
        private static string Valid(params string[] values) => $@"<ValidValues><ParameterValues>{string.Concat(values.Select(v => v.Split('=')).Select(v =>
            $"<ParameterValue>{(v[0] == "null" ? "" : $"<Value>{v[0]}</Value>")}{(v.Length < 2 ? "" : $"<Label>{v[1]}</Label>")}</ParameterValue>"))}</ParameterValues></ValidValues>";

        private const string FromDataSet = "<ValidValues><DataSetReference><DataSetName>Kinds</DataSetName><ValueField>Id</ValueField><LabelField>Name</LabelField></DataSetReference></ValidValues>";

        private static string Parameter(string name, string type, string more) =>
            $@"<ReportParameter Name=""{name}""><DataType>{type}</DataType>{(more.Contains("MultiValue") ? "" : "<Nullable>true</Nullable>")}{more}<Prompt>{name}</Prompt></ReportParameter>";

        private static string Several(string name, string type, string more) => Parameter(name, type, "<MultiValue>true</MultiValue>" + more);

        private static string Textbox(string expression) => $@"<Textbox Name=""T""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>{System.Security.SecurityElement.Escape(expression)}</Value></TextRun></TextRuns></Paragraph></Paragraphs>
<Top>0in</Top><Left>0in</Left><Height>0.25in</Height><Width>4in</Width></Textbox>";

        private const string Rule = @"<Line Name=""L""><Top>0in</Top><Left>0in</Left><Height>0in</Height><Width>1in</Width></Line>";

        private async Task<string> Text(string expression, bool inHeader = false, IDictionary given = null)
        {
            string rdl = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2016/01/reportdefinition"">
  <DataSources><DataSource Name=""S""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Kinds""><Query><DataSourceName>S</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""Id""><DataField>Id</DataField></Field><Field Name=""Name""><DataField>Name</DataField></Field></Fields></DataSet></DataSets>
  <ReportSections><ReportSection>
    <Body><Height>2in</Height><ReportItems>{(inHeader ? Rule : Textbox(expression))}</ReportItems></Body><Width>6in</Width>
    <Page><PageHeader><Height>0.5in</Height><PrintOnFirstPage>true</PrintOnFirstPage><PrintOnLastPage>true</PrintOnLastPage><ReportItems>{(inHeader ? Textbox(expression) : Rule)}</ReportItems></PageHeader><PageHeight>11in</PageHeight><PageWidth>8.5in</PageWidth></Page>
  </ReportSection></ReportSections>
  <ReportParameters>
    {Several("Numbers", "Integer", Default("1", "3") + Valid("1=One", "2=Two", "3=Three"))}
    {Several("One", "Integer", Default("3") + Valid("1=One", "2=Two", "3=Three"))}
    {Several("SomeLabels", "String", Default("a", "b", "z") + Valid("a=First", "b"))}
    {Several("NoList", "String", Default("a", "b"))}
    {Several("Kinds", "Integer", Default("20", "10", "30") + FromDataSet)}
    {Several("Days", "DateTime", Default("2026-02-01", "2026-01-01") + Valid("2026-01-01=January", "2026-02-01=February"))}
    {Parameter("Number", "Integer", Default("2") + Valid("1=One", "2=Two"))}
    {Parameter("Kind", "Integer", Default("10") + FromDataSet)}
    {Parameter("YesNo", "Boolean", Default("true") + Valid("true=Yes", "false=No"))}
    {Parameter("Optional", "String", Valid("null=All", "a=First"))}
    {Parameter("NotGiven", "String", Valid("a=First"))}
    {Parameter("NotInList", "Integer", Default("7") + Valid("1=One", "x=Not a number"))}
  </ReportParameters>
</Report>";
            RdlEngineConfig.RdlEngineConfigInit();
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            string Errors() => string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>());
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), Errors());

            var kinds = new DataTable();
            kinds.Columns.Add("Id", typeof(long));
            kinds.Columns.Add("Name", typeof(string));
            kinds.Rows.Add(10L, "Tables");
            kinds.Rows.Add(20L, "Views");
            kinds.Rows.Add(DBNull.Value, "None");
            await report.DataSets["Kinds"].SetData(kinds);
            await report.RunGetData(given);
            var pages = await report.BuildPages();
            string text = pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>().Single().Text;
            Assert.That(Errors(), Does.Not.Contain("xception"));
            return text;
        }

        [TestCase("Numbers", "One, Three")]
        [TestCase("One", "Three")]
        [TestCase("SomeLabels", "First, b, z")]     // b has no label, z is not in the list
        [TestCase("NoList", "a, b")]
        [TestCase("Kinds", "Views, Tables, 30")]    // the labels come from a dataset
        [TestCase("Days", "February, January")]
        public async Task TheLabelsOfSeveralValues_AreAList(string parameter, string expected)
        {
            string join = $"=Join(Parameters!{parameter}.Label, \", \")";
            Assert.That(await Text(join), Is.EqualTo(expected));
            Assert.That(await Text(join, inHeader: true), Is.EqualTo(expected), "in the page header");
            Assert.That(await Text($"=\"Types: \" & Join(Parameters!{parameter}.Label, \", \")"), Is.EqualTo("Types: " + expected));
        }

        [TestCase("Numbers", "2,1", "Two, One")]
        [TestCase("Kinds", "10", "Tables")]
        [TestCase("NoList", "x,y,z", "x, y, z")]
        public async Task TheLabelsOfTheValuesThatWereGiven_AreListed(string parameter, string given, string expected)
        {
            string join = $"=Join(Parameters!{parameter}.Label, \", \")";
            Assert.That(await Text(join, given: new ListDictionary { { parameter, given } }), Is.EqualTo(expected), "as a text");
            Assert.That(await Text(join, given: new ListDictionary { { parameter, new ArrayList(given.Split(',')) } }), Is.EqualTo(expected), "as a list");
        }

        [TestCase("=Parameters!Numbers.Label(0)", "One")]
        [TestCase("=Parameters!Numbers.Label(1)", "Three")]
        [TestCase("=Parameters!Numbers.Label(1) & \"!\"", "Three!")]
        [TestCase("=Len(Parameters!Numbers.Label(1))", "5")]
        [TestCase("=UCase(Parameters!Numbers.Label(0))", "ONE")]
        [TestCase("=Parameters!Numbers.Label.Count", "2")]
        [TestCase("=Parameters!Numbers.Label.Count + 1", "3")]
        [TestCase("=Parameters!Numbers.Count", "2")]
        [TestCase("=IIf(Parameters!Numbers.Label.Contains(\"Three\"), \"with\", \"without\")", "with")]
        [TestCase("=IIf(Parameters!Numbers.Label.Contains(\"Two\"), \"with\", \"without\")", "without")]
        [TestCase("=Parameters!Numbers.Label.IndexOf(\"Three\")", "1")]
        [TestCase("=Parameters!Numbers.Value(1)", "3")]
        [TestCase("=Join(Parameters!Numbers.Value, \", \")", "1, 3")]
        [TestCase("=IIf(Parameters!Numbers.Value.Contains(3), \"with\", \"without\")", "with")]
        public async Task WhatIsReadFromTheList_IsOfTheLabels(string expression, string expected)
            => Assert.That(await Text(expression), Is.EqualTo(expected));

        [TestCase("=Parameters!Number.Label", "Two")]
        [TestCase("=\"No. \" & Parameters!Number.Label", "No. Two")]
        [TestCase("=Parameters!Kind.Label", "Tables")]
        [TestCase("=Parameters!YesNo.Label", "Yes")]
        [TestCase("=Parameters!NotInList.Label", "7")]
        [TestCase("=Parameters!Optional.Label", "All")]
        [TestCase("=IsNothing(Parameters!NotGiven.Label)", "True")]
        public async Task TheLabelOfASingleValue_IsAText(string expression, string expected)
            => Assert.That(await Text(expression), Is.EqualTo(expected));
    }
}
#endif
