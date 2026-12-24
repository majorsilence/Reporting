using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// ToString() called on a collection reference (=Fields!N.Value.ToString()) is that value as
    /// text. The lexer reads the whole dotted name as one identifier, and with the parentheses it
    /// went down the function call path as a method of an unknown class, which fell back to
    /// VBFunctions: the report printed "Majorsilence.Reporting.Rdl.VBFunctions".
    /// </summary>
    [TestFixture]
    public class FieldToStringTests
    {
        private static string Rdl(string value) => $@"<?xml version=""1.0""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"">
  <DataSources><DataSource Name=""S""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""D""><Query><DataSourceName>S</DataSourceName><CommandText>x</CommandText></Query>
    <Fields><Field Name=""Title""><DataField>Title</DataField></Field><Field Name=""N""><DataField>N</DataField></Field><Field Name=""Empty""><DataField>Empty</DataField></Field></Fields></DataSet></DataSets>
  <ReportParameters><ReportParameter Name=""P""><DataType>Integer</DataType><Prompt>P</Prompt><DefaultValue><Values><Value>12</Value></Values></DefaultValue></ReportParameter></ReportParameters>
  <Body><Height>1in</Height><ReportItems>
    <Table Name=""T""><DataSetName>D</DataSetName><Top>0in</Top><Left>0in</Left><Width>4in</Width>
      <TableColumns><TableColumn><Width>4in</Width></TableColumn></TableColumns>
      <Details><TableRows><TableRow><Height>0.25in</Height><TableCells><TableCell><ReportItems>
        <Textbox Name=""Cell""><Value>{System.Security.SecurityElement.Escape(value)}</Value></Textbox>
      </ReportItems></TableCell></TableCells></TableRow></TableRows></Details>
    </Table>
  </ReportItems></Body><Width>5in</Width></Report>";

        private static async Task<Report> Parse(string value)
        {
            RdlEngineConfig.RdlEngineConfigInit();
            return await new RDLParser(Rdl(value)) { SkipDatabaseSchemaValidation = true }.Parse();
        }

        private static async Task<string> Render(string value)
        {
            using var report = await Parse(value);
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4),
                string.Join(" | ", report.ErrorItems?.Cast<object>() ?? Enumerable.Empty<object>()));
            report.Name = "Orders";
            report.SetClientLanguage("en-CA");    // a build machine may have no language of its own
            var t = new DataTable();
            t.Columns.Add("Title", typeof(string));
            t.Columns.Add("N", typeof(int));
            t.Columns.Add("Empty", typeof(string));
            t.Rows.Add("first", 7, null);
            await report.DataSets["D"].SetData(t);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return string.Concat(pages.Cast<Page>().SelectMany(p => p.Cast<PageItem>()).OfType<PageText>().Select(i => i.Text));
        }

        [TestCase("=Fields!N.Value.ToString()", "7")]
        [TestCase("=Fields!Title.Value.ToString()", "first")]
        [TestCase("=Fields!N.Value.ToString", "7", TestName = "WithoutParentheses")]
        [TestCase("=fields!N.value.tostring()", "7", TestName = "AnyCase")]
        [TestCase("=Fields!N.Value.ToString( ) & \"!\"", "7!", TestName = "FollowedByAnOperator")]
        [TestCase("=Fields!N.Value.ToString() + Fields!N.Value.ToString()", "77", TestName = "AsTextNotANumber")]
        [TestCase("=\"[\" & Fields!Empty.Value.ToString() & \"]\"", "[]", TestName = "OfANull")]
        [TestCase("=Len(Fields!N.Value.ToString())", "1", TestName = "AsAnArgument")]
        [TestCase("=Max(Fields!Title.Value.ToString())", "first", TestName = "InsideAnAggregate")]
        [TestCase("=IIf(Fields!N.Value.ToString() = \"7\", \"yes\", \"no\")", "yes", TestName = "InACondition")]
        [TestCase("=Globals!ReportName.ToString()", "Orders")]
        [TestCase("=Parameters!P.Value.ToString()", "12")]
        [TestCase("={N}.ToString()", "7", TestName = "OnTheShortForm")]
        public async Task ToString_IsTheValueAsText(string expression, string expected)
        {
            Assert.That(await Render(expression), Is.EqualTo(expected));
        }

        [Test]
        public async Task ToStringOnUser_IsTheValueAsText()
        {
            Assert.That(await Render("=User!Language.ToString()"), Is.EqualTo("en-CA"));
        }

        [Test]
        public async Task ToStringWithAFormat_IsStillAnError()
        {
            // That is Format(value, format), not a bare conversion. It must not be misread silently.
            using var report = await Parse("=Fields!N.Value.ToString(\"000\")");
            Assert.That(report.ErrorMaxSeverity, Is.GreaterThanOrEqualTo(8));
        }
    }
}
