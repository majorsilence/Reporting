using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A value is in the RTF output as it is in the report. RTF ends a control word at the first
    /// character that cannot be part of it, so one written straight before text takes the letters,
    /// or the number, that follow: "\linetown" is not a line break and "town" but an unknown word,
    /// which a reader skips. "TOWN", a break and "town1" read as "TOWN1".
    /// </summary>
    [TestFixture]
    public class RtfTextTests
    {
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            RdlEngineConfig.RdlEngineConfigInit();
            _folder = Path.Combine(Path.GetTempPath(), $"rdl-rtf-text-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_folder);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_folder, recursive: true); }
            catch (IOException) { }
        }

        [TestCase("TOWN\ntown1-ADD1\nNorth", TestName = "Rtf_ALineStartingWithALetter_IsKept")]
        [TestCase("TOTAL\n25", TestName = "Rtf_ALineStartingWithADigit_IsKept")]
        [TestCase("TOTAL\n-25.50", TestName = "Rtf_ALineStartingWithAMinusSign_IsKept")]
        [TestCase("TOTAL\n indented\n   more", TestName = "Rtf_ALineStartingWithSpaces_KeepsThem")]
        [TestCase("a\n\nb\n", TestName = "Rtf_EmptyLines_AreKept")]
        [TestCase("a\n{b}\n\\c", TestName = "Rtf_ALineStartingWithABraceOrBackslash_IsKept")]
        [TestCase("a\n\u00e92\u20ac5 b", TestName = "Rtf_CharactersOutsideAscii_AreKeptWithWhatFollows")]
        public async Task AValue_ReadsBackAsItIs(string value)
        {
            Assert.Multiple(async () =>
            {
                Assert.That(ReadText(await Rtf(value)), Is.EqualTo(value));
                Assert.That(ReadText(await Rtf(value.Replace("\n", "\r\n"))), Is.EqualTo(value), "with CR LF");
            });
        }

        private async Task<string> Rtf(string value)
        {
            string data = Path.Combine(_folder, "data.json");
            File.WriteAllText(data, JsonSerializer.Serialize(new[] { new { Note = value } }));
            string rdl = $"""
                <?xml version="1.0" encoding="utf-8"?>
                <Report xmlns="http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition">
                  <PageWidth>8.5in</PageWidth><PageHeight>11in</PageHeight><Width>400pt</Width>
                  <DataSources><DataSource Name="Json"><ConnectionProperties><DataProvider>Json</DataProvider>
                    <ConnectString>file={data}</ConnectString></ConnectionProperties></DataSource></DataSources>
                  <DataSets><DataSet Name="Notes"><Query><DataSourceName>Json</DataSourceName><CommandText>columns=Note</CommandText></Query>
                    <Fields><Field Name="Note"><DataField>Note</DataField></Field></Fields></DataSet></DataSets>
                  <Body><Height>50pt</Height><ReportItems>
                    <Textbox Name="Note"><Top>0pt</Top><Left>0pt</Left><Width>300pt</Width><Height>12pt</Height>
                      <CanGrow>true</CanGrow><Value>=First(Fields!Note.Value, "Notes")</Value></Textbox>
                  </ReportItems></Body>
                </Report>
                """;
            using var report = await new RDLParser(rdl) { Folder = _folder }.Parse();
            await report.RunGetData(null);
            Assert.That(report.ErrorMaxSeverity, Is.LessThanOrEqualTo(4));
            string path = Path.Combine(_folder, "out.rtf");
            using (var sg = new OneFileStreamGen(path, true))
                await report.RunRender(sg, OutputPresentationType.RTF);
            return File.ReadAllText(path);
        }

        /// <summary>
        /// The text of the document as an RTF reader has it: a control word is its letters, a
        /// number if one follows, and one space if that does; words it does not know are skipped.
        /// </summary>
        private static string ReadText(string rtf)
        {
            var text = new StringBuilder();
            int depth = 0, skipBelow = int.MaxValue;     // the header's groups hold no text of the document
            for (int i = 0; i < rtf.Length; i++)
            {
                char c = rtf[i];
                if (c == '{')
                    depth++;
                else if (c == '}')
                {
                    if (--depth < skipBelow)
                        skipBelow = int.MaxValue;
                }
                else if (c == '\r' || c == '\n')
                    continue;
                else if (c != '\\')
                    Add(c.ToString());
                else if (!char.IsAsciiLetter(rtf[i + 1]))
                    Add(rtf[++i].ToString());
                else
                {
                    int start = ++i;
                    while (char.IsAsciiLetter(rtf[i]))
                        i++;
                    string word = rtf[start..i];
                    int number = i;
                    if (rtf[i] == '-' && char.IsAsciiDigit(rtf[i + 1]))
                        i++;
                    while (char.IsAsciiDigit(rtf[i]))
                        i++;
                    string parameter = rtf[number..i];
                    if (rtf[i] != ' ')
                        i--;

                    if (word is "info" or "fonttbl" or "colortbl" && skipBelow == int.MaxValue)
                        skipBelow = depth;
                    else if (word == "line")
                        Add("\n");
                    else if (word == "tab")
                        Add("\t");
                    else if (word == "u")
                    {
                        Add(((char)int.Parse(parameter, CultureInfo.InvariantCulture)).ToString());
                        i++;    // the character for readers without Unicode
                    }
                }
            }
            return text.ToString();

            void Add(string s)
            {
                if (skipBelow == int.MaxValue)
                    text.Append(s);
            }
        }
    }
}
