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
// It needs Node 22+ and Chrome or Chromium; see ../Shared/browser-page.mjs.

import { writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { check, expect, sleep } from "../Shared/browser-page.mjs";

const timeoutMs = 90_000;
const longRows = 2000;

await check("BROWSER-VIEWER-CHECK", join(dirname(fileURLToPath(import.meta.url)), "bin/Release/net10.0-browser/publish/wwwroot"), async page => {
    const { send, evaluate, until, click, clickAt, step, problems, url, profile } = page;
    let shown = null;
    page.onLog = text => {
        const match = /VIEWER-SAMPLE-SHOWN: (\d+) page/.exec(text);
        if (match) shown = { pages: Number(match[1]), at: performance.now() };
    };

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
        png = await page.screenshot();
        grey = await page.look(`let n = 0;
            for (let i = 0; i < pixels.length; i += 4) if (pixels[i] === 211 && pixels[i + 1] === 211 && pixels[i + 2] === 211) n++;
            return n;`, png);
        if (!shown) break;
    }
    if (page.screenshotFile) writeFileSync(page.screenshotFile, Buffer.from(png, "base64"));
    if (grey < 2000) problems.push(`the report's grey header row is not on screen (${grey} pixels of its colour)`);

    const bytes = [...page.downloaded.values()].reduce((a, b) => a + b, 0);
    console.log(`Downloaded ${(bytes / 1048576).toFixed(1)} MiB in ${page.downloaded.size} files.`);
    if (shown) console.log(`Report shown after ${((shown.at - started) / 1000).toFixed(1)} s: ${shown.pages} page(s), ${grey} header pixels.`);

    // ── Using it ──
    const exported = async (extension) => {
        // Again when no menu opens: the button does nothing while a report is still loading.
        for (let attempt = 1; ; attempt++) {
            await click("Viewer.Export");
            try { await click(`Viewer.Export.${extension}`, false, 2_000); break; }
            catch (e) { if (attempt === 5) throw e; }
        }
        return page.download(`the .${extension} download`, f => f === "report." + extension || f === "opened." + extension);
    };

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
            await page.chooseFile(file);
            await until("the opened report", async () => /Opened from a file/.test((await exported("html")).toString()));
        });

        await step("barcodes and gauges", async () => {
            const kinds = {
                "QR Code": { QrCode: "hello" }, "QRCode": { QrCode: "hello" }, "AztecCode": { AztecCode: "hello" }, "Pdf417": { Code: "hello" },
                "BarCode39": { Code: "HELLO" }, "BarCode128": { Code: "hello" }, "BarCodeEAN8": { Code: "1234567" }, "ITF-14": { ITF14: "12345678901231" },
                "BarCode EAN-13": { NumberSystem: "00", ManufacturerCode: "12345", ProductCode: "12345" }, "BarCode Bookland": { ISBN: "0-15-602732-1" },
                "Gauge Radial": { Value: "50" }, "Gauge Linear": { Value: "50" },
            };
            // In rows of four, each in a square of 1.5 inches, below a red one that shows where an inch is on the screen.
            const items = Object.entries(kinds).map(([type, properties], i) => `<CustomReportItem Name="C${i}"><Type>${type}</Type>
                <Top>${0.6 + Math.floor(i / 4) * 1.5}in</Top><Left>${i % 4 * 1.5}in</Left><Width>1.4in</Width><Height>1.4in</Height><CustomProperties>${
                Object.entries(properties).map(([name, value]) => `<CustomProperty><Name>${name}</Name><Value>${value}</Value></CustomProperty>`).join("")
                }</CustomProperties></CustomReportItem>`).join("");
            const file = join(profile, "opened.rdl");
            writeFileSync(file, `<Report xmlns="http://schemas.microsoft.com/sqlserver/reporting/2005/01/reportdefinition"><Width>6in</Width><Body><Height>5.2in</Height><ReportItems>
                <Rectangle Name="Inch"><Top>0in</Top><Left>0in</Left><Width>1in</Width><Height>.5in</Height><Style><BackgroundColor>Red</BackgroundColor></Style></Rectangle>${items}</ReportItems></Body></Report>`);
            await click("Viewer.Open");
            await page.chooseFile(file);
            const ink = await until("the red square", () => page.look(`let left = width, right = 0, top = height;
                const at = (x, y) => (y * width + x) * 4;
                for (let y = 0; y < height; y++) for (let x = 0; x < width; x++) {
                    const i = at(x, y);
                    if (pixels[i] > 250 && pixels[i + 1] < 5 && pixels[i + 2] < 5) { left = Math.min(left, x); right = Math.max(right, x); top = Math.min(top, y); }
                }
                const inch = right - left + 1;
                if (inch < 20) return null;
                return Array.from({ length: ${Object.keys(kinds).length} }, (_, n) => {
                    let ink = 0;
                    const x0 = Math.round(left + n % 4 * 1.5 * inch), y0 = Math.round(top + (0.6 + Math.floor(n / 4) * 1.5) * inch);
                    for (let y = y0; y < Math.min(height, y0 + 1.4 * inch); y++) for (let x = x0; x < x0 + 1.4 * inch; x++) if (Math.min(...pixels.subarray(at(x, y), at(x, y) + 3)) < 128) ink++;
                    return ink / (inch * inch);
                });`));
            const missing = Object.keys(kinds).filter((_, i) => ink[i] < 0.02);
            expect(missing.length === 0, `not drawn: ${missing.join(", ")}`);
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

    // The middle of the blue text of the sample's link.
    function linkPlace() {
        return until("the link on screen", () => page.look(`let n = 0, sx = 0, sy = 0;
            for (let i = 0; i < pixels.length; i += 4)
                if (pixels[i] < 40 && pixels[i + 1] < 40 && pixels[i + 2] > 220) { n++; sx += i / 4 % width; sy += Math.floor(i / 4 / width); }
            return n > 20 ? [sx / n, sy / n] : null;`));
    }
});
