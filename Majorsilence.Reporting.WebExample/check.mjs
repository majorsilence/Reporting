// Runs the web example and, in headless Chrome, edits a report on its Designer page and saves it on the server, and
// shows reports on its Viewer page.
//
//   dotnet build/build.cs -- --target=BrowserDesigner
//   dotnet build/build.cs -- --target=BrowserViewer
//   dotnet build -c Release
//   node check.mjs [--screenshot=<file.png>]
//
// It needs Node 22+ and Chrome or Chromium; see ../Examples/Hosting/Shared/browser-page.mjs.

import { spawn } from "node:child_process";
import { copyFileSync, existsSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { check, expect, sleep } from "../Examples/Hosting/Shared/browser-page.mjs";

const ownReport = `<Report xmlns="http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"><Width>5in</Width>
    <ReportParameters><ReportParameter Name="Names"><DataType>String</DataType><MultiValue>true</MultiValue></ReportParameter></ReportParameters>
    <Body><Height>1in</Height><ReportItems><Textbox Name="T"><Width>4in</Width><Height>.3in</Height><Value>=Join(Parameters!Names.Value, " and ")</Value></Textbox></ReportItems></Body></Report>`;

// Its code uses what the browser app would not have if publishing trimmed it. The box is green when all of it is right.
const code = `
Private Shared ReadOnly names As New System.Collections.Generic.Dictionary(Of String, Integer) From {{"one", 1}, {"two", 2}}
Public Function Wrong(ByVal amount As Double) As String
    Dim bad As String = ""
    If Strings.StrReverse("abc") & StrDup(2, "x") & UCase(Mid("hello", 2, 3)) <> "cbaxxELL" Then bad &= "text "
    If Format(amount, "#,##0.00") <> "1,234.50" OrElse FormatNumber(amount, 1) <> "1,234.5" Then bad &= "format "
    If DateDiff(DateInterval.Day, #1/1/2026#, DateSerial(2026, 3, 1)) <> 59 OrElse Weekday(#1/4/2026#) <> 1 Then bad &= "dates "
    If CDec("12.5") + CInt("3") <> 15.5D OrElse Not IsNumeric("7") OrElse Math.Round(2.567, 2) <> 2.57 Then bad &= "numbers "
    If names("two") <> 2 OrElse System.Linq.Enumerable.Sum(New Integer() {1, 2, 3}) <> 6 Then bad &= "collections "
    If System.Text.RegularExpressions.Regex.Replace("a1b22", "[0-9]+", "-") <> "a-b-" Then bad &= "regex "
    If String.Join("|", "c,a,b".Split(","c)) <> "c|a|b" OrElse "x,y" Like "x*" = False Then bad &= "strings "
    If New System.Text.StringBuilder("a").Insert(0, 5).Append(True).ToString() <> "5aTrue" Then bad &= "builder "
    Dim late As Object = Report.Parameters!Who
    If late.Value.ToString() <> "Tom" OrElse Report.Globals!PageNumber < 0 Then bad &= "report "
    Try
        Throw New ArgumentException("x")
    Catch e As ArgumentException When e.Message = "x"
    End Try
    Return bad
End Function`.replaceAll("&", "&amp;").replaceAll("<", "&lt;");
const codeReport = `<Report xmlns="http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"><Width>5in</Width>
    <ReportParameters><ReportParameter Name="Who"><DataType>String</DataType><DefaultValue><Values><Value>Tom</Value></Values></DefaultValue></ReportParameter></ReportParameters>
    <Body><Height>3in</Height><ReportItems><Textbox Name="T"><Width>4in</Width><Height>1in</Height><Value>=Code.Wrong(1234.5)</Value>
    <Style><BackgroundColor>=IIf(Code.Wrong(1234.5) = "", "Lime", "Yellow")</BackgroundColor></Style></Textbox></ReportItems></Body><Code>${code}</Code></Report>`;

const folder = dirname(fileURLToPath(import.meta.url));
const report = join(folder, "Reports", "browser-check.rdl");     // a copy: the example's own stays as it is

const reportWithCode = join(folder, "Reports", "browser-check-code.rdl");

const app = spawn("dotnet", ["bin/Release/net10.0/Majorsilence.Reporting.WebExample.dll", "--urls", "http://127.0.0.1:0"],
    { cwd: folder, env: { ...process.env, ASPNETCORE_ENVIRONMENT: "Development" }, stdio: ["ignore", "pipe", "inherit"] });
process.on("exit", () => { app.kill(); rmSync(report, { force: true }); rmSync(reportWithCode, { force: true }); });
const site = await new Promise((done, fail) => {
    let text = "";
    app.stdout.on("data", chunk => {
        text += chunk;
        const match = /Now listening on: (http:\S+)/.exec(text);
        if (match) done(match[1]);
    });
    app.on("exit", code => fail(new Error(`The web example ended (${code}): ${text}`)));
    setTimeout(() => fail(new Error(`The web example did not start: ${text}`)), 30_000).unref();
});
copyFileSync(join(folder, "Reports", "SimpleSalesReport.rdl"), report);
writeFileSync(reportWithCode, codeReport);

await check("BROWSER-EXAMPLE-CHECK", null, async page => {
    const { send, evaluate, until, find, click, clickAt } = page;
    const key = async (name, code, modifiers = 0) => {
        for (const type of ["keyDown", "keyUp"])
            await send("Input.dispatchKeyEvent", { type, key: name, code: name.length === 1 ? "Key" + name.toUpperCase() : name, windowsVirtualKeyCode: code, modifiers });
    };
    const ctrl = 2;
    const rdl = () => evaluate(`document.querySelector("majorsilence-report-designer").getRdl()`);
    const status = () => evaluate(`document.getElementById("status").value`);

    await page.step("design a report and save it on the server", async () => {
        await send("Page.navigate", { url: site + "/Home/Designer" });
        page.frame = `document.querySelector("majorsilence-report-designer")?.shadowRoot?.querySelector("iframe")`;
        await until("the designer", () => find("Edit.Paste"), 90_000);
        await until("the first report", async () => /Fabrikam/.test(await rdl()));
        await evaluate(`document.getElementById("name").value = "browser-check"; document.getElementById("open").click()`);

        // the text under the title
        await until("an item to be selected", async () => {
            const surface = await find("dcDesign");
            await clickAt(surface.x + 150, surface.y + 47);
            await sleep(700);
            return find("ctlEditTextbox", "textbox");
        });
        await click("ctlEditTextbox", false, undefined, "textbox");
        await key("a", 65, ctrl);
        await page.type("Saved on the server");
        await key("Enter", 13);
        await until("the edit", async () => /Saved on the server/.test(await rdl()));
        await key("s", 83, ctrl);
        await until("the page to say it is saved", async () => await status() === "Saved as browser-check.");
        expect(existsSync(report) && /Saved on the server/.test(readFileSync(report, "utf8")), "the server does not have the edit");

        const views = await find("tcEHP");
        await clickAt(views.x + 183, views.y + 12);     // Preview
        await sleep(2500);
        if (page.screenshotFile) await page.saveScreenshot(page.screenshotFile);
    });

    await page.step("preview a report that queries the server's database", async () => {
        await evaluate(`{
            window.queries = [];
            const send = window.fetch;
            window.fetch = async (url, options) => {
                const response = await send(url, options);
                if (url === "/report-queries") window.queries.push({ sent: JSON.parse(options.body), answer: await response.clone().json() });
                return response;
            };
            document.getElementById("name").value = "ProductsFromDatabase"; document.getElementById("open").click();
        }`);
        await until("the report", async () => /MinPrice/.test(await rdl()));
        const views = await find("tcEHP");
        await clickAt(views.x + 183, views.y + 12);     // Preview
        const query = await until("the rows", () => evaluate(`window.queries.find(q => !q.sent.schemaOnly)`));
        expect(query.sent.connection === "Northwind" && !/Data Source/.test(JSON.stringify(query)), "the browser sends more than the connection's name");
        expect(query.sent.parameters[0].value === "50" && !/50/.test(query.sent.commandText), "the parameter is not bound");
        expect(query.answer.rows.length === 7, `the query has ${query.answer.rows.length} rows, not 7`);
        await until("the rows to be drawn", () => page.look(`let n = 0;
            for (let y = 420; y < 560; y++) for (let x = 60; x < 780; x++) if (pixels[(y * width + x) * 4] < 60) n++;
            return n > 300;`));
        if (page.screenshotFile) await page.saveScreenshot(page.screenshotFile.replace(/(\.png)?$/, "-query.png"));
    });

    await page.step("show reports with the server's data in the viewer", async () => {
        await send("Page.navigate", { url: site + "/Home/Viewer" });
        const viewer = `document.querySelector("majorsilence-report-viewer")`;
        await until("the viewer page", () => evaluate(`!!${viewer}?.shadowRoot && document.readyState === "complete"`), 30_000);
        await evaluate(`{
            window.requests = [];
            const send = window.fetch;
            window.fetch = async (url, options) => {
                const response = await send(url, options);
                if (String(url).startsWith("/report-viewer")) window.requests.push({ url, sent: options.body, answer: await response.clone().text() });
                return response;
            };
        }`);
        page.frame = `${viewer}?.shadowRoot?.querySelector("iframe")`;
        const pages = () => evaluate(`${viewer}.pageCount()`);
        await until("the named report", async () => await find("Viewer.Export") && await pages() >= 1, 90_000);
        await evaluate(`document.getElementById("name").value = "ProductsFromDatabase"; document.getElementById("open").click()`);
        const rows = async count => until(`${count} rows`, () => evaluate(`window.requests.some(r => r.sent && !JSON.parse(r.sent).schemaOnly
            && JSON.parse(r.sent).report === "ProductsFromDatabase" && JSON.parse(r.answer).rows.length === ${count})`), 30_000);
        await rows(7);
        await evaluate(`${viewer}.loadReport("ProductsFromDatabase", { MinPrice: 100 })`);
        await rows(2);
        expect(!/SELECT|Data Source=/.test(await evaluate(`JSON.stringify(window.requests)`)), "the browser gets a query or connection string");
        await sleep(1000);
        if (page.screenshotFile) await page.saveScreenshot(page.screenshotFile.replace(/(\.png)?$/, "-viewer.png"));

        const refused = await evaluate(`${viewer}.loadReport("Nothing").then(() => "", e => e.message)`);
        expect(/no report 'Nothing'/.test(refused), `a report that is not there: ${refused}`);
        await until("Chrome to log the 404", () => page.problems.some(p => p.includes("name=Nothing")));
        page.problems.splice(0, page.problems.length, ...page.problems.filter(p => !p.includes("name=Nothing")));
        expect(await evaluate(`!${viewer}.shadowRoot.querySelector("p").hidden`), "the page does not say why there is no report");
        // The page's own report, with a parameter of several values.
        await evaluate(`${viewer}.loadRdl(${JSON.stringify(ownReport)}, { Names: ["one", 'tw"o'] })`);
        expect(await pages() === 1 && await evaluate(`${viewer}.shadowRoot.querySelector("p").hidden`), "the page's own report is not shown");
    });

    await page.step("run a report's code, which the server compiles", async () => {
        await evaluate(`document.querySelector("majorsilence-report-viewer").loadReport("browser-check-code")`);
        await sleep(1000);
        if (page.screenshotFile) await page.saveScreenshot(page.screenshotFile.replace(/(\.png)?$/, "-code.png"));
        await until("the code's results to be right", () => page.look(`let n = 0;
            for (let i = 0; i < pixels.length; i += 4) if (pixels[i] === 0 && pixels[i + 1] === 255 && pixels[i + 2] === 0) n++;
            return n > 5000;`));
    });
});

process.exit(0);     // the web example is still running: this stops it
