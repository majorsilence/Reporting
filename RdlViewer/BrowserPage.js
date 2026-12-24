// What the report viewer asks of the web page it runs in (BrowserPage.cs).

// The new tab gets no reference to this page.
export function openLink(url) {
    window.open(url, "_blank", "noopener,noreferrer");
}

let abandon;    // fails the print request whose frame is still loading

// Prints a PDF through a frame nobody sees, so that the page itself is not what gets printed.
// There is one frame: a request made while another's is still loading takes its place, and that one fails.
export function printPdf(bytes) {
    const id = "majorsilence-report-print";
    const previous = document.getElementById(id);
    abandon?.(new Error("Another print request took the place of this one."));
    if (previous) {
        URL.revokeObjectURL(previous.src);
        previous.remove();
    }
    // slice: the bytes are a view of .NET's memory, which is only ours during this call
    const url = URL.createObjectURL(new Blob([bytes.slice()], { type: "application/pdf" }));
    const frame = document.createElement("iframe");
    frame.id = id;
    frame.setAttribute("aria-hidden", "true");
    frame.style.cssText = "position:fixed;right:0;bottom:0;width:1px;height:1px;border:0;opacity:0";
    return new Promise((done, fail) => {
        abandon = fail;
        frame.onload = () => {
            abandon = undefined;
            try {
                frame.contentWindow.focus();
                frame.contentWindow.print();
                done();
            } catch (e) {
                fail(e);
            }
        };
        frame.src = url;
        document.body.appendChild(frame);
    });
}
