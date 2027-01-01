// <majorsilence-report-viewer>: the report viewer in a page of yours.
//
//   <script type="module" src="/_content/Majorsilence.Reporting.BrowserViewer/report-viewer.js"></script>
//   <majorsilence-report-viewer id="viewer" report-name="Sales" style="height: 700px"></majorsilence-report-viewer>
//
//   const viewer = document.getElementById('viewer');
//   await viewer.loadReport('Sales', { Region: ['East', 'West'], Year: 2026 });
//
// The report and its data come from your server (MapReportViewer), at "/report-viewer" unless the attribute "endpoint"
// says otherwise. A page can also show a report of its own:
//
//   await viewer.addDataFile('sales.json', json);        // a report reads it as "file=/data/sales.json"
//   await viewer.loadRdl(rdl);
//
// The files of the published app have to be beside this one, on the same site as the page (the same origin): the
// viewer runs in a frame of its own, and a browser keeps frames of different sites apart. Moving the element to
// another place in the page starts the viewer again.

class MajorsilenceReportViewer extends HTMLElement {
  static observedAttributes = ['report-name'];

  #app;             // a promise of the running app's calls: see Page in Program.cs
  #settle;
  #turn = 0;        // of loadReport and loadRdl: only the last one counts
  #asked = false;   // whether the page called one of them
  #started = false;

  constructor() {
    super();
    /** Headers for the requests to the server: `() => ({ ... })`, which may be async. */
    this.requestHeaders ??= null;
    this.attachShadow({ mode: 'open' }).innerHTML =
      `<style>
        :host { display: flex; flex-direction: column; height: 700px; }
        iframe { display: block; width: 100%; flex: 1; min-height: 0; border: 0; }
        p { margin: 0; padding: 8px 12px; background: #fdecea; color: #8a1f11; font: 14px sans-serif; }
      </style><p role="alert" hidden></p>`;
    this.#expectApp();
  }

  #expectApp() {
    this.#app = new Promise((done, fail) => { this.#settle = { done, fail }; });
    this.#app.catch(() => { });     // reported by the calls that wait for it
  }

  connectedCallback() {
    const frame = document.createElement('iframe');
    frame.title = this.getAttribute('aria-label') ?? 'Report viewer';
    const { done, fail } = this.#settle;
    // main.js finds this on its frame.
    frame.viewerEmbedder = {
      // The named report only now: by this time the page has set requestHeaders.
      started: app => {
        this.#started = true;
        done(app);
        this.dispatchEvent(new Event('ready'));
        if (!this.#asked) this.#loadNamed();
      },
      failed: error => { fail(error); this.#tell(error); },
      query: request => this.#query(request),
      open: (name, parameters) => this.#drillThrough(name, parameters),
      picture: (report, name) => this.#picture(report, name),
    };
    frame.src = new URL('./index.html', import.meta.url).href;
    this.shadowRoot.append(frame);
  }

  disconnectedCallback() {
    this.shadowRoot.querySelector('iframe')?.remove();
    this.#settle.fail(new Error('The viewer was taken out of the page.'));
    this.#expectApp();
    this.#started = this.#asked = false;
  }

  attributeChangedCallback(name, before, now) {
    if (this.#started && before !== now) this.#loadNamed();
  }

  #loadNamed() {
    const name = this.getAttribute('report-name');
    if (name) this.loadReport(name).catch(() => { });     // told in the page and by the event
  }

  #tell(error) {
    const p = this.shadowRoot.querySelector('p');
    p.hidden = !error;
    p.textContent = error?.message ?? '';
    if (error) this.dispatchEvent(new ErrorEvent('error', { error, message: error.message }));
  }

  async #fetch(path, options) {
    const endpoint = (this.getAttribute('endpoint') ?? '/report-viewer').replace(/\/$/, '');
    let response;
    try {
      response = await fetch(endpoint + path, {
        ...options,
        headers: { ...await this.requestHeaders?.(), ...options?.headers },
        redirect: 'error',      // to a sign-in page
      });
    } catch (e) {
      throw new Error('The server was not reached: ' + (e?.message || e));
    }
    if (response.ok) return response;
    const answer = await response.text();
    throw new Error(response.status === 401 ? 'You are not signed in.' : answer || `The server refused (${response.status}).`);
  }

  // The answer starts with "+", or with "-" when it is the reason there is none.
  async #query(request) {
    try { return '+' + await (await this.#fetch('/data', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: request })).text(); }
    catch (e) { return '-' + e.message; }
  }

  async #picture(report, name) {
    try {
      const picture = await (await this.#fetch(`/pictures?report=${encodeURIComponent(report)}&name=${encodeURIComponent(name)}`)).blob();
      const url = await new Promise((done, fail) => {
        const reader = new FileReader();
        reader.onload = () => done(reader.result);
        reader.onerror = () => fail(reader.error);
        reader.readAsDataURL(picture);
      });
      return '+' + url;
    } catch (e) { return '-' + e.message; }
  }

  // The page can show the report its own way: it cancels the event.
  #drillThrough(name, parameters) {
    if (this.dispatchEvent(new CustomEvent('drillthrough', { detail: { name, parameters }, cancelable: true })))
      this.loadReport(name, parameters).catch(() => { });     // told in the page and by the event
  }

  async #show(find, parameters) {
    const turn = ++this.#turn;
    this.#asked = true;
    try {
      const report = await find();
      const app = await this.#app;
      if (turn !== this.#turn) return;      // another report was asked for since
      this.#tell(null);
      await app.ShowReport(report, JSON.stringify(Object.fromEntries(Object.entries(parameters).map(([name, value]) => [name, asText(value)]))));
    } catch (error) {
      if (turn === this.#turn) this.#tell(error);
      throw error;
    }
  }

  // Each waits until the viewer has started.

  /** Shows a report the server has. Parameters that are not given have the report's defaults. */
  loadReport(name, parameters = {}) {
    return this.#show(async () => (await this.#fetch('/reports?name=' + encodeURIComponent(name))).text(), parameters);
  }

  /** Shows a report of the page's own. */
  loadRdl(rdl, parameters = {}) {
    return this.#show(async () => JSON.stringify({ rdl }), parameters);
  }

  /** Runs the report again, with new data. */
  async refresh() { await (await this.#app).Refresh(); }

  /** How many pages the report has. */
  async pageCount() { return (await this.#app).PageCount(); }

  /** Gives reports a JSON, XML or text file; they name it "file=/data/<name>". */
  async addDataFile(name, content) { (await this.#app).AddDataFile(name, content); }
}

// A value as the viewer takes it. Several are quoted and separated by commas.
function asText(value) {
  if (Array.isArray(value)) return value.map(v => '"' + asText(v).replaceAll('"', '\\"') + '"').join(',');
  if (value instanceof Date) return value.toISOString();
  return value == null ? '' : String(value);
}

customElements.define('majorsilence-report-viewer', MajorsilenceReportViewer);
