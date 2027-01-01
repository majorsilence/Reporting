#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace ReportTests
{
    /// <summary>
    /// An aggregate without a scope in a detail row or an ungrouped List entry is over that row,
    /// not the whole table or dataset (ENG-04). In the detail row =Max(Fields!Qty.Value) is the
    /// row's own value and =Sum(Fields!Amount.Value) its own amount. RowNumber, RunningValue and
    /// Previous still run over the whole table/List, so they are unchanged.
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class DetailAggregateScopeTests
    {
        private const string Ns2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";

        private readonly bool _native;

        public DetailAggregateScopeTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        private const string DataSets = @"<DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      <Field Name=""Name""><DataField>Name</DataField><TypeName>String</TypeName></Field>
      <Field Name=""Qty""><DataField>Qty</DataField><TypeName>Int32</TypeName></Field>
      <Field Name=""Amount""><DataField>Amount</DataField><TypeName>Decimal</TypeName></Field>
    </Fields>
  </DataSet></DataSets>";

        private static string Textbox(string name, string expr, string left = null) =>
            $@"<Textbox Name=""{name}"">{(left == null ? "" : $"<Left>{left}</Left>")}<Width>45pt</Width><Height>14pt</Height><CanGrow>true</CanGrow><Value>{expr}</Value></Textbox>";

        private static string TablixReport(params string[] expressions)
        {
            string columns = string.Concat(Enumerable.Repeat("<TablixColumn><Width>45pt</Width></TablixColumn>", expressions.Length));
            string cells = string.Concat(expressions.Select((e, i) =>
                $@"<TablixCell><CellContents>{Textbox("T" + i, e)}</CellContents></TablixCell>"));
            return $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2008}"">
  <Width>{45 * expressions.Length}pt</Width><PageHeight>600pt</PageHeight><PageWidth>800pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  {DataSets}
  <Body><Height>500pt</Height><ReportItems>
    <Tablix Name=""T"">
      <TablixBody>
        <TablixColumns>{columns}</TablixColumns>
        <TablixRows><TablixRow><Height>18pt</Height><TablixCells>{cells}</TablixCells></TablixRow></TablixRows>
      </TablixBody>
      <TablixColumnHierarchy><TablixMembers>{string.Concat(Enumerable.Repeat("<TablixMember />", expressions.Length))}</TablixMembers></TablixColumnHierarchy>
      <TablixRowHierarchy><TablixMembers><TablixMember><Group Name=""Details"" /></TablixMember></TablixMembers></TablixRowHierarchy>
      <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>{45 * expressions.Length}pt</Width><Height>18pt</Height>
    </Tablix>
  </ReportItems></Body>
</Report>";
        }

        private static string ListReport(params string[] expressions)
        {
            string items = string.Concat(expressions.Select((e, i) => Textbox("T" + i, e, (i * 45) + "pt")));
            return $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2005}"">
  <Width>{45 * expressions.Length}pt</Width><PageHeight>600pt</PageHeight><PageWidth>800pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  {DataSets}
  <Body><Height>500pt</Height><ReportItems>
    <List Name=""L""><DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>{45 * expressions.Length}pt</Width><Height>18pt</Height>
      <ReportItems>{items}</ReportItems>
    </List>
  </ReportItems></Body>
</Report>";
        }

        private static string Table2005Report(params string[] expressions)
        {
            string columns = string.Concat(Enumerable.Repeat("<TableColumn><Width>60pt</Width></TableColumn>", expressions.Length));
            string cells = string.Concat(expressions.Select((e, i) =>
                $"<TableCell><ReportItems>{Textbox("T" + i, e)}</ReportItems></TableCell>"));
            return $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{Ns2005}"">
  <Width>{60 * expressions.Length}pt</Width><PageHeight>600pt</PageHeight><PageWidth>800pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin><LeftMargin>0pt</LeftMargin><RightMargin>0pt</RightMargin>
  {DataSets}
  <Body><Height>500pt</Height><ReportItems>
    <Table Name=""T""><DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left>
      <TableColumns>{columns}</TableColumns>
      <Details><TableRows><TableRow><Height>18pt</Height><TableCells>{cells}</TableCells></TableRow></TableRows></Details>
    </Table>
  </ReportItems></Body>
</Report>";
        }

        private async Task<string[]> Texts(string rdl, DataTable data)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4));
            await report.DataSets["Data"].SetData(data);
            await report.RunGetData(null);
            var pages = await report.BuildPages();
            return pages.Cast<Page>()
                .SelectMany(p => p.Cast<PageItem>())
                .OfType<PageText>()
                .Where(t => !string.IsNullOrEmpty(t.Text))
                .OrderBy(t => t.Y)
                .ThenBy(t => t.X)
                .Select(t => t.Text)
                .ToArray();
        }

        private static DataTable Data()
        {
            var table = new DataTable();
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("Qty", typeof(int));
            table.Columns.Add("Amount", typeof(decimal));
            table.Rows.Add("a", 1, 10.5m);
            table.Rows.Add("b", 2, 21m);
            table.Rows.Add("c", 3, 31.5m);
            table.Rows.Add("d", 4, 42m);
            return table;
        }

        private static readonly string[] AllAggregates =
        {
            "=Sum(Fields!Qty.Value)",
            "=Avg(Fields!Qty.Value)",
            "=Min(Fields!Qty.Value)",
            "=Max(Fields!Qty.Value)",
            "=Count(Fields!Qty.Value)",
            "=CountRows()",
            "=CountDistinct(Fields!Qty.Value)",
            "=First(Fields!Qty.Value)",
            "=Last(Fields!Qty.Value)",
            "=CStr(IsNothing(StDev(Fields!Qty.Value)))",
            "=CStr(IsNothing(Var(Fields!Qty.Value)))",
            "=RowNumber()",
            "=RunningValue(Fields!Qty.Value, Sum)",
            "=IIf(IsNothing(Previous(Fields!Qty.Value)), \"-\", CStr(Previous(Fields!Qty.Value)))",
        };

        private static string[] ExpectedAllAggregates()
        {
            var rows = new List<string>();
            for (int q = 1; q <= 4; q++)
            {
                rows.AddRange(new[]
                {
                    q.ToString(), q.ToString(), q.ToString(), q.ToString(),
                    "1", "1", "1", q.ToString(), q.ToString(),
                    "True", "True",
                    q.ToString(),
                    (q * (q + 1) / 2).ToString(),
                    q == 1 ? "-" : (q - 1).ToString(),
                });
            }
            return rows.ToArray();
        }

        [Test]
        public async Task AnAggregateInATablixDetailRow_IsOfThatRow()
        {
            string[] texts = await Texts(TablixReport("=Max(Fields!Qty.Value)", "=Sum(Fields!Amount.Value)"), Data());

            Assert.That(texts, Is.EqualTo(new[] { "1", "10.5", "2", "21", "3", "31.5", "4", "42" }));
        }

        // The detail-row scope is SSRS 2008+ Tablix semantics, so a report written to this
        // engine's 2005 schema keeps the whole dataset as the scope of an unscoped aggregate.
        [Test]
        public async Task AnAggregateInA2005ListEntry_IsOverTheWholeDataset()
        {
            string[] texts = await Texts(ListReport("=Max(Fields!Qty.Value)", "=Sum(Fields!Amount.Value)"), Data());

            Assert.That(texts, Is.EqualTo(new[] { "4", "105.0", "4", "105.0", "4", "105.0", "4", "105.0" }));
        }

        [Test]
        public async Task AnAggregateInA2005TableDetailRow_IsOverTheWholeTable()
        {
            string[] texts = await Texts(Table2005Report("=Fields!Amount.Value / Sum(Fields!Amount.Value)"), Data());

            Assert.That(texts, Is.EqualTo(new[] { "0.1", "0.2", "0.3", "0.4" }));
        }

        [Test]
        public async Task AnAggregateInA2008TableDetailRow_IsOverThatRow()
        {
            string[] texts = await Texts(TablixReport("=Fields!Amount.Value / Sum(Fields!Amount.Value)"), Data());

            Assert.That(texts, Is.EqualTo(new[] { "1", "1", "1", "1" }));
        }

        [Test]
        public async Task EveryAggregateInATablixDetailRow_IsOfThatRow()
        {
            string[] texts = await Texts(TablixReport(AllAggregates), Data());

            Assert.That(texts, Is.EqualTo(ExpectedAllAggregates()));
        }

        [Test]
        public async Task EveryAggregateInA2005ListEntry_IsOverTheWholeDataset()
        {
            string[] texts = await Texts(ListReport(AllAggregates), Data());

            var rows = new List<string>();
            for (int q = 1; q <= 4; q++)
            {
                rows.AddRange(new[]
                {
                    "10", "2.5", "1", "4", "4", "4", "4", "1", "4",
                    "False", "False",
                    q.ToString(),
                    (q * (q + 1) / 2).ToString(),
                    q == 1 ? "-" : (q - 1).ToString(),
                });
            }
            Assert.That(texts, Is.EqualTo(rows.ToArray()));
        }
    }
}
#endif
