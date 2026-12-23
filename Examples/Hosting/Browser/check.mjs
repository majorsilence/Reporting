// Opens the published viewer in headless Chrome, checks that its sample report is really drawn, and uses it
// as a person would: prints, exports, follows a link, opens a file and fills in a parameter.
//
//   dotnet publish -c Release
//   node check.mjs [wwwroot folder] [--screenshot=<file.png>]
//
// It fails on a page exception, an error in the console, a report that is not shown within the time limit,
// a page without the report's grey header row, or a step that does not do what it should. It also prints the
// download size and the load time. The controls are found through the accessibility elements
// Majorsilence.Forms keeps beside its canvas, and clicked with the mouse.
//
// Needs Node 22+ and Chrome or Chromium; set CHROME to its path if it is not in a usual place, and
// CHECK_CHROME_ARGS for extra flags. Nothing is installed: the app is served from 127.0.0.1 and Chrome is
// driven over its DevTools protocol.

import { spawn } from "node:child_process";
import { createServer } from "node:http";
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, extname, join, normalize, sep } from "node:path";
import { fileURLToPath } from "node:url";

const timeoutMs = 90_000;
const longRows = 2000;
const args = process.argv.slice(2);
const screenshotFile = args.find(a => a.startsWith("--screenshot="))?.slice("--screenshot=".length);
const root = normalize(args.find(a => !a.startsWith("--"))
    ?? join(dirname(fileURLToPath(import.meta.url)), "bin/Release/net10.0-browser/publish/wwwroot"));
if (!existsSync(join(root, "index.html"))) {
    console.error(`No index.html in ${root}; publish the app first.`);
    process.exit(2);
}

const chromePath = [
    process.env.CHROME,
    "/usr/bin/google-chrome", "/usr/bin/chromium", "/usr/bin/chromium-browser",
    "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
    "C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe",
].find(p => p && existsSync(p));
if (!chromePath) {
    console.error("No Chrome or Chromium found; set CHROME to its path.");
    process.exit(2);
}

// ── The web server: the published files, brotli-compressed where publishing made a .br beside them ──
const types = { ".html": "text/html", ".js": "text/javascript", ".mjs": "text/javascript", ".css": "text/css", ".json": "application/json", ".wasm": "application/wasm" };
const downloaded = new Map();       // path -> bytes sent
const server = createServer((request, response) => {
    let path = decodeURIComponent(new URL(request.url, "http://localhost").pathname);
    if (path === "/") path = "/index.html";
    const file = normalize(join(root, path));
    if (path === "/favicon.ico") return void response.writeHead(204).end();
    if (!file.startsWith(root.endsWith(sep) ? root : root + sep) || !existsSync(file) || !statSync(file).isFile())
        return void response.writeHead(404).end();
    const headers = { "Content-Type": types[extname(file)] ?? "application/octet-stream" };
    const compressed = existsSync(file + ".br") && /\bbr\b/.test(request.headers["accept-encoding"] ?? "");
    if (compressed) headers["Content-Encoding"] = "br";
    const body = readFileSync(compressed ? file + ".br" : file);
    downloaded.set(path, body.length);
    response.writeHead(200, headers).end(body);
});
await new Promise(done => server.listen(0, "127.0.0.1", done));
const url = `http://127.0.0.1:${server.address().port}/`;

// ── Chrome ──
const profile = mkdtempSync(join(tmpdir(), "viewer-check-"));
const chrome = spawn(chromePath, [
    "--headless=new", "--remote-debugging-port=0", `--user-data-dir=${profile}`, "--window-size=1200,900",
    "--no-first-run", "--no-default-browser-check",
    ...(process.env.CHECK_CHROME_ARGS ?? "").split(/\s+/).filter(Boolean), "about:blank",
], { stdio: ["ignore", "ignore", "pipe"] });

const sleep = ms => new Promise(done => setTimeout(done, ms));
const problems = [];
try {
    const endpoint = await new Promise((done, fail) => {
        let text = "";
        chrome.stderr.on("data", chunk => {
            text += chunk;
            const match = /DevTools listening on (ws:\S+)/.exec(text);
            if (match) done(match[1]);
        });
        chrome.on("exit", code => fail(new Error(`Chrome exited (${code}): ${text}`)));
        chrome.on("error", fail);
        setTimeout(() => fail(new Error(`Chrome did not start: ${text}`)), 30_000).unref();
    });
    const { host } = new URL(endpoint);
    const target = (await (await fetch(`http://${host}/json/list`)).json()).find(t => t.type === "page");
    const socket = new WebSocket(target.webSocketDebuggerUrl);
    await new Promise((done, fail) => { socket.onopen = done; socket.onerror = fail; });

    let nextId = 0, shown = null, chooser = null;
    const pending = new Map();
    const send = (method, params = {}) => new Promise((done, fail) => {
        const id = ++nextId;
        // a page whose only thread is blocked never answers
        const timer = setTimeout(() => { pending.delete(id); fail(new Error(`${method} got no answer: the page is frozen`)); }, 20_000);
        const settle = then => value => { clearTimeout(timer); then(value); };
        pending.set(id, { done: settle(done), fail: settle(fail) });
        socket.send(JSON.stringify({ id, method, params }));
    });
    socket.onmessage = event => {
        const message = JSON.parse(event.data);
        if (message.id) {
            const { done, fail } = pending.get(message.id) ?? {};
            if (!pending.delete(message.id)) return;
            message.error ? fail(new Error(message.error.message)) : done(message.result);
        } else if (message.method === "Runtime.exceptionThrown") {
            const e = message.params.exceptionDetails;
            problems.push("page exception: " + (e.exception?.description ?? e.text));
        } else if (message.method === "Runtime.consoleAPICalled") {
            const text = message.params.args.map(a => a.value ?? a.description ?? "").join(" ");
            console.log(`  [${message.params.type}] ${text}`);
            // Without WebGL (a machine with no graphics card, as in CI) Avalonia says so and draws in software;
            // whether the report is drawn is checked below.
            const noWebGl = /^Failed to create render target for mode \d+ ?: ?HTMLCanvasElement\.getContext returned null/.test(text);
            if ((message.params.type === "error" || message.params.type === "assert") && !noWebGl) problems.push("console error: " + text);
            const match = /VIEWER-SAMPLE-SHOWN: (\d+) page/.exec(text);
            if (match) shown = { pages: Number(match[1]), at: performance.now() };
        } else if (message.method === "Page.fileChooserOpened") {
            chooser = message.params.backendNodeId;
        } else if (message.method === "Log.entryAdded" && message.params.entry.level === "error") {
            problems.push(`browser error: ${message.params.entry.text} ${message.params.entry.url ?? ""}`);
        }
    };

    await send("Runtime.enable");
    await send("Log.enable");
    await send("Page.enable");
    // The browser's own file windows cannot be driven from here. Without them Avalonia falls back to a file
    // input and a download, as in Firefox, and those can. A link is noted instead of opened.
    await send("Page.addScriptToEvaluateOnNewDocument", { source: `
        delete window.showOpenFilePicker; delete window.showSaveFilePicker;
        window.openedLinks = []; window.open = url => { window.openedLinks.push(url); return null; };` });
    const downloads = join(profile, "check-downloads");
    mkdirSync(downloads);
    await send("Browser.setDownloadBehavior", { behavior: "allow", downloadPath: downloads });
    await send("Page.setInterceptFileChooserDialog", { enabled: true });

    const started = performance.now();
    await send("Page.navigate", { url });
    while (!shown && problems.length === 0 && performance.now() - started < timeoutMs) await sleep(50);

    if (shown?.pages < 1) problems.push("the report has no pages");
    if (!shown && problems.length === 0) problems.push(`the report was not shown within ${timeoutMs / 1000} s`);

    // The header row is LightGray (211,211,211), a colour nothing else in the window has in quantity. The
    // error report the viewer shows for a report it cannot run has no such row. Painting follows the log line.
    let png, grey = 0;
    for (let attempt = 0; attempt < 20 && grey < 2000; attempt++) {
        await sleep(500);
        png = (await send("Page.captureScreenshot", { format: "png" })).data;
        const counted = await send("Runtime.evaluate", { awaitPromise: true, returnByValue: true, expression: `(async () => {
            const image = await createImageBitmap(await (await fetch("data:image/png;base64,${png}")).blob());
            const context = new OffscreenCanvas(image.width, image.height).getContext("2d");
            context.drawImage(image, 0, 0);
            const { data } = context.getImageData(0, 0, image.width, image.height);
            let n = 0;
            for (let i = 0; i < data.length; i += 4) if (data[i] === 211 && data[i + 1] === 211 && data[i + 2] === 211) n++;
            return n;
        })()` });
        if (counted.exceptionDetails) throw new Error("Reading the screenshot failed: " + counted.exceptionDetails.exception?.description);
        grey = counted.result.value;
        if (!shown) break;
    }
    if (screenshotFile) writeFileSync(screenshotFile, Buffer.from(png, "base64"));
    if (grey < 2000) problems.push(`the report's grey header row is not on screen (${grey} pixels of its colour)`);

    const bytes = [...downloaded.values()].reduce((a, b) => a + b, 0);
    console.log(`Downloaded ${(bytes / 1048576).toFixed(1)} MiB in ${downloaded.size} files.`);
    if (shown) console.log(`Report shown after ${((shown.at - started) / 1000).toFixed(1)} s: ${shown.pages} page(s), ${grey} header pixels.`);

    // ── Using it ──
    const evaluate = async expression => {
        const { result, exceptionDetails } = await send("Runtime.evaluate", { expression, awaitPromise: true, returnByValue: true });
        if (exceptionDetails) throw new Error(exceptionDetails.exception?.description ?? exceptionDetails.text);
        return result.value;
    };
    const until = async (what, condition, limitMs = 15_000) => {
        for (const end = performance.now() + limitMs; performance.now() < end; await sleep(100)) {
            const value = await condition();
            if (value) return value;
        }
        throw new Error(`waited in vain for ${what}`);
    };
    const clickAt = async (x, y) => {
        for (const type of ["mouseMoved", "mousePressed", "mouseReleased"])
            await send("Input.dispatchMouseEvent", { type, x, y, button: type === "mouseMoved" ? "none" : "left", clickCount: type === "mouseMoved" ? 0 : 1 });
    };
    // Clicks the control with this automation id, or whose text or label this is.
    const click = async (name, atEnd = false, limitMs = undefined) => {
        const [x, y] = await until(`"${name}" to be on screen`, () => evaluate(`(() => {
            const all = [...document.querySelectorAll(".mf-a11y-root [id]")];
            const text = e => e.getAttribute("aria-label") || e.querySelector(":scope > .mf-a11y-text")?.textContent;
            const e = all.find(e => e.dataset.mfAutomationId === ${JSON.stringify(name)}) ?? all.findLast(e => text(e) === ${JSON.stringify(name)});
            const r = e?.getBoundingClientRect();
            return r?.width > 0 && e.getAttribute("aria-disabled") !== "true" ? [${atEnd} ? r.right - 10 : r.x + r.width / 2, r.y + r.height / 2] : null;
        })()`), limitMs);
        await clickAt(x, y);
    };
    const exported = async (extension) => {
        // Again when no menu opens: the button does nothing while a report is still loading.
        for (let attempt = 1; ; attempt++) {
            await click("Viewer.Export");
            try { await click(`Viewer.Export.${extension}`, false, 2_000); break; }
            catch (e) { if (attempt === 5) throw e; }
        }
        const file = await until(`the .${extension} download`, () => readdirSync(downloads).find(f => f === "report." + extension || f === "opened." + extension));
        const content = readFileSync(join(downloads, file));
        rmSync(join(downloads, file));
        return content;
    };
    const step = async (name, work) => {
        const before = problems.length;
        try { await work(); } catch (e) { problems.push(`${name}: ${e.message}`); }
        console.log(`  ${problems.length === before ? "ok  " : "FAIL"}  ${name}`);
        if (problems.length > before && screenshotFile)
            writeFileSync(screenshotFile, Buffer.from((await send("Page.captureScreenshot", { format: "png" })).data, "base64"));
    };
    const expect = (condition, message) => { if (!condition) throw new Error(message); };

    if (problems.length === 0) {
        await step("export to PDF", async () => expect((await exported("pdf")).subarray(0, 5).toString() === "%PDF-", "not a PDF"));
        await step("export to CSV", async () => {
            const csv = (await exported("csv")).toString();
            expect(/North/.test(csv) && /South/.test(csv), `unexpected content: ${csv.slice(0, 200)}`);
        });
        await step("print", async () => {
            await click("Viewer.Print");
            const start = await until("the print frame", () => evaluate(`(async () => {
                const frame = document.getElementById("majorsilence-report-print");
                return frame && (await (await fetch(frame.src)).text()).slice(0, 5);
            })()`));
            expect(start === "%PDF-", "what is printed is not a PDF");
        });
        await step("link in the report", async () => {
            const [x, y] = await linkPlace();
            await clickAt(x, y);
            const [link] = await until("the link to open", () => evaluate("window.openedLinks.length ? window.openedLinks : null"));
            expect(link === "https://github.com/majorsilence/Reporting", `opened ${link}`);
        });
        await step("open a file", async () => {
            const file = join(profile, "opened.rdl");
            writeFileSync(file, `<Report xmlns="http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"><Width>5in</Width>
                <Body><Height>1in</Height><ReportItems><Textbox Name="T"><Width>4in</Width><Height>.3in</Height><Value>Opened from a file</Value></Textbox></ReportItems></Body></Report>`);
            await click("Viewer.Open");
            await send("DOM.setFileInputFiles", { files: [file], backendNodeId: await until("the file input", () => chooser) });
            await until("the opened report", async () => /Opened from a file/.test((await exported("html")).toString()));
        });

        await step("report with a parameter", async () => {
            shown = null;
            await send("Page.navigate", { url: url + "?sample=parameters" });
            await until("the parameter sample", () => shown, timeoutMs);
            await click("Region", true);      // the list's arrow
            await click("The south");
            await click("_RunButton");
            const csv = (await exported("csv")).toString();
            expect(/South/.test(csv) && !/North/.test(csv), `the parameter did not filter: ${csv.slice(0, 200)}`);
        });
        // There is one thread: how long a report of many pages keeps the page from doing anything else.
        await step(`report of ${longRows} rows`, async () => {
            shown = null;
            const { identifier } = await send("Page.addScriptToEvaluateOnNewDocument", { source: `
                window.longestPause = 0; let last = performance.now();
                setInterval(() => { const now = performance.now(); window.longestPause = Math.max(window.longestPause, now - last); last = now; }, 20);` });
            // A frozen page answers nothing, so nothing is asked of it until the report is there.
            await send("Page.navigate", { url: `${url}?rows=${longRows}` });
            await until("the long report", () => shown, timeoutMs);
            await send("Page.removeScriptToEvaluateOnNewDocument", { identifier });
            console.log(`        ${shown.pages} pages; the page's longest pause was ${((await evaluate("window.longestPause")) / 1000).toFixed(1)} s`);
            expect(shown.pages > 10, "too few pages");
        });
    }
    socket.close();

    // The middle of the blue text of the sample's link.
    function linkPlace() {
        return until("the link on screen", async () => {
            const { data } = await send("Page.captureScreenshot", { format: "png" });
            return evaluate(`(async () => {
                const image = await createImageBitmap(await (await fetch("data:image/png;base64,${data}")).blob());
                const context = new OffscreenCanvas(image.width, image.height).getContext("2d");
                context.drawImage(image, 0, 0);
                const pixels = context.getImageData(0, 0, image.width, image.height).data;
                let n = 0, sx = 0, sy = 0;
                for (let i = 0; i < pixels.length; i += 4)
                    if (pixels[i] < 40 && pixels[i + 1] < 40 && pixels[i + 2] > 220) { n++; sx += i / 4 % image.width; sy += Math.floor(i / 4 / image.width); }
                return n > 20 ? [sx / n, sy / n] : null;
            })()`);
        });
    }
} catch (e) {
    problems.push(String(e.stack ?? e));
} finally {
    const exited = new Promise(done => chrome.exitCode !== null ? done() : chrome.once("exit", done));
    chrome.kill();
    await Promise.race([exited, sleep(5000)]);
    server.closeAllConnections();
    server.close();
    try { rmSync(profile, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 }); } catch { /* a temp folder */ }
}

if (problems.length > 0) {
    console.error("BROWSER-VIEWER-CHECK-FAILED\n" + problems.map(p => "  - " + p).join("\n"));
    process.exit(1);
}
console.log("BROWSER-VIEWER-CHECK-OK");
