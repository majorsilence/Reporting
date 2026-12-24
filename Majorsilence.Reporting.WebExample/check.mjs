// Runs the web example and, in headless Chrome, edits a report on its Designer page and saves it on the server.
//
//   dotnet build/build.cs -- --target=BrowserDesigner
//   dotnet build -c Release
//   node check.mjs [--screenshot=<file.png>]
//
// It needs Node 22+ and Chrome or Chromium; see ../Examples/Hosting/Shared/browser-page.mjs.

import { spawn } from "node:child_process";
import { copyFileSync, existsSync, readFileSync, rmSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { check, expect, sleep } from "../Examples/Hosting/Shared/browser-page.mjs";

const folder = dirname(fileURLToPath(import.meta.url));
const report = join(folder, "Reports", "browser-check.rdl");     // a copy: the example's own stays as it is

const app = spawn("dotnet", ["bin/Release/net10.0/Majorsilence.Reporting.WebExample.dll", "--urls", "http://127.0.0.1:0"],
    { cwd: folder, env: { ...process.env, ASPNETCORE_ENVIRONMENT: "Development" }, stdio: ["ignore", "pipe", "inherit"] });
process.on("exit", () => { app.kill(); rmSync(report, { force: true }); });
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
});

process.exit(0);     // the web example is still running: this stops it
