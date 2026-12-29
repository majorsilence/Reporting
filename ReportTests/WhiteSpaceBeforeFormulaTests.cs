#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// A formula written on the lines below its tag, or after spaces, is a formula: Reporting Services
    /// runs it. It used to be printed as text. Any other text keeps the white space it starts with.
    /// </summary>
    [TestFixture(false)]
    [TestFixture(true)]
    public class WhiteSpaceBeforeFormulaTests
    {
        private readonly bool _native;

        public WhiteSpaceBeforeFormulaTests(bool native) => _native = native;

        private const string OnTheNextLine = "\n\t\t\t";

        private static string Run(string value) => $"<TextRun><Value>{value}</Value></TextRun>";

        private static string Paragraph(params string[] runs) => $"<Paragraph><TextRuns>{string.Concat(runs)}</TextRuns></Paragraph>";

        private static string Textbox(string name, string paragraphs, string extra = "", string top = "0in")
            => $@"<Textbox Name=""{name}""><CanGrow>true</CanGrow><Paragraphs>{paragraphs}</Paragraphs><Top>{top}</Top><Left>0in</Left><Height>0.25in</Height><Width>4in</Width>{extra}</Textbox>";

        private static string Report(string items, string extras = "", string fields = "", string dataSet = "") => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2016/01/reportdefinition"">
  <DataSources><DataSource Name=""S""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""D""><Query><DataSourceName>S</DataSourceName><CommandText>none</CommandText></Query>
    <Fields><Field Name=""Name""><DataField>Name</DataField></Field><Field Name=""N""><DataField>N</DataField></Field>{fields}</Fields>{dataSet}</DataSet></DataSets>
  <ReportSections><ReportSection>
    <Body><Height>4in</Height><ReportItems>{items}</ReportItems></Body><Width>6in</Width>
    <Page><PageHeight>11in</PageHeight><PageWidth>8.5in</PageWidth></Page>
  </ReportSection></ReportSections>
  {extras}
</Report>";

        // One column, a row for each group of the given expression.
        private static string GroupedTablix(string groupExpression, string cell, string sort = "") => $@"
<Tablix Name=""T""><TablixBody><TablixColumns><TablixColumn><Width>2in</Width></TablixColumn></TablixColumns>
  <TablixRows><TablixRow><Height>0.25in</Height><TablixCells><TablixCell><CellContents>{Textbox("Cell", Paragraph(Run(cell)))}</CellContents></TablixCell></TablixCells></TablixRow></TablixRows></TablixBody>
  <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
  <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""G""><GroupExpressions><GroupExpression>{groupExpression}</GroupExpression></GroupExpressions></Group>{sort}</TablixMember></TablixMembers></TablixRowHierarchy>
  <DataSetName>D</DataSetName><Top>0in</Top><Left>0in</Left><Height>0.25in</Height><Width>2in</Width></Tablix>";

        private async Task<List<PageItem>> Items(string rdl)
        {
            RdlEngineConfig.RdlEngineConfigInit();
            using var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4), string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            var rows = new DataTable();
            rows.Columns.Add("Name", typeof(string));
            rows.Columns.Add("N", typeof(int));
            rows.Rows.Add("b", 2);
            rows.Rows.Add("a", 3);
            rows.Rows.Add("b", 4);
            await report.DataSets["D"].SetData(rows);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).ToList();
        }

        private async Task<string[]> Texts(string rdl) => (await Items(rdl)).OfType<PageText>().Select(t => t.Text).ToArray();

        // ── Formulas ─────────────────────────────────────────────────────────────

        [TestCase(" ")]
        [TestCase("\t")]
        [TestCase("\n\t\t")]
        [TestCase("&#13;&#10;  ")]
        public async Task AFormulaAfterWhiteSpace_IsWorkedOut(string space)
            => Assert.That(await Texts(Report(Textbox("A", Paragraph(Run(space + "=\"From: \" &amp; Sum(Fields!N.Value, \"D\")"))))), Is.EqualTo(new[] { "From: 9" }));

        [Test]
        public async Task ARunAmongOthers_IsWorkedOut()
            => Assert.That(await Texts(Report(Textbox("A", Paragraph(Run("Total: "), Run(OnTheNextLine + "=1 + 2"), Run(" and "), Run("=3 + 4"))))),
                Is.EqualTo(new[] { "Total: 3 and 7" }));

        [Test]
        public async Task AParagraphAmongOthers_IsWorkedOut()
            => Assert.That(string.Join("|", await Texts(Report(Textbox("A", Paragraph(Run("Title")) + Paragraph(Run(OnTheNextLine + "=1 + 2")))))).Replace("\n", "|"),
                Is.EqualTo("Title|3"));

        [Test]
        public async Task AStyle_IsWorkedOut()
        {
            string style = $"<Style><BackgroundColor>{OnTheNextLine}=IIF(1 = 1, \"Red\", \"Blue\")</BackgroundColor></Style>";
            var text = (await Items(Report(Textbox("A", Paragraph(Run("x")), style)))).OfType<PageText>().Single();
            Assert.That((text.SI.BackgroundColor.R, text.SI.BackgroundColor.G, text.SI.BackgroundColor.B), Is.EqualTo((255, 0, 0)));
        }

        [Test]
        public async Task Hidden_IsWorkedOut()
        {
            string Hidden(string when) => $"<Visibility><Hidden>{OnTheNextLine}={when}</Hidden></Visibility>";
            Assert.That(await Texts(Report(Textbox("A", Paragraph(Run("hidden")), Hidden("1 = 1")) + Textbox("B", Paragraph(Run("shown")), Hidden("1 = 2"), "1in"))),
                Is.EqualTo(new[] { "shown" }));
        }

        [Test]
        public async Task AVariable_IsWorkedOut()
            => Assert.That(await Texts(Report(Textbox("A", Paragraph(Run("=Variables!V.Value"))),
                $"<Variables><Variable Name=\"V\"><Value>{OnTheNextLine}=\"a\" &amp; \"b\"\n\t\t</Value></Variable></Variables>")), Is.EqualTo(new[] { "ab" }));

        [Test]
        public async Task AParametersDefault_IsWorkedOut()
            => Assert.That(await Texts(Report(Textbox("A", Paragraph(Run("=Parameters!P.Value"))),
                $"<ReportParameters><ReportParameter Name=\"P\"><DataType>String</DataType><DefaultValue><Values><Value>{OnTheNextLine}=\"a\" &amp; \"b\"</Value></Values></DefaultValue><Prompt>P</Prompt></ReportParameter></ReportParameters>")),
                Is.EqualTo(new[] { "ab" }));

        [Test]
        public async Task ACalculatedField_IsWorkedOut()
            => Assert.That(await Texts(Report(Textbox("A", Paragraph(Run("=Sum(Fields!Twice.Value, \"D\")"))),
                fields: $"<Field Name=\"Twice\"><Value>{OnTheNextLine}=Fields!N.Value * 2</Value></Field>")), Is.EqualTo(new[] { "18" }));

        [Test]
        public async Task AFilter_IsWorkedOut()
            => Assert.That(await Texts(Report(Textbox("A", Paragraph(Run("=Sum(Fields!N.Value, \"D\")"))),
                dataSet: $"<Filters><Filter><FilterExpression>{OnTheNextLine}=Fields!Name.Value</FilterExpression><Operator>Equal</Operator><FilterValues><FilterValue>{OnTheNextLine}=\"b\"</FilterValue></FilterValues></Filter></Filters>")),
                Is.EqualTo(new[] { "6" }));

        [Test]
        public async Task AGroupAndItsSort_AreWorkedOut()
            => Assert.That(await Texts(Report(GroupedTablix(OnTheNextLine + "=Fields!Name.Value", OnTheNextLine + "=Fields!Name.Value &amp; Sum(Fields!N.Value)",
                $"<SortExpressions><SortExpression><Value>{OnTheNextLine}=Fields!Name.Value</Value></SortExpression></SortExpressions>"))),
                Is.EqualTo(new[] { "a3", "b6" }));

        [Test]
        public async Task AnExpressionInHtml_IsWorkedOut()
        {
            const string html = "<Style><Format>html</Format></Style>";
            var texts = (await Items(Report(Textbox("A", Paragraph(Run("Total: &lt;expr&gt; =1 + 2&lt;/expr&gt; done")), html)))).OfType<PageTextHtml>().Select(t => t.Text);
            Assert.That(texts, Is.EqualTo(new[] { "Total: 3 done" }));
        }

        [Test]
        public async Task TheTypeOfACustomReportItem_IsWorkedOut()
        {
            string item = $@"<CustomReportItem Name=""Qr""><Type>{OnTheNextLine}=""Qr"" &amp; ""Code""</Type><Top>0in</Top><Left>0in</Left><Width>1.2in</Width><Height>1.2in</Height>
                <CustomProperties><CustomProperty><Name>Code</Name><Value>HELLO</Value></CustomProperty></CustomProperties></CustomReportItem>";
            Assert.That((await Items(Report(item))).OfType<PageImage>().Count(), Is.EqualTo(1));
        }

        // The normaliser writes one formula for the detail cell and the totals, which differ in colour here.
        [Test]
        public async Task TheColoursOfAPivotsTotals_AreWorkedOut()
        {
            string Cell(string name, string colour) => $@"<TablixCell><CellContents>{Textbox(name, Paragraph(Run("=Sum(Fields!N.Value)")),
                $"<Style><BackgroundColor>{OnTheNextLine}=\"{colour}\"</BackgroundColor></Style>")}</CellContents></TablixCell>";
            string pivot = $@"
<Tablix Name=""P""><TablixCorner><TablixCornerRows><TablixCornerRow><TablixCornerCell><CellContents>{Textbox("Corner", Paragraph(Run("")))}</CellContents></TablixCornerCell></TablixCornerRow></TablixCornerRows></TablixCorner>
  <TablixBody><TablixColumns><TablixColumn><Width>1in</Width></TablixColumn><TablixColumn><Width>1in</Width></TablixColumn></TablixColumns>
  <TablixRows><TablixRow><Height>0.25in</Height><TablixCells>{Cell("Detail", "Red")}{Cell("Total", "Blue")}</TablixCells></TablixRow></TablixRows></TablixBody>
  <TablixColumnHierarchy><TablixMembers>
    <TablixMember><Group Name=""ByName""><GroupExpressions><GroupExpression>=Fields!Name.Value</GroupExpression></GroupExpressions></Group><TablixHeader><Size>0.25in</Size><CellContents>{Textbox("ColumnHead", Paragraph(Run("c")))}</CellContents></TablixHeader></TablixMember>
    <TablixMember><TablixHeader><Size>0.25in</Size><CellContents>{Textbox("TotalHead", Paragraph(Run("t")))}</CellContents></TablixHeader></TablixMember>
  </TablixMembers></TablixColumnHierarchy>
  <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""All""><GroupExpressions><GroupExpression>=1</GroupExpression></GroupExpressions></Group><TablixHeader><Size>1in</Size><CellContents>{Textbox("RowHead", Paragraph(Run("r")))}</CellContents></TablixHeader></TablixMember></TablixMembers></TablixRowHierarchy>
  <DataSetName>D</DataSetName><Top>0in</Top><Left>0in</Left><Height>0.5in</Height><Width>3in</Width></Tablix>";

            var cells = (await Items(Report(pivot))).OfType<PageText>().Where(t => int.TryParse(t.Text, out _))
                .OrderBy(t => t.X).Select(t => (t.Text, t.SI.BackgroundColor.R, t.SI.BackgroundColor.B));
            Assert.That(cells, Is.EquivalentTo(new[] { ("6", (byte)255, (byte)0), ("3", (byte)255, (byte)0), ("9", (byte)0, (byte)255) }));
        }

        // ── Text ─────────────────────────────────────────────────────────────────

        [TestCase("  Total")]
        [TestCase("   Total ")]
        [TestCase("  a = b")]
        [TestCase(" - =1 + 2")]
        public async Task OtherText_KeepsTheWhiteSpaceItStartsWith(string text)
            => Assert.That(await Texts(Report(Textbox("A", Paragraph(Run(text))))), Is.EqualTo(new[] { text }));

        [Test]
        public async Task TextBesideAFormula_KeepsTheWhiteSpaceItStartsWith()
            => Assert.That(await Texts(Report(Textbox("A", Paragraph(Run(OnTheNextLine + "=1 + 2"), Run("  of"), Run(" 4"))))), Is.EqualTo(new[] { "3  of 4" }));
    }
}
#endif
