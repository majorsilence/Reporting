// Opens the published viewer in headless Chrome and checks that its sample report is really drawn:
//
//   dotnet publish -c Release
//   node check.mjs [wwwroot folder] [--screenshot=<file.png>]
//
// It fails on a page exception, an error in the console, a report that is not shown within the time limit,
// or a page without the report's grey header row. It also prints the download size and the load time.
//
// Needs Node 22+ and Chrome or Chromium; set CHROME to its path if it is not in a usual place, and
// CHECK_CHROME_ARGS for extra flags. Nothing is installed: the app is served from 127.0.0.1 and Chrome is
// driven over its DevTools protocol.

import { spawn } from "node:child_process";
import { createServer } from "node:http";
import { existsSync, mkdtempSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, extname, join, normalize, sep } from "node:path";
import { fileURLToPath } from "node:url";

const timeoutMs = 90_000;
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

    let nextId = 0, shown = null;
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
        } else if (message.method === "Log.entryAdded" && message.params.entry.level === "error") {
            problems.push(`browser error: ${message.params.entry.text} ${message.params.entry.url ?? ""}`);
        }
    };

    await send("Runtime.enable");
    await send("Log.enable");
    await send("Page.enable");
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
    socket.close();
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
