using System.Runtime.CompilerServices;

// The ribbon shell, icons and drawing helpers (Shell/, Icons/) are shared with the designer, the
// reader and the map designer without being part of the viewer's public surface.
[assembly: InternalsVisibleTo("Majorsilence.Reporting.RdlDesigner")]
[assembly: InternalsVisibleTo("RdlReader")]
[assembly: InternalsVisibleTo("RdlMapFile")]
[assembly: InternalsVisibleTo("RdlViewer.Tests")]
[assembly: InternalsVisibleTo("RdlReader.Tests")]
[assembly: InternalsVisibleTo("RdlMapFile.Tests")]
[assembly: InternalsVisibleTo("RdlDesign.Tests")]
