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

const folder = dirname(fileURLToPath(import.meta.url));
const report = join(folder, "Reports", "browser-check.rdl");     // a copy: the example's own stays as it is


// A report with a picture that is a file of the server's, and a blue box that leads to a second one: green when it gets its parameter.
const box = (color, more = "") => `<Textbox Name="B"><Top>1.2in</Top><Width>2in</Width><Height>1in</Height><Value/><Style><BackgroundColor>${color}</BackgroundColor></Style>${more}</Textbox>`;
const drillReport = (items, more = "") => `<Report xmlns="http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"><Width>5in</Width>${more}
    <Body><Height>3in</Height><ReportItems>${items}</ReportItems></Body></Report>`;
const drillFiles = {
    "browser-check-list.rdl": drillReport(`<Image Name="I"><Width>2in</Width><Height>1in</Height><Source>External</Source><Value>browser-check.bmp</Value><Sizing>Fit</Sizing></Image>`
        + box("Blue", `<Action><Drillthrough><ReportName>browser-check-detail</ReportName><Parameters><Parameter Name="Who"><Value>="Tom &amp; Jo"</Value></Parameter></Parameters></Drillthrough></Action>`)),
    "browser-check-detail.rdl": drillReport(box(`=IIf(Parameters!Who.Value = "Tom &amp; Jo", "Lime", "Red")`),
        `<ReportParameters><ReportParameter Name="Who"><DataType>String</DataType></ReportParameter></ReportParameters>`),
    // One pixel of magenta.
    "browser-check.bmp": Buffer.from("424d3a0000000000000036000000280000000100000001000000010018000000000004000000000000000000000000000000000000" + "00" + "ff00ff00", "hex"),
};

const app = spawn("dotnet", ["bin/Release/net10.0/Majorsilence.Reporting.WebExample.dll", "--urls", "http://127.0.0.1:0"],
    { cwd: folder, env: { ...process.env, ASPNETCORE_ENVIRONMENT: "Development" }, stdio: ["ignore", "pipe", "inherit"] });
process.on("exit", () => { app.kill(); rmSync(report, { force: true });
    for (const name of Object.keys(drillFiles)) rmSync(join(folder, "Reports", name), { force: true }); });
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
for (const [name, content] of Object.entries(drillFiles)) writeFileSync(join(folder, "Reports", name), content);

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

        // The middle of what is drawn in a colour; null until there is much of it.
        const middle = (what, [r, g, b]) => until(what, () => page.look(`let n = 0, sx = 0, sy = 0;
            for (let i = 0; i < pixels.length; i += 4)
                if (pixels[i] === ${r} && pixels[i + 1] === ${g} && pixels[i + 2] === ${b}) { n++; sx += i / 4 % width; sy += Math.floor(i / 4 / width); }
            return n > 5000 ? [sx / n, sy / n] : null;`));
        await evaluate(`${viewer}.loadReport("browser-check-list")`);
        await middle("the server's picture", [255, 0, 255]);
        await clickAt(...await middle("the box that leads to a report", [0, 0, 255]));
        await middle("the report it leads to, with its parameter", [0, 255, 0]);

        const refused = await evaluate(`${viewer}.loadReport("Nothing").then(() => "", e => e.message)`);
        expect(/no report 'Nothing'/.test(refused), `a report that is not there: ${refused}`);
        await until("Chrome to log the 404", () => page.problems.some(p => p.includes("name=Nothing")));
        page.problems.splice(0, page.problems.length, ...page.problems.filter(p => !p.includes("name=Nothing")));
        expect(await evaluate(`!${viewer}.shadowRoot.querySelector("p").hidden`), "the page does not say why there is no report");
        // The page's own report, with a parameter of several values.
        await evaluate(`${viewer}.loadRdl(${JSON.stringify(ownReport)}, { Names: ["one", 'tw"o'] })`);
        expect(await pages() === 1 && await evaluate(`${viewer}.shadowRoot.querySelector("p").hidden`), "the page's own report is not shown");
    });
});

process.exit(0);     // the web example is still running: this stops it
