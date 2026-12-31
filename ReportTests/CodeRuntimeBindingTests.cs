#if NET8_0_OR_GREATER
using System.Data;
using System.Security;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using Majorsilence.Reporting.Rdl;
using Majorsilence.Reporting.RoslynCode;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// Eng-34b: Code functions bind like Visual Basic, converting numeric and string
    /// arguments, filling optional arguments, packing ParamArrays and choosing the overload
    /// from the runtime value when an argument is typed Object.
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    [NonParallelizable]
    public class CodeRuntimeBindingTests
    {
        private readonly bool _native;

        public CodeRuntimeBindingTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            RoslynCodeCompiler.Register();
        }

        [OneTimeTearDown]
        public void Done() => RdlEngineConfig.RegisterCodeCompiler(null);

        private static string Rdl(string expression, string code) => @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition"" xmlns:rd=""http://schemas.microsoft.com/SQLServer/reporting/reportdesigner"">
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=none.db</ConnectString></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data""><Query><DataSourceName>D</DataSourceName><CommandText>/* local */</CommandText></Query><Fields>
    <Field Name=""Qty""><DataField>Qty</DataField><rd:TypeName>System.Int32</rd:TypeName></Field>
    <Field Name=""Name""><DataField>Name</DataField><rd:TypeName>System.String</rd:TypeName></Field>
  </Fields></DataSet></DataSets>
  <Body><Height>200pt</Height><ReportItems>
    <Tablix Name=""T""><TablixBody><TablixColumns><TablixColumn><Width>300pt</Width></TablixColumn></TablixColumns>
      <TablixRows><TablixRow><Height>15pt</Height><TablixCells><TablixCell><CellContents>
        <Textbox Name=""A""><CanGrow>true</CanGrow><Paragraphs><Paragraph><TextRuns><TextRun><Value>" + SecurityElement.Escape(expression) + @"</Value>
          <Style><FontFamily>Arial</FontFamily><FontSize>10pt</FontSize></Style></TextRun></TextRuns></Paragraph></Paragraphs><Style /></Textbox>
      </CellContents></TablixCell></TablixCells></TablixRow></TablixRows>
    </TablixBody>
    <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
    <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""D"" /></TablixMember></TablixMembers></TablixRowHierarchy>
    <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Height>15pt</Height><Width>300pt</Width></Tablix>
  </ReportItems></Body>
  <Width>400pt</Width><PageHeight>200pt</PageHeight><PageWidth>400pt</PageWidth>
  <Code>" + SecurityElement.Escape(code) + @"</Code>
</Report>";

        private static DataTable Rows(params (int Qty, string Name)[] rows)
        {
            var t = new DataTable();
            t.Columns.Add("Qty", typeof(int));
            t.Columns.Add("Name", typeof(string));
            foreach (var row in rows)
                t.Rows.Add(row.Qty, row.Name);
            return t;
        }

        private async Task<string[]> Texts(string expression, string code, params (int Qty, string Name)[] rows)
        {
            using var report = await new RDLParser(Rdl(expression, code)) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            report.ErrorReset();
            await report.DataSets["Data"].SetData(rows.Length == 0 ? Rows((1, "a")) : Rows(rows));
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>()
                .Select(t => t.Text).Where(t => !string.IsNullOrEmpty(t)).ToArray();
        }

        [Test]
        public async Task NumbersAndStrings_AreConverted()
        {
            const string code = @"
Public Function Divide(a As Decimal, b As Decimal) As Decimal
 Return a / b
End Function
Public Function Twice(a As Integer) As Integer
 Return a * 2
End Function
Public Function Shout(s As String) As String
 Return s & ""!""
End Function";

            string[] texts = await Texts(
                "=Code.Divide(Fields!Qty.Value, 2) & \"|\" & Code.Twice(\"21\") & \"|\" & Code.Shout(Fields!Qty.Value)",
                code, (1, "a"), (2, "b"), (3, "c"), (4, "d"));

            Assert.That(texts, Is.EqualTo(new[] { "0.5|42|1!", "1|42|2!", "1.5|42|3!", "2|42|4!" }));
        }

        [Test]
        public async Task OptionalArgument_UsesItsDefault()
        {
            const string code = @"
Public Function Label(name As String, Optional suffix As String = ""!"") As String
 Return name & suffix
End Function";

            string[] texts = await Texts("=Code.Label(\"Hi\") & \"/\" & Code.Label(\"Hi\", \"?\")", code);

            Assert.That(texts, Is.EqualTo(new[] { "Hi!/Hi?" }));
        }

        [Test]
        public async Task ANullAndOptionalArguments_AreConverted()
        {
            const string code = @"
Public Function Text(value As String, Optional count As Integer = 3) As String
 Return IIf(value Is Nothing, ""null"", value) & "":"" & count
End Function";

            string[] texts = await Texts("=Code.Text(Nothing) & \"/\" & Code.Text(\"x\", \"5\")", code);

            Assert.That(texts, Is.EqualTo(new[] { "null:3/x:5" }));
        }

        [Test]
        public async Task AnObjectArgument_ChoosesTheOverloadFromItsRuntimeValue()
        {
            const string code = @"
Public Function Identity(value As Object) As Object
 Return value
End Function
Public Function Kind(value As Integer) As String
 Return ""int""
End Function
Public Function Kind(value As String) As String
 Return ""string""
End Function";

            string[] texts = await Texts(
                "=Code.Kind(Code.Identity(Fields!Qty.Value)) & \"/\" & Code.Kind(Code.Identity(Fields!Name.Value))",
                code, (7, "word"));

            Assert.That(texts, Is.EqualTo(new[] { "int/string" }));
        }
    }
}
#endif
