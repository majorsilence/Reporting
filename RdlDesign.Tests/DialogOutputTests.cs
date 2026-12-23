// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlDesign.Tests
{
    /// <summary>
    /// What the designer's dialogs write for given inputs, against files made with the dialogs as they
    /// were before they were laid out anew: how a dialog looks must not change a byte of it.
    /// </summary>
    [TestFixture]
    public class DialogOutputTests
    {
        private IDisposable _uiThread;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        [SetUp]
        public void SetUp()
        {
            HeadlessRenderer.Use();
            _uiThread = HeadlessRenderer.UseSynchronizationContext();
        }

        [TearDown]
        public void TearDown() => _uiThread.Dispose();

        internal static T Get<T>(object owner, string name)
        {
            FieldInfo field = owner.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            Assert.That(field, Is.Not.Null, $"{owner.GetType().Name} has no field '{name}'");
            return (T)field.GetValue(owner);
        }

        private static void Same(string name, string actual)
        {
            string file = Path.Combine(TestContext.CurrentContext.TestDirectory, "Templates", "DialogOutput", name);
            Assert.That(actual, Is.EqualTo(File.ReadAllText(file)));
        }

        // ── The report wizard ────────────────────────────────────────────────────

        private static readonly (string Name, Type Type)[] Columns =
        {
            ("Region", typeof(string)), ("Order Date", typeof(DateTime)), ("Quantity", typeof(int)), ("Total <net>", typeof(decimal)),
        };

        // The query's columns, as the wizard keeps them once it has asked the database.
        internal static void GiveColumns(DialogDatabase wizard)
        {
            var columns = Columns.Select(c => new SqlColumn { Name = c.Name.Replace("<", "").Replace(">", ""), DataType = c.Type }).ToList();
            typeof(DialogDatabase).GetField("_ColumnList", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(wizard, columns);
        }

        private static string Finish(DialogDatabase wizard)
        {
            Get<Button>(wizard, "btnOK").PerformClick();
            return wizard.ResultReport;
        }

        private static DialogDatabase Wizard(bool columns = true)
        {
            var wizard = new DialogDatabase((RdlUserControl)null);
            wizard.SetConnection("Data Source=sales.db", false, DialogDatabase.ConnectionType.SQLITE);
            Get<TextBox>(wizard, "tbReportName").Text = "Regional 'sales'";
            Get<TextBox>(wizard, "tbReportDescription").Text = "Orders by region";
            Get<TextBox>(wizard, "tbReportAuthor").Text = "Someone";
            Get<TextBox>(wizard, "tbSQL").Text = "SELECT Region, Quantity FROM Orders WHERE Quantity < @Most";
            if (columns)
                GiveColumns(wizard);
            return wizard;
        }

        [Test]
        public void TheWizard_WritesAQueryWithAnAmpersand_AsXml()
        {
            using DialogDatabase wizard = Wizard(columns: false);
            const string sql = "SELECT Region FROM Orders WHERE Flags & 4 < 4 AND Region <> 'A&amp;B'";
            Get<TextBox>(wizard, "tbSQL").Text = sql;
            GiveColumns(wizard);         // (a new query forgets them)
            var report = new XmlDocument();
            report.LoadXml(Finish(wizard));
            Assert.That(report.SelectSingleNode("//*[local-name()='CommandText']").InnerText, Is.EqualTo(sql));
        }

        // ── A shared data source ─────────────────────────────────────────────────

        [TestCase("Data Source=sales.db", "", "<ConnectString>Data Source=sales.db</ConnectString>")]
        [TestCase("Server=a;Name=été", "User 'é' <name>", "<ConnectString>Server=a;Name=été</ConnectString><IntegratedSecurity>false</IntegratedSecurity><Prompt>User 'é' &lt;name></Prompt>")]
        [TestCase("Server=a;Password=x&y<z", "Name & password", null)]
        [TestCase("Password=a&amp;b", "&lt;", null)]
        public void TheSharedDataSource_KeepsTheConnectionAndThePromptAsTyped(string connection, string prompt, string written)
        {
            string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".dsr");
            try
            {
                using var dialog = new DialogDataSourceRef();
                Get<TextBox>(dialog, "tbFilename").Text = file;
                Get<TextBox>(dialog, "tbPassword").Text = Get<TextBox>(dialog, "tbPassword2").Text = "phrase";
                Get<TextBox>(dialog, "tbConnection").Text = connection;
                Get<TextBox>(dialog, "tbPrompt").Text = prompt;
                Get<Button>(dialog, "bOK").PerformClick();
                Assert.That(dialog.DialogResult, Is.EqualTo(DialogResult.OK));

                string xml = DataSourceReference.Retrieve(file, "phrase");
                if (written != null)
                    Assert.That(xml, Does.Contain(written), "as it has always been written");
                var source = new XmlDocument();
                source.LoadXml(xml);
                Assert.That(source.SelectSingleNode("//ConnectString").InnerText, Is.EqualTo(connection));
                Assert.That(source.SelectSingleNode("//Prompt")?.InnerText ?? "", Is.EqualTo(prompt));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [TestCase("rbTable", "rbSchema2005", 0, "wizard-table.rdl")]
        [TestCase("rbTable", "rbSchema2003", 1, "wizard-table-landscape-2003.rdl")]
        [TestCase("rbList", "rbSchema2005", 0, "wizard-list.rdl")]
        [TestCase("rbList", "rbSchemaNo", 1, "wizard-list-landscape-no-schema.rdl")]
        [TestCase("rbEmpty", "rbSchema2005", 0, "wizard-empty.rdl")]
        [TestCase("rbEmpty", "rbSchemaNo", 1, "wizard-empty-landscape-no-schema.rdl")]
        public void TheWizard_WritesTheSameReport(string type, string schema, int orientation, string expected)
        {
            using DialogDatabase wizard = Wizard();
            Get<RadioButton>(wizard, type).Checked = true;
            Get<RadioButton>(wizard, schema).Checked = true;
            Get<ComboBox>(wizard, "cbOrientation").SelectedIndex = orientation;
            Same(expected, Finish(wizard));
            Assert.That(wizard.DialogResult, Is.EqualTo(DialogResult.OK));
        }

        [TestCase(true, "wizard-grouped-totals.rdl")]
        [TestCase(false, "wizard-grouped.rdl")]
        public void TheWizard_WritesTheSameGroups(bool totals, string expected)
        {
            using DialogDatabase wizard = Wizard();
            ((System.Threading.Tasks.Task)typeof(DialogDatabase).GetMethod("DoGroupingAsync", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(wizard, null)!).GetAwaiter().GetResult();
            Get<ComboBox>(wizard, "cbColumnList").SelectedIndex = 0;
            if (totals)
            {
                Get<CheckBox>(wizard, "ckbGrandTotal").Checked = true;
                var subtotals = Get<CheckedListBox>(wizard, "clbSubtotal");
                subtotals.SetItemChecked(0, true);
                subtotals.SetItemChecked(2, true);
                subtotals.SetItemChecked(3, true);
            }
            Same(expected, Finish(wizard));
        }

        [Test]
        public void TheWizard_WritesTheSameParametersAndSharedSource()
        {
            using DialogDatabase wizard = Wizard(false);
            wizard.SetParameters(new[]
            {
                new DefaultReportParameter { Name = "Most", DataType = "Integer", Prompt = "At most", DefaultValue = "10" },
                new DefaultReportParameter { Name = "Note", Prompt = "A note", AllowNull = true, AllowBlank = true },
            });
            Get<ComboBox>(wizard, "cbConnectionTypes").SelectedIndex = 0;
            Get<TextBox>(wizard, "tbConnection").Text = "/reports/Shared.dsr";
            GiveColumns(wizard);
            Same("wizard-parameters-shared.rdl", Finish(wizard));
        }

        [TestCase("Profit & loss < 5 <all>", "Profit &amp; loss &lt; 5 &lt;all&gt;")]
        [TestCase("Région \"Est\" l'an", "Région \"Est\" l'an")]
        public void TheWizard_WritesAPromptThatCanBeReadBack(string prompt, string written)
        {
            using DialogDatabase wizard = Wizard(false);
            wizard.SetParameters(new[] { new DefaultReportParameter { Name = "Most", DataType = "Integer", Prompt = prompt } });
            GiveColumns(wizard);
            // the wizard says so in a message box when its report is not XML: the test must not wait there
            bool complained = false;
            Majorsilence.Forms.Backends.Platform.Backend.Post(() =>
            {
                foreach (Form box in Application.OpenForms.Cast<Form>().Where(f => f is MessageBoxForm).ToArray())
                {
                    complained = true;
                    box.Close();
                }
            });
            string report = Finish(wizard);
            Assert.That(complained, Is.False);
            var document = new XmlDocument();
            document.LoadXml(report);
            Assert.That(document.SelectSingleNode("//*[local-name()='ReportParameter']/*[local-name()='Prompt']")!.InnerText, Is.EqualTo(prompt));
            Assert.That(report, Does.Contain("<Prompt>" + written + "</Prompt>"));
        }

        // ── The dialogs that edit an open report ─────────────────────────────────

        internal const string Report = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"" xmlns:rd=""http://schemas.microsoft.com/SQLServer/reporting/reportdesigner"">
  <Description>Regional sales</Description>
  <Author>Someone</Author>
  <Width>7.5in</Width>
  <PageWidth>8.5in</PageWidth>
  <PageHeight>11in</PageHeight>
  <DataSources>
    <DataSource Name=""DS1""><ConnectionProperties><DataProvider>SQLite</DataProvider><ConnectString>Data Source=a.db</ConnectString><Prompt>Who are you?</Prompt></ConnectionProperties></DataSource>
    <DataSource Name=""Shared""><DataSourceReference>common/warehouse</DataSourceReference></DataSource>
  </DataSources>
  <DataSets>
    <DataSet Name=""Sales"">
      <Query><DataSourceName>DS1</DataSourceName><CommandText>SELECT Region, Total FROM Sales WHERE Total &lt; @Most</CommandText><Timeout>30</Timeout><QueryParameters><QueryParameter Name=""@Most""><Value>=Parameters!Most</Value></QueryParameter></QueryParameters></Query>
      <Fields><Field Name=""Region""><DataField>Region</DataField><rd:TypeName>System.String</rd:TypeName></Field><Field Name=""Total""><DataField>Total</DataField><rd:TypeName>System.Decimal</rd:TypeName></Field><Field Name=""Twice""><Value>=Fields!Total.Value * 2</Value></Field></Fields>
    </DataSet>
  </DataSets>
  <ReportParameters><ReportParameter Name=""Most""><DataType>Integer</DataType><Prompt>At most</Prompt></ReportParameter></ReportParameters>
  <Body>
    <Height>4in</Height>
    <ReportItems>
      <Textbox Name=""Title""><Top>0.25in</Top><Left>0.25in</Left><Width>3in</Width><Height>0.35in</Height><Value>Regional sales</Value><Style><FontSize>16pt</FontSize><Color>Navy</Color></Style></Textbox>
      <Rectangle Name=""Box""><Top>0.7in</Top><Left>0.25in</Left><Width>3in</Width><Height>0.3in</Height></Rectangle>
      <Line Name=""Rule""><Top>0.6in</Top><Left>0.25in</Left><Width>3in</Width><Height>0in</Height></Line>
      <Image Name=""Logo""><Top>0.1in</Top><Left>4in</Left><Width>1in</Width><Height>0.5in</Height><Source>External</Source><Value>logo.png</Value></Image>
      <Subreport Name=""Sub""><Top>3in</Top><Left>4in</Left><Width>1in</Width><Height>0.5in</Height><ReportName>Detail</ReportName></Subreport>
      <List Name=""Regions""><DataSetName>Sales</DataSetName><Top>3in</Top><Left>0.25in</Left><Width>3in</Width><Height>0.5in</Height></List>
      <Chart Name=""Trend""><DataSetName>Sales</DataSetName><Top>1in</Top><Left>4in</Left><Width>3in</Width><Height>1.5in</Height><Type>Column</Type><Subtype>Plain</Subtype>
        <CategoryGroupings><CategoryGrouping><DynamicCategories><Grouping><GroupExpressions><GroupExpression>=Fields!Region.Value</GroupExpression></GroupExpressions></Grouping></DynamicCategories></CategoryGrouping></CategoryGroupings>
        <ChartData><ChartSeries><DataPoints><DataPoint><DataValues><DataValue><Value>=Sum(Fields!Total.Value)</Value></DataValue></DataValues></DataPoint></DataPoints></ChartSeries></ChartData></Chart>
      <Matrix Name=""Cross""><DataSetName>Sales</DataSetName><Top>3.5in</Top><Left>0.25in</Left>
        <Corner><ReportItems><Textbox Name=""Corner""><Value /></Textbox></ReportItems></Corner>
        <ColumnGroupings><ColumnGrouping><Height>12pt</Height><DynamicColumns><Grouping><GroupExpressions><GroupExpression>=Fields!Region.Value</GroupExpression></GroupExpressions></Grouping><ReportItems><Textbox Name=""mc""><Value>=Fields!Region.Value</Value></Textbox></ReportItems></DynamicColumns></ColumnGrouping></ColumnGroupings>
        <RowGroupings><RowGrouping><Width>1in</Width><DynamicRows><Grouping><GroupExpressions><GroupExpression>=Fields!Region.Value</GroupExpression></GroupExpressions></Grouping><ReportItems><Textbox Name=""mr""><Value>=Fields!Region.Value</Value></Textbox></ReportItems></DynamicRows></RowGrouping></RowGroupings>
        <MatrixColumns><MatrixColumn><Width>1in</Width></MatrixColumn></MatrixColumns>
        <MatrixRows><MatrixRow><Height>12pt</Height><MatrixCells><MatrixCell><ReportItems><Textbox Name=""md""><Value>=Sum(Fields!Total.Value)</Value></Textbox></ReportItems></MatrixCell></MatrixCells></MatrixRow></MatrixRows>
      </Matrix>
      <Table Name=""SalesTable"">
        <DataSetName>Sales</DataSetName>
        <Top>1.5in</Top><Left>0.25in</Left>
        <TableColumns><TableColumn><Width>2in</Width></TableColumn></TableColumns>
        <Header><TableRows><TableRow><Height>0.3in</Height><TableCells>
          <TableCell><ReportItems><Textbox Name=""hRegion""><Value>Region</Value></Textbox></ReportItems></TableCell>
        </TableCells></TableRow></TableRows></Header>
        <Details><TableRows><TableRow><Height>0.3in</Height><TableCells>
          <TableCell><ReportItems><Textbox Name=""txtRegion""><Value>=Fields!Region.Value</Value></Textbox></ReportItems></TableCell>
        </TableCells></TableRow></TableRows></Details>
      </Table>
    </ReportItems>
  </Body>
</Report>";

        internal static DesignXmlDraw Draw(string report = Report)
        {
            var document = new XmlDocument();
            document.LoadXml(report);
            return new DesignXmlDraw { Width = 1200, Height = 800, ReportDocument = document };
        }

        internal static XmlNode Named(DesignXmlDraw draw, string name) => draw.ReportDocument.SelectSingleNode($"//*[@Name='{name}']");

        private static string Written(DesignXmlDraw draw) => DesignerUtility.FormatXml(draw.ReportDocument.OuterXml);

        [Test]
        public void TheDataSourcesDialog_WritesTheSameSources()
        {
            DesignXmlDraw draw = Draw();
            using var dialog = new DialogDataSources(null, draw);
            Get<ListBox>(dialog, "lbDataSources").SelectedIndex = 0;
            Get<TextBox>(dialog, "tbDSName").Text = "Main";
            Get<TextBox>(dialog, "tbConnection").Text = "Data Source=b.db";
            Get<CheckBox>(dialog, "ckbIntSecurity").Checked = true;
            Get<Button>(dialog, "bAdd").PerformClick();
            Get<TextBox>(dialog, "tbDSName").Text = "Second";
            Get<CheckBox>(dialog, "chkSharedDataSource").Checked = true;
            Get<TextBox>(dialog, "tbFilename").Text = "common/other";
            Get<ListBox>(dialog, "lbDataSources").SelectedIndex = 1;
            Get<Button>(dialog, "bRemove").PerformClick();
            Get<Button>(dialog, "bOK").PerformClick();
            Assert.That(dialog.DialogResult, Is.EqualTo(DialogResult.OK));
            Same("data-sources.rdl", Written(draw));
        }

        [Test]
        public void TheDataSetDialog_WritesTheSameDataSet()
        {
            DesignXmlDraw draw = Draw();
            using var dialog = new PropertyDialog(draw, new List<XmlNode> { Named(draw, "Sales") }, PropertyTypeEnum.DataSets);
            DataSetsCtl editor = Get<List<UserControl>>(dialog, "_TabPanels").OfType<DataSetsCtl>().Single();
            Get<TextBox>(editor, "tbDSName").Text = "Orders";
            Get<ComboBox>(editor, "cbDataSource").SelectedIndex = 1;
            editor.DSV.Fields.Rows.Add("Share", "", "=Fields!Total.Value / 10", "System.Decimal");
            editor.DSV.Fields.Rows.RemoveAt(0);
            editor.DSV.QueryParameters.Rows.Add("@Least", "=1");
            Get<Button>(dialog, "bOK").PerformClick();
            Assert.That(dialog.DialogResult, Is.EqualTo(DialogResult.OK));
            Same("data-set.rdl", Written(draw));
        }

        [TestCase("Title")]
        [TestCase("Box")]
        [TestCase("Rule")]
        [TestCase("Logo")]
        [TestCase("Sub")]
        [TestCase("Regions")]
        [TestCase("Trend")]
        [TestCase("Cross")]
        [TestCase("SalesTable")]
        public void ThePropertiesOfAnItem_AreWrittenTheSame(string item)
        {
            DesignXmlDraw draw = Draw();
            using var dialog = new PropertyDialog(draw, new List<XmlNode> { Named(draw, item) }, PropertyTypeEnum.ReportItems);
            PositionCtl position = Get<List<UserControl>>(dialog, "_TabPanels").OfType<PositionCtl>().Single();
            Get<TextBox>(position, "tbLeft").Text = "0.5in";
            Get<Button>(dialog, "bOK").PerformClick();
            Same("properties-" + item + ".rdl", Written(draw));
        }

        [Test]
        public void TheReportsProperties_AreWrittenTheSame()
        {
            DesignXmlDraw draw = Draw();
            using var dialog = new PropertyDialog(draw, null, PropertyTypeEnum.Report);
            ReportCtl report = Get<List<UserControl>>(dialog, "_TabPanels").OfType<ReportCtl>().Single();
            Get<TextBox>(report, "tbReportAuthor").Text = "Someone else";
            Get<Button>(dialog, "bOK").PerformClick();
            Same("properties-report.rdl", Written(draw));
        }

        [Test]
        public void ANewTableMatrixAndChart_AreWrittenTheSame()
        {
            DesignXmlDraw draw = Draw();
            XmlNode body = draw.ReportDocument.SelectSingleNode("//*[local-name()='Body']");

            using (var table = new DialogNewTable(draw, body))
            {
                Get<Button>(table, "bAllRight").PerformClick();
                Get<CheckedListBox>(table, "lbTableColumns").SetItemChecked(1, true);
                Get<CheckBox>(table, "chkGrandTotals").Checked = true;
                Same("new-table.xml", table.TableXml);
                Get<RadioButton>(table, "rbVert").Checked = true;
                Same("new-table-down.xml", table.TableXml);
            }
            using (var matrix = new DialogNewMatrix(draw, body))
            {
                Get<ListBox>(matrix, "lbFields").SelectedIndex = 0;
                Get<Button>(matrix, "bColumn").PerformClick();
                Get<ListBox>(matrix, "lbFields").SelectedIndex = 0;
                Get<Button>(matrix, "bRowSelect").PerformClick();
                Get<ComboBox>(matrix, "cbMatrixCell").Text = "=Sum(Fields!Total.Value)";
                Same("new-matrix.xml", matrix.MatrixXml);
            }
            using (var chart = new DialogNewChart(draw, body))
            {
                Get<ListBox>(chart, "lbFields").SelectedIndex = 0;
                Get<Button>(chart, "bCategory").PerformClick();
                Get<ComboBox>(chart, "cbChartData").Text = "=Sum(Fields!Total.Value)";
                Same("new-chart.xml", chart.ChartXml);
            }
        }
    }
}
