import { dotnet } from './_framework/dotnet.js';

// Set by report-viewer.js when another page embeds the viewer: that page says which report it shows.
const embedder = window.frameElement?.viewerEmbedder;

const runtime = await dotnet.withDiagnosticTracing(false).create();
const config = runtime.getConfig();
const { Page } = (await runtime.getAssemblyExports(config.mainAssemblyName)).HostingBrowser;
runtime.setModuleImports('embedder', {
  started: () => embedder.started(Page),
  failed: message => embedder.failed(new Error(message)),
  query: request => embedder.query(request),
  open: (name, parameters) => embedder.open(name, JSON.parse(parameters)),
  picture: (report, name) => embedder.picture(report, name),
});
document.getElementById('splash')?.remove();
await runtime.runMain(config.mainAssemblyName, [embedder ? '--embedded' : globalThis.location.href]);
