// <majorsilence-report-designer>: the report designer in a page of yours.
//
//   <script type="module" src="/_content/Majorsilence.Reporting.BrowserDesigner/report-designer.js"></script>
//   <majorsilence-report-designer id="designer" style="height: 700px"></majorsilence-report-designer>
//
//   const designer = document.getElementById('designer');
//   designer.saveReport = async rdl => { ... };            // File > Save; throw an Error to say why it failed
//   await designer.addDataFile('sales.json', json);        // a report reads it as "file=/data/sales.json"
//   await designer.loadRdl(rdl);
//   const rdl = await designer.getRdl();
//
// Reports can query a database through your server (MapReportQueries), with the data provider "Remote":
//
//   <majorsilence-report-designer query-endpoint="/report-queries"></majorsilence-report-designer>
//   designer.queryHeaders = async () => ({ Authorization: 'Bearer ' + token });    // when a cookie does not sign you in
//
// The files of the published app have to be beside this one, on the same site as the page (the same origin): the
// designer runs in a frame of its own, and a browser keeps frames of different sites apart. Moving the element to
// another place in the page starts the designer again, without the report.

class MajorsilenceReportDesigner extends HTMLElement {
  #app;             // a promise of the running app's calls: see Page in Program.cs
  #settle;

  constructor() {
    super();
    /** Saves the report: `async rdl => { ... }`. Without it, File > Save gives the user a file. */
    this.saveReport ??= null;
    /** Headers for the queries: `() => ({ ... })`, which may be async. */
    this.queryHeaders ??= null;
    this.attachShadow({ mode: 'open' }).innerHTML =
      '<style>:host { display: block; height: 700px; } iframe { display: block; width: 100%; height: 100%; border: 0; }</style>';
    this.#expectApp();
  }

  #expectApp() {
    this.#app = new Promise((done, fail) => { this.#settle = { done, fail }; });
    this.#app.catch(() => { });     // reported by the calls that wait for it
  }

  connectedCallback() {
    const frame = document.createElement('iframe');
    frame.title = this.getAttribute('aria-label') ?? 'Report designer';
    const { done, fail } = this.#settle;
    // main.js finds this on its frame.
    frame.designerEmbedder = {
      started: app => { done(app); this.dispatchEvent(new Event('ready')); },
      failed: error => { fail(error); this.dispatchEvent(new ErrorEvent('error', { error, message: error.message })); },
      changed: () => { this.dispatchEvent(new Event('change')); },
      canSave: () => typeof this.saveReport === 'function',
      save: async rdl => {
        try { await this.saveReport(rdl); return ''; }
        catch (e) { return e?.message || String(e); }
      },
      canQuery: () => this.hasAttribute('query-endpoint'),
      query: request => this.#query(request),
    };
    frame.src = new URL('./index.html', import.meta.url).href;
    this.shadowRoot.append(frame);
  }

  disconnectedCallback() {
    this.shadowRoot.querySelector('iframe')?.remove();
    this.#settle.fail(new Error('The designer was taken out of the page.'));
    this.#expectApp();
  }

  // The answer starts with "+", or with "-" when it is the reason there is none.
  async #query(request) {
    try {
      const response = await fetch(this.getAttribute('query-endpoint'), {
        method: 'POST',
        headers: { ...await this.queryHeaders?.(), 'Content-Type': 'application/json' },
        body: request,
        redirect: 'error',      // to a sign-in page
      });
      const answer = await response.text();
      if (response.ok) return '+' + answer;
      if (response.status === 401) return '-You are not signed in.';
      return '-' + (answer || `The server refused the query (${response.status}).`);
    } catch (e) {
      return '-The query did not reach the server: ' + (e?.message || e);
    }
  }

  // Each waits until the designer has started.

  /** The report as it is now, as RDL. */
  async getRdl() { return (await this.#app).GetRdl(); }

  /** Shows a report in place of the one that is open, whose unsaved changes are lost. */
  async loadRdl(rdl) { (await this.#app).LoadRdl(rdl); }

  /** Whether there are changes that were not saved. */
  async isModified() { return (await this.#app).HasUnsavedChanges(); }

  /** Gives reports a JSON, XML or text file to preview with; they name it "file=/data/<name>". */
  async addDataFile(name, content) { (await this.#app).AddDataFile(name, content); }
}

customElements.define('majorsilence-report-designer', MajorsilenceReportDesigner);
