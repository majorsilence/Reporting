// Opens the published designer in headless Chrome and designs with it as a person would: edits a report, previews,
// saves and reopens it, uses its dialogs, makes a new report with the wizard, and leaves the page with unsaved work. Then it does the
// same in a page that embeds the designer.
//
//   dotnet publish -c Release
//   node check.mjs [wwwroot folder] [--screenshot=<file.png>]
//
// It fails on a page exception, an error in the console, or at the first step that does not do what it should. It also prints the
// download size and the load time.
//
// It needs Node 22+ and Chrome or Chromium; see ../Shared/browser-page.mjs.

import { writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { check, expect, sleep } from "../Shared/browser-page.mjs";

const timeoutMs = 90_000;

await check("BROWSER-DESIGNER-CHECK", join(dirname(fileURLToPath(import.meta.url)), "bin/Release/net10.0-browser/publish/wwwroot"), async page => {
    const { send, evaluate, until, click, clickAt, find, url } = page;
    // Each step goes on from the one before: the first that fails is the last.
    const step = async (what, act) => { if (page.problems.length === 0) await page.step(what, act); };
    let shown = null;
    page.onLog = text => {
        const match = /DESIGNER-SHOWN: (.+)/.exec(text);
        if (match) shown = { report: match[1], at: performance.now() };
    };
    const visit = async () => {
        shown = null;
        await send("Page.navigate", { url });
        await until("the designer", () => shown, timeoutMs);
        await until("the ribbon", () => find("Edit.Paste"));
    };
    const key = async (name, code, modifiers = 0) => {
        for (const type of ["keyDown", "keyUp"])
            await send("Input.dispatchKeyEvent", { type, key: name, code: name.length === 1 ? "Key" + name.toUpperCase() : name, windowsVirtualKeyCode: code, modifiers });
    };
    // Opens a menu's submenu: a click would close it again.
    const hover = async name => {
        const r = await until(`"${name}" to be on screen`, () => find(name));
        for (const x of [r.x + 50, r.x + 60])
            await send("Input.dispatchMouseEvent", { type: "mouseMoved", x, y: r.y + r.height / 2 });
    };
    const ctrl = 2;
    // Puts text in a text box in place of what is there.
    const enter = async (name, text) => {
        await click(name, false, undefined, "textbox");
        await key("a", 65, ctrl);
        await page.type(text);
        await key("Enter", 13);
    };
    const text = name => evaluate(`[...((${page.frame})?.contentDocument ?? document).querySelectorAll(".mf-a11y-root [id]")].findLast(e => e.dataset.mfAutomationId === ${JSON.stringify(name)} && e.getAttribute("role"))?.querySelector(":scope > .mf-a11y-text")?.textContent ?? ""`);

    // The design surface is one picture, and the tabs have no names yet: these go by place. The tabs of the
    // three views are at the top of "tcEHP"; the ribbon's own are beside "File".
    const tabs = { Designer: 38, "RDL Text": 112, Preview: 183 };
    const view = async name => {
        const r = await until("the views", () => find("tcEHP"));
        await clickAt(r.x + tabs[name], r.y + 12);
        await sleep(300);
    };
    const ribbonTab = async name => {
        const r = await until("the ribbon's tabs", () => find("File"));
        await clickAt(r.x + { Home: 78, Insert: 137, Data: 256 }[name], r.y + r.height / 2);
        await sleep(300);
    };
    // A place on the report: inches from the top left of its body.
    const onReport = async (x, y) => {
        const r = await until("the design surface", () => find("dcDesign"));
        return [r.x + 15 + x * 96, r.y + 31 + y * 96];
    };
    // Selects the title and tells whether this is its text. The pause keeps two tries from being a double click.
    const titleIs = async value => {
        await clickAt(...await onReport(1, 0.15));
        await sleep(700);
        return await text("Value") === value;
    };
    const saved = async (what = "the saved report") => {
        await key("s", 83, ctrl);
        return (await page.download(what, f => f.endsWith(".rdl"))).toString();
    };
    const pixels = (r, g, b) => page.look(`let n = 0;
        for (let i = 0; i < pixels.length; i += 4) if (pixels[i] === ${r} && pixels[i + 1] === ${g} && pixels[i + 2] === ${b}) n++;
        return n;`);

    const started = performance.now();
    await visit();
    const bytes = [...page.downloaded.values()].reduce((a, b) => a + b, 0);
    console.log(`Downloaded ${(bytes / 1048576).toFixed(1)} MiB in ${page.downloaded.size} files.`);
    console.log(`Designer shown after ${((shown.at - started) / 1000).toFixed(1)} s.`);
    if (page.screenshotFile) { await sleep(500); await page.saveScreenshot(page.screenshotFile); }

    await step("select and edit an item", async () => {
        await clickAt(...await onReport(1, 0.15));
        await until("the title's properties", async () => /Units sold/.test(await text("Value")));
        await enter("ctlEditTextbox", "Edited in the browser");
        await until("the edited title", async () => await text("Value") === "Edited in the browser");
        await enter("Appearance.Color", "Lime");
        await until("the title drawn in its colour", async () => await pixels(0, 255, 0) > 50);
    });
    await step("undo and redo", async () => {
        await clickAt(...await onReport(1, 1.7));       // the keyboard leaves the text box, whose undo is its own
        await click("Edit.Undo");
        await until("the colour undone", async () => await pixels(0, 255, 0) < 50);
        await click("Edit.Redo");
        await until("the colour redone", async () => await pixels(0, 255, 0) > 50);
    });
    await step("preview with the page's data", async () => {
        await view("Preview");
        await until("the preview", async () => await pixels(0, 255, 0) > 50 && await pixels(211, 211, 211) > 2000);
        await click("File");
        await hover("Ribbon.Menu.Export");
        await click("File.Export.Csv");
        await until("the File menu to close with its submenu", async () => !await find("Ribbon.Menu.Export"));
        const csv = (await page.download("the CSV file", f => f.endsWith(".csv"))).toString();
        expect(/Edited in the browser/.test(csv) && /Ikura/.test(csv), `unexpected content: ${csv.slice(0, 200)}`);
        await view("Designer");
    });
    await step("property dialog", async () => {
        await clickAt(...await onReport(1, 0.15), 2);
        await click("bCancel");
        await until("the dialog to close", async () => !await find("bCancel"));
    });
    await step("data sources offer what a browser can read", async () => {
        await ribbonTab("Data");
        expect(!await find("Data.CreateSharedDataSource"), "it offers a shared data source, which it cannot encrypt");
        await click("Data.DataSources");
        await click("cbDataProvider");
        await until("the providers", () => find("Text"));
        expect(!await find("ODBC") && !await find("PostgreSQL"), "it offers database providers");
        await click("Text");
        await click("bCancel");
        await until("the dialog to close", async () => !await find("bCancel"));
        await ribbonTab("Home");
    });
    await step("insert a table", async () => {
        await click("Insert.Table");
        await clickAt(...await onReport(1, 1.6));
        await click("bAllRight");
        await click("bOK");
        await until("the dialog to close", async () => !await find("bAllRight"));
    });
    let report;
    await step("save", async () => {
        report = await saved();
        expect(/Edited in the browser/.test(report) && /Lime/.test(report), "the edits are not in the file");
        expect((report.match(/<Table /g) ?? []).length === 2, "the new table is not in the file");
        expect(!await evaluate("(() => { const e = new Event('beforeunload', { cancelable: true }); window.dispatchEvent(e); return e.defaultPrevented; })()"),
            "it warns although everything is saved");
    });
    await step("reopen", async () => {
        const file = join(page.profile, "reopened.rdl");
        writeFileSync(file, report.replace("Edited in the browser", "Opened again"));
        await key("o", 79, ctrl);
        await page.chooseFile(file);
        await until("the opened report", () => titleIs("Opened again"));
    });
    await step("a new report with the wizard", async () => {
        await click("File");
        await click("File.New");
        await click("btnNext");
        await until("JSON as the kind of data", () => find("Json", "combobox"));
        await enter("tbConnection", "file=/data/items.json");        // Enter goes on to the parameters
        await until("the parameters", () => find("lbParameters"));
        await click("btnNext");
        await enter("tbSQL", "columns=Product,Units;table=root_Items");
        await click("btnOK");
        await until("the wizard to close", async () => !await find("btnNext"));
        const made = await saved("the new report");
        expect(/items\.json/.test(made) && /Fields!Units\.Value/.test(made), `unexpected content: ${made.slice(0, 200)}`);
        await view("Preview");
        await until("its preview", () => page.look(`let n = 0;     // ink where the rows are
            for (let y = 340; y < 600; y++) for (let x = 20; x < 800; x++) if (pixels[(y * width + x) * 4] < 60) n++;
            return n > 300;`));
        await view("Designer");
    });
    await step("warn about unsaved work, and restore it", async () => {
        const heading = [0.75, 0.6];        // of the wizard's table, below the page header
        await clickAt(...await onReport(...heading));
        await enter("ctlEditTextbox", "Not saved yet");
        await until("the edit", async () => await text("Value") === "Not saved yet");
        page.dialog = null;
        await visit();
        expect(page.dialog === "beforeunload", "leaving the page did not warn");
        expect(shown.report === "unsaved work", "the unsaved report was not restored");
        await clickAt(...await onReport(...heading));
        await until("the unsaved text", async () => await text("Value") === "Not saved yet");
    });
    await step("open a recent report", async () => {
        await click("recentReports");
        await click("reopened.rdl");
        await click("Yes");
        await until("the recent report", () => titleIs("Opened again"));
    });
    await step("in a page that embeds it", async () => {
        const inPage = body => evaluate(`(async () => { const designer = document.querySelector("majorsilence-report-designer"); ${body} })()`);
        const status = () => evaluate(`document.getElementById("status")?.value ?? ""`);
        await send("Page.navigate", { url: url + "embedded.html" });
        page.frame = `document.querySelector("majorsilence-report-designer")?.shadowRoot?.querySelector("iframe")`;
        await until("the ribbon", () => find("Edit.Paste"), timeoutMs);
        await until("the page's report", () => titleIs("Stock"));
        expect(!await inPage("return designer.isModified()"), "a report that was only loaded counts as changed");

        await enter("ctlEditTextbox", "Kept by the page");
        await until("the page to be told of the change", async () => await status() === "Changed.");
        expect(await inPage("return designer.isModified()"), "the change does not count");
        await key("s", 83, ctrl);
        await until("the page to save", async () => /^Saved/.test(await status()));
        expect(/Kept by the page/.test(await evaluate(`sessionStorage.getItem("report")`)), "the page did not get the report");
        await until("the report to count as saved", async () => !await inPage("return designer.isModified()"));

        await inPage(`await designer.loadRdl((await designer.getRdl()).replace("Kept by the page", "Loaded by the page"))`);
        await until("the report the page loads", () => titleIs("Loaded by the page"));
        const refusal = await inPage(`try { await designer.loadRdl("<html/>"); return ""; } catch (e) { return e.message; }`);
        expect(/not a report/.test(refusal), `it did not refuse what is not a report: ${refusal}`);

        await view("Preview");
        await until("the preview with the page's data", () => page.look(`let n = 0;     // ink where the rows are
            for (let y = 400; y < 520; y++) for (let x = 20; x < 700; x++) if (pixels[(y * width + x) * 4] < 60) n++;
            return n > 100;`));
        await view("Designer");

        await inPage(`designer.saveReport = async () => { throw new Error("The server said no."); }`);
        await titleIs("");
        await enter("ctlEditTextbox", "Not kept");
        await key("s", 83, ctrl);
        await until("the reason it was not saved", () => find("The server said no."));
        await click("OK");
        expect(await inPage("return designer.isModified()"), "it counts as saved although the page could not save it");
        if (page.screenshotFile) await page.saveScreenshot(page.screenshotFile.replace(/(\.png)?$/, "-embedded.png"));
    });
});
