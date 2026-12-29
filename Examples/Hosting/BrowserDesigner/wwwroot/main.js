import { dotnet } from './_framework/dotnet.js';

const storageKey = 'majorsilence-report-designer';

// Set by report-designer.js when another page embeds the designer: that page loads and saves the reports.
const embedder = window.frameElement?.designerEmbedder;

const runtime = await dotnet.withDiagnosticTracing(false).create();
const config = runtime.getConfig();
const { Page } = (await runtime.getAssemblyExports(config.mainAssemblyName)).HostingBrowserDesigner;

if (embedder) {
  runtime.setModuleImports('embedder', {
    started: () => embedder.started(Page),
    failed: message => embedder.failed(new Error(message)),
    changed: embedder.changed,
    canSave: embedder.canSave,
    save: embedder.save,
    canQuery: embedder.canQuery,
    query: embedder.query,
  });
  window.addEventListener('beforeunload', event => {
    if (Page.HasUnsavedChanges()) event.preventDefault();
  });
  document.getElementById('splash')?.remove();
  await runtime.runMain(config.mainAssemblyName, ['--embedded']);
} else {
  await runAlone();
}

async function runAlone() {
  // The data reports preview with. A page can put any JSON, XML or text here, from a file or made up on the spot.
  Page.AddDataFile('items.json', await (await fetch('./data/items.json')).text());

  // The recent reports, the units, and work that was not saved, from the last visit.
  let stored = '';
  try { stored = localStorage.getItem(storageKey) ?? ''; } catch { /* the browser keeps nothing for this page */ }
  function keep() {
    try { localStorage.setItem(storageKey, Page.GetState()); } catch (e) { console.warn('Nothing is kept for the next visit: ' + e); }
  }
  document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'hidden') keep(); });
  window.addEventListener('beforeunload', event => {
    keep();
    if (Page.HasUnsavedChanges()) event.preventDefault();     // the browser asks whether to leave
  });

  document.getElementById('splash')?.remove();
  await runtime.runMain(config.mainAssemblyName, [stored]);
}
