#if NET8_0_OR_GREATER
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace ReportTests
{
    /// <summary>
    /// The records of a List are as far apart as the List is tall, whatever its items say of their own
    /// height. An item without a Height is as tall as what is left of the List below its Top (a line
    /// without one is level); it was counted as nothing when the space below the items was worked out,
    /// so that the records of a List that held one were up to twice as far apart. Also for a one-cell
    /// Tablix, which is read as a List with NativeTablix on and off.
    /// </summary>
    [TestFixture(true)]
    [TestFixture(false)]
    public class ListItemHeightTests
    {
        private const string Ns2005 = "http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition";
        private const string Ns2008 = "http://schemas.microsoft.com/sqlserver/reporting/2008/01/reportdefinition";
        private const float PageHeight = 200;

        private readonly bool _native;

        public ListItemHeightTests(bool native) => _native = native;

        [OneTimeSetUp]
        public void Init() => RdlEngineConfig.RdlEngineConfigInit();

        #region The report

        private static string Report(string ns, string region) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""{ns}"">
  <Width>200pt</Width>
  <PageHeight>{PageHeight}pt</PageHeight><PageWidth>300pt</PageWidth>
  <TopMargin>0pt</TopMargin><BottomMargin>0pt</BottomMargin>
  <DataSources><DataSource Name=""D""><ConnectionProperties><DataProvider>SQL</DataProvider><ConnectString /></ConnectionProperties></DataSource></DataSources>
  <DataSets><DataSet Name=""Data"">
    <Query><DataSourceName>D</DataSourceName><CommandText>none</CommandText></Query>
    <Fields>
      <Field Name=""V""><DataField>V</DataField></Field>
      <Field Name=""N""><DataField>N</DataField><TypeName>Int32</TypeName></Field>
    </Fields>
  </DataSet></DataSets>
  <EmbeddedImages><EmbeddedImage Name=""Dot""><MIMEType>image/png</MIMEType><ImageData>iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==</ImageData></EmbeddedImage></EmbeddedImages>
  <Body><Height>100pt</Height><ReportItems>{region}</ReportItems></Body>
</Report>";

        private const string ByName = "<GroupExpressions><GroupExpression>=Fields!V.Value</GroupExpression></GroupExpressions>";

        private static string List(string items, int height, bool grouped, string style = "") => Report(Ns2005, $@"<List Name=""L"">
              <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>{height}pt</Height>{style}
              {(grouped ? $@"<Grouping Name=""ByName"">{ByName}</Grouping>" : "")}
              <ReportItems>{items}</ReportItems>
            </List>");

        // As Microsoft's designers write a List. Several items stand in a rectangle there.
        private static string OneCellTablix(string items, int height, bool grouped)
        {
            if (XElement.Parse($"<Items>{items}</Items>").Elements().Count() > 1)
                items = $@"<Rectangle Name=""Card""><ReportItems>{items}</ReportItems></Rectangle>";
            return Report(Ns2008, $@"<Tablix Name=""T"">
              <TablixBody>
                <TablixColumns><TablixColumn><Width>200pt</Width></TablixColumn></TablixColumns>
                <TablixRows><TablixRow><Height>{height}pt</Height><TablixCells><TablixCell><CellContents>{items}</CellContents></TablixCell></TablixCells></TablixRow></TablixRows>
              </TablixBody>
              <TablixColumnHierarchy><TablixMembers><TablixMember /></TablixMembers></TablixColumnHierarchy>
              <TablixRowHierarchy><TablixMembers><TablixMember>
                <Group Name=""{(grouped ? "ByName" : "Details")}"">{(grouped ? ByName : "")}</Group>
              </TablixMember></TablixMembers></TablixRowHierarchy>
              <DataSetName>Data</DataSetName><Top>0pt</Top><Left>0pt</Left><Width>200pt</Width><Height>{height}pt</Height>
            </Tablix>");
        }

        private const string Name = "<Value>=Fields!V.Value</Value>";
        private const string CanGrow = "<CanGrow>true</CanGrow>";
        private const string Padding = "<Style><PaddingTop>4pt</PaddingTop><PaddingBottom>2pt</PaddingBottom></Style>";

        private static string Text(string place, string contents = Name, string name = "Name") => $@"<Textbox Name=""{name}"">{place}{contents}</Textbox>";

        #endregion

        private async Task<Pages> Print(string rdl, params string[] names)
        {
            var report = await new RDLParser(rdl) { SkipDatabaseSchemaValidation = true, NativeTablix = _native }.Parse();
            Assert.That(report.ErrorMaxSeverity, Is.LessThan(4));
            Assert.That(report.ReportDefinition.Body.ReportItems.Items.Single(), Is.TypeOf<List>());

            var table = new DataTable();
            table.Columns.Add("V", typeof(string));
            table.Columns.Add("N", typeof(int));
            foreach (string name in names)
                table.Rows.Add(name, table.Rows.Count);
            await report.DataSets["Data"].SetData(table);
            await report.RunGetData(null);
            return await report.BuildPages();
        }

        private static string[] Names(int count) => Enumerable.Range(0, count).Select(i => "name " + (char)('a' + i)).ToArray();

        // Long enough to grow out of any of the lists here, and to leave room on the page for the next record.
        private static readonly string LongName = "b " + string.Join(" ", Enumerable.Repeat("grows", 30));

        private static List<(int Page, PageItem Item)> Items(Pages pages) =>
            pages.Cast<Page>().SelectMany((p, i) => p.Cast<PageItem>().Select(item => (i + 1, item))).ToList();

        private static List<(int Page, PageText Item)> Texts(Pages pages) =>
            Items(pages).Where(i => i.Item is PageText).Select(i => (i.Page, (PageText)i.Item)).ToList();

        private static string[] Layout(Pages pages) =>
            Items(pages).Select(i => FormattableString.Invariant($"page {i.Page} {i.Item.GetType().Name} at {i.Item.X:0.##},{i.Item.Y:0.##}, {i.Item.W:0.##} by {i.Item.H:0.##}")).ToArray();

        private static float Bottom(PageItem item) => item.Y + item.H;

        #region An item without a Height

        // The items, where (n) is the Height of one that is n points from the top of the List.
        private static IEnumerable<(string What, string Items, bool In2008, bool NeedsGroup)> Unsized()
        {
            yield return ("a textbox", Text("(0)"), true, false);
            yield return ("a textbox with a Top", Text("<Top>5pt</Top>(5)"), true, false);
            yield return ("a textbox that can grow", Text("(0)", CanGrow + Name), true, false);
            yield return ("a textbox with a Top that can grow", Text("<Top>5pt</Top>(5)", CanGrow + Name), true, false);
            yield return ("a padded textbox that can grow", Text("(0)", CanGrow + Padding + Name), true, false);
            yield return ("a textbox below another", Text("<Height>5pt</Height>") + Text("<Top>5pt</Top>(5)", name: "Below"), true, false);
            yield return ("a textbox beside one that can grow", Text("<Width>90pt</Width><Height>15pt</Height>", CanGrow + Name) + Text("<Left>100pt</Left>(0)", name: "Beside"), true, false);
            yield return ("an image", "<Image Name=\"Name\">(0)<Width>50pt</Width><Source>Embedded</Source><Value>Dot</Value><Sizing>Fit</Sizing></Image>", true, false);
            yield return ("a rectangle", $"<Rectangle Name=\"Box\"><Top>5pt</Top>(5)<ReportItems>{Text("<Height>10pt</Height>")}</ReportItems></Rectangle>", false, false);
            yield return ("a list", $"<List Name=\"Inner\"><DataSetName>Data</DataSetName><Top>5pt</Top>(5)<ReportItems>{Text("<Height>10pt</Height>")}</ReportItems></List>", false, true);
            yield return ("a chart", @"<Chart Name=""C""><DataSetName>Data</DataSetName>(0)<Type>Column</Type><Subtype>Plain</Subtype>
                <CategoryGroupings><CategoryGrouping><DynamicCategories><Grouping Name=""Category""><GroupExpressions><GroupExpression>=Fields!V.Value</GroupExpression></GroupExpressions></Grouping></DynamicCategories></CategoryGrouping></CategoryGroupings>
                <ChartData><ChartSeries><DataPoints><DataPoint><DataValues><DataValue><Value>=Sum(Fields!N.Value)</Value></DataValue></DataValues></DataPoint></DataPoints></ChartSeries></ChartData></Chart>", false, true);
        }

        private static IEnumerable<TestCaseData> UnsizedItems() =>
            from i in Unsized()
            from in2008 in new[] { false, true }
            from grouped in new[] { false, true }
            from height in new[] { 20, 40, 60 }
            where (i.In2008 || !in2008) && (grouped || !i.NeedsGroup)
            select new TestCaseData(i.Items, in2008, grouped, height).SetArgDisplayNames(i.What, in2008 ? "2008" : "2005", grouped ? "grouped" : "records", height + "pt");

        private static string Filled(string items, bool in2008, bool grouped, int height, bool sized)
        {
            foreach (int top in new[] { 0, 5 })
                items = items.Replace($"({top})", sized ? $"<Height>{height - top}pt</Height>" : "");
            return in2008 ? OneCellTablix(items, height, grouped) : List(items, height, grouped);
        }

        // Where RDL has it that an item without a Height reaches down to the end of what holds it.
        [TestCaseSource(nameof(UnsizedItems))]
        public async Task AnItemWithoutAHeight_PrintsAsOneThatSaysIt(string items, bool in2008, bool grouped, int height)
        {
            foreach (var names in new[] { Names(1), Names(12), new[] { "a", LongName, "c", "d" } })
            {
                using var unsized = await Print(Filled(items, in2008, grouped, height, sized: false), names);
                using var sized = await Print(Filled(items, in2008, grouped, height, sized: true), names);

                Assert.That(Layout(unsized), Is.EqualTo(Layout(sized)));
            }
        }

        [TestCaseSource(nameof(UnsizedItems))]
        public async Task TheRecords_AreAsFarApartAsTheListIsTall(string items, bool in2008, bool grouped, int height)
        {
            using var pages = await Print(Filled(items, in2008, grouped, height, sized: false), Names(12));

            int perPage = (int)PageHeight / height;
            var tops = Items(pages).GroupBy(i => (i.Page, Record: (int)(i.Item.Y / height)))
                .Select(g => (g.Key.Page, Top: g.Min(i => i.Item.Y))).ToArray();
            float first = tops.First().Top;
            Assert.That(first, Is.LessThanOrEqualTo(5));
            Assert.That(tops, Is.EqualTo(Enumerable.Range(0, 12).Select(i => (i / perPage + 1, first + i % perPage * height)).ToArray()));
        }

        [Test]
        public async Task TheBorderOfARecord_IsAsTallAsTheList([Values(20, 40)] int height)
        {
            using var pages = await Print(List(Text(""), height, false, "<Style><BorderStyle><Default>Solid</Default></BorderStyle></Style>"), Names(3));

            Assert.That(Items(pages).Where(i => i.Item is PageRectangle).Select(i => (i.Item.Y, i.Item.H)),
                Is.EqualTo(Enumerable.Range(0, 3).Select(i => ((float)i * height, (float)height))));
        }

        #endregion

        #region Text that grows

        // The text fills the List, so there is no space below it to keep.
        [Test]
        public async Task TextThatGrows_EndsWhereTheNextRecordStarts([Values] bool in2008, [Values] bool grouped, [Values(0, 5)] int top, [Values] bool padded)
        {
            string item = Text(top == 0 ? "" : $"<Top>{top}pt</Top>", CanGrow + (padded ? Padding : "") + Name);
            using var pages = await Print(in2008 ? OneCellTablix(item, 20, grouped) : List(item, 20, grouped), "a", LongName, "c");

            var texts = Texts(pages).Select(t => t.Item).ToList();
            Assert.That(pages.PageCount, Is.EqualTo(1));
            Assert.That(texts[1].H, Is.GreaterThan(40));
            Assert.That(texts[2].Y - top, Is.EqualTo(Bottom(texts[1])).Within(0.01));
        }

        // The List is 40pt tall and its items end 28pt (or, with the textbox below, 0pt) above its end.
        [Test]
        public async Task TheSpaceBelowTheItems_IsKept([Values] bool in2008, [Values] bool grouped, [Values] bool unsizedBelow)
        {
            string items = Text("<Height>10pt</Height>", CanGrow + Name)
                + (unsizedBelow ? Text("<Top>10pt</Top>", "<Value>below</Value>", "Below") : "<Line Name=\"Rule\"><Top>12pt</Top><Width>100pt</Width></Line>");
            using var pages = await Print(in2008 ? OneCellTablix(items, 40, grouped) : List(items, 40, grouped), "a", LongName, "c");

            var names = Texts(pages).Select(t => t.Item).Where(t => t.Text != "below").ToList();
            Assert.That(pages.PageCount, Is.EqualTo(1));
            Assert.That(names[1].H, Is.GreaterThan(40));
            for (int i = 0; i < 2; i++)
                Assert.That(names[i + 1].Y - names[i].Y, Is.EqualTo(40 + names[i].H - 10).Within(0.01), $"record {i + 1}");
        }

        #endregion

        #region Lines

        private static readonly string[] Lines = { "<Width>100pt</Width>", "<Width>0pt</Width><Height>6pt</Height>", "<Width>100pt</Width><Height>-6pt</Height>" };

        // Where a line ends on the page was added to where it starts, so the records were further apart
        // the further down the page they were.
        [Test]
        public async Task RecordsWithALine_AreAsFarApartAsTheListIsTall([ValueSource(nameof(Lines))] string line, [Values] bool in2008, [Values] bool grouped, [Values(20, 40)] int height)
        {
            string items = Text("<Height>10pt</Height>") + $"<Line Name=\"Rule\"><Top>12pt</Top>{line}</Line>";
            using var pages = await Print(in2008 ? OneCellTablix(items, height, grouped) : List(items, height, grouped), Names(12));

            int perPage = (int)PageHeight / height;
            Assert.That(Texts(pages).Select(t => (t.Page, t.Item.Y)).ToArray(), Is.EqualTo(Enumerable.Range(0, 12).Select(i => (i / perPage + 1, (float)(i % perPage * height))).ToArray()));
        }

        // The text runs on to the next page, with the line below it; the next record is below the line.
        [Test]
        public async Task ARecordThatRunsOnToTheNextPage_EndsAtItsLine()
        {
            string items = Text("<Height>10pt</Height>", CanGrow + Name) + "<Line Name=\"Rule\"><Top>12pt</Top><Width>100pt</Width></Line>";
            using var pages = await Print(List(items, 20, grouped: false), string.Join(" ", Enumerable.Repeat(LongName, 8)), "next");

            var line = (PageLine)Items(pages).First(i => i.Item is PageLine).Item;
            var next = Texts(pages).Single(t => t.Item.Text == "next");
            Assert.That(next.Page, Is.EqualTo(Items(pages).First(i => i.Item is PageLine).Page).And.GreaterThan(1));
            Assert.That(next.Item.Y, Is.EqualTo(line.Y2).Within(0.01));
        }

        #endregion
    }
}
#endif
