// Serves a published browser app from 127.0.0.1 and drives it in headless Chrome over the DevTools protocol, for the
// check.mjs of each app. Nothing is installed: it needs Node 22+ and Chrome or Chromium. Set CHROME to its path if it is
// not in a usual place, and CHECK_CHROME_ARGS for extra flags.
//
// Controls are found through the accessibility elements Majorsilence.Forms keeps beside its canvas, and clicked with
// the mouse.

import { spawn } from "node:child_process";
import { createServer } from "node:http";
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { extname, join, normalize, resolve, sep } from "node:path";

export const sleep = ms => new Promise(done => setTimeout(done, ms));
export const expect = (condition, message) => { if (!condition) throw new Error(message); };

/**
 * Runs `work(page)` and ends the process: 0 when nothing went wrong, 1 when something did, 2 when it could not start.
 * An exception in the page, or an error in its console, counts as something wrong.
 * @param name        what the last line calls the check: "<name>-OK" or "<name>-FAILED"
 * @param defaultRoot the published wwwroot folder, unless the command line gives another; null when something else serves the page
 */
export async function check(name, defaultRoot, work) {
    const args = process.argv.slice(2);
    const screenshotFile = args.find(a => a.startsWith("--screenshot="))?.slice("--screenshot=".length);
    const root = defaultRoot === null ? null : resolve(args.find(a => !a.startsWith("--")) ?? defaultRoot);
    if (root !== null && !existsSync(join(root, "index.html"))) {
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

    const problems = [];
    const downloaded = new Map();       // path -> bytes sent
    const server = root === null ? null : await serve(root, downloaded);
    const profile = mkdtempSync(join(tmpdir(), "browser-check-"));
    const chrome = spawn(chromePath, [
        "--headless=new", "--remote-debugging-port=0", `--user-data-dir=${profile}`, "--window-size=1200,900",
        "--no-first-run", "--no-default-browser-check",
        ...(process.env.CHECK_CHROME_ARGS ?? "").split(/\s+/).filter(Boolean), "about:blank",
    ], { stdio: ["ignore", "ignore", "pipe"] });
    try {
        const page = await connect(chrome, problems, profile);
        Object.assign(page, { url: server && `http://127.0.0.1:${server.address().port}/`, profile, problems, downloaded, screenshotFile });
        page.step = async (what, act) => {
            const before = problems.length;
            try { await act(); } catch (e) { problems.push(`${what}: ${e.message}`); }
            console.log(`  ${problems.length === before ? "ok  " : "FAIL"}  ${what}`);
            if (problems.length > before && screenshotFile) await page.saveScreenshot(screenshotFile);
        };
        await work(page);
        page.close();
    } catch (e) {
        problems.push(String(e.stack ?? e));
    } finally {
        const exited = new Promise(done => chrome.exitCode !== null ? done() : chrome.once("exit", done));
        chrome.kill();
        await Promise.race([exited, sleep(5000)]);
        server?.closeAllConnections();
        server?.close();
        try { rmSync(profile, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 }); } catch { /* a temp folder */ }
    }

    if (problems.length > 0) {
        console.error(`${name}-FAILED\n` + problems.map(p => "  - " + p).join("\n"));
        process.exit(1);
    }
    console.log(`${name}-OK`);
}

// The published files, brotli-compressed where publishing made a .br beside them.
async function serve(root, downloaded) {
    const types = { ".html": "text/html", ".js": "text/javascript", ".mjs": "text/javascript", ".css": "text/css", ".json": "application/json", ".wasm": "application/wasm" };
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
    return server;
}

async function connect(chrome, problems, profile) {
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

    let nextId = 0;
    const pending = new Map();
    const send = (method, params = {}) => new Promise((done, fail) => {
        const id = ++nextId;
        // a page whose only thread is blocked never answers
        const timer = setTimeout(() => { pending.delete(id); fail(new Error(`${method} got no answer: the page is frozen`)); }, 20_000);
        const settle = then => value => { clearTimeout(timer); then(value); };
        pending.set(id, { done: settle(done), fail: settle(fail) });
        socket.send(JSON.stringify({ id, method, params }));
    });

    // frame: JavaScript that gives the <iframe> the app is in, when another page embeds it
    const page = { send, onLog: () => { }, fileInput: null, dialog: null, frame: "null" };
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
            // the checks look at what is drawn.
            const noWebGl = /^Failed to create render target for mode \d+ ?: ?HTMLCanvasElement\.getContext returned null/.test(text);
            if ((message.params.type === "error" || message.params.type === "assert") && !noWebGl) problems.push("console error: " + text);
            page.onLog(text);
        } else if (message.method === "Page.fileChooserOpened") {
            page.fileInput = message.params.backendNodeId;
        } else if (message.method === "Page.javascriptDialogOpening") {
            page.dialog = message.params.type;
            send("Page.handleJavaScriptDialog", { accept: true }).catch(() => { });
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

    page.close = () => socket.close();
    page.screenshot = async () => (await send("Page.captureScreenshot", { format: "png" })).data;
    page.saveScreenshot = async file => writeFileSync(file, Buffer.from(await page.screenshot(), "base64"));
    page.evaluate = async expression => {
        const { result, exceptionDetails } = await send("Runtime.evaluate", { expression, awaitPromise: true, returnByValue: true });
        if (exceptionDetails) throw new Error(exceptionDetails.exception?.description ?? exceptionDetails.text);
        return result.value;
    };
    /** What `body` (JavaScript with `pixels`, `width` and `height`) makes of a screenshot. */
    page.look = async (body, png) => page.evaluate(`(async () => {
        const image = await createImageBitmap(await (await fetch("data:image/png;base64,${png ?? await page.screenshot()}")).blob());
        const context = new OffscreenCanvas(image.width, image.height).getContext("2d");
        context.drawImage(image, 0, 0);
        const { data: pixels, width, height } = context.getImageData(0, 0, image.width, image.height);
        ${body}
    })()`);
    page.until = async (what, condition, limitMs = 15_000) => {
        for (const end = performance.now() + limitMs; performance.now() < end; await sleep(100)) {
            const value = await condition();
            if (value) return value;
        }
        throw new Error(`waited in vain for ${what}`);
    };
    page.clickAt = async (x, y, clickCount = 1) => {
        await send("Input.dispatchMouseEvent", { type: "mouseMoved", x, y, button: "none" });
        for (let n = 1; n <= clickCount; n++)
            for (const type of ["mousePressed", "mouseReleased"])
                await send("Input.dispatchMouseEvent", { type, x, y, button: "left", clickCount: n });
    };
    /**
     * Where the control with this automation id is, or the one whose text or label this is: { x, y, width, height }.
     * A role ("textbox") tells it from others with the same name.
     */
    page.find = (name, role) => page.evaluate(`(() => {
        const frame = ${page.frame};
        const all = [...(frame?.contentDocument ?? document).querySelectorAll(".mf-a11y-root [id]")]${role ? `.filter(e => e.getAttribute("role") === "${role}")` : ""};
        const text = e => e.getAttribute("aria-label") || e.querySelector(":scope > .mf-a11y-text")?.textContent;
        const e = all.find(e => e.dataset.mfAutomationId === ${JSON.stringify(name)}) ?? all.findLast(e => text(e) === ${JSON.stringify(name)});
        const r = e?.getBoundingClientRect(), at = frame?.getBoundingClientRect() ?? { x: 0, y: 0 };
        return r?.width > 0 && e.getAttribute("aria-disabled") !== "true" ? { x: at.x + r.x, y: at.y + r.y, width: r.width, height: r.height } : null;
    })()`);
    page.click = async (name, atEnd = false, limitMs = undefined, role = undefined) => {
        // Where it stays: a control can be announced before the layout has given it its place.
        let last = null;
        const r = await page.until(`"${name}" to be on screen`, async () => {
            const now = await page.find(name, role);
            const settled = now && last && ["x", "y", "width", "height"].every(k => now[k] === last[k]);
            last = now;
            return settled ? now : null;
        }, limitMs);
        await page.clickAt(atEnd ? r.x + r.width - 10 : r.x + r.width / 2, r.y + r.height / 2);
    };
    page.type = text => send("Input.insertText", { text });
    /** Chooses a file in the file input the page has just opened. */
    page.chooseFile = async file => {
        await send("DOM.setFileInputFiles", { files: [file], backendNodeId: await page.until("the file input", () => page.fileInput) });
        page.fileInput = null;
    };
    /** The content of the next download whose name `matches`. */
    page.download = async (what, matches) => {
        const file = await page.until(what, () => readdirSync(downloads).find(matches));
        const content = readFileSync(join(downloads, file));
        rmSync(join(downloads, file));
        return content;
    };
    return page;
}
