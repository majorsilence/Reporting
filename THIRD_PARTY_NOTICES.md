# Third-Party Notices

This product includes third-party components. Their licenses and copyright
notices are listed below.

---

## Bundled Fonts

The following fonts are embedded in the `Majorsilence.Forms.Drawing.Common`
assembly, which this project consumes as a NuGet package, as cross-platform
fallback fonts. They are used automatically when a font requested by a report is
not installed on the host system.

Full copyright notices and the complete OFL 1.1 license text ship with that
package, in `src/Majorsilence.Forms.Drawing.Common/Fonts/` of
<https://github.com/majorsilence/Majorsilence.Forms>.

All bundled fonts are distributed under the **SIL Open Font License, Version 1.1**.

| Font | Copyright | Replaces |
|------|-----------|---------|
| Liberation Sans | Copyright (c) 2010 Google Corporation; Copyright (c) 2012 Red Hat, Inc. | Arial |
| Liberation Serif | Copyright (c) 2010 Google Corporation; Copyright (c) 2012 Red Hat, Inc. | Times New Roman |
| Liberation Mono | Copyright (c) 2010 Google Corporation; Copyright (c) 2012 Red Hat, Inc. | Courier New |
| Carlito | Copyright (c) 2010-2013 tyPoland Lukasz Dziedzic | Calibri |
| Caladea | Copyright (c) 2012 Carolina Giovagnoli, Andres Torresi, Huerta Tipografia | Cambria |
| Noto Sans | Copyright (c) 2010-2020 Google Inc. / Google LLC | Unicode fallback |

### Test fonts

`ReportTests/Fonts/NotoSansDevanagari-Regular.ttf` (Noto Sans Devanagari, Copyright 2015
Google Inc.) is used only by the tests, to check Devanagari shaping in PDF output; it is not
shipped in any package. It is under the SIL Open Font License 1.1, whose full text is beside it
in `ReportTests/Fonts/OFL-1.1.txt`.

### SIL Open Font License 1.1 — Summary

The OFL allows the fonts to be freely used, studied, modified, and redistributed,
including bundled with or embedded in software, provided that:

- The fonts (original or modified) are not sold by themselves.
- Each copy includes the copyright notice and this license.
- Modified versions do not use the Reserved Font Names listed above.

The full license text is at
`src/Majorsilence.Forms.Drawing.Common/Fonts/OFL-1.1.txt` in
<https://github.com/majorsilence/Majorsilence.Forms>.

---

## Lucide Icons

The icons of the report designer window (its ribbon, File menu, document row and properties
panel), of the report viewer and its toolbar, of the report reader and of the map file designer are from **Lucide**, <https://github.com/lucide-icons/lucide>, taken at commit
`b13ca521ef61ef05e1ec08b9535d45e082168c6d` (2026-12-21). Only the icons that are shown are
included: unmodified SVG files in `RdlDesign/Icons/Lucide/`, `RdlViewer/Icons/Lucide/` and
`RdlMapFile/Icons/Lucide/`, embedded in the `Majorsilence.Reporting.ReportDesigner`, `RdlViewer` and
`RdlMapFile` assemblies and drawn at run time.
Lucide's licence file is beside them in each folder, is embedded in each assembly with them, and
ships in the `Majorsilence.Reporting.ReportDesigner` and `Majorsilence.Reporting.RdlViewer` packages
as `licenses/Lucide/LICENSE`.

Lucide is under the ISC License; the Lucide icons derived from the Feather project are also under
the MIT License below. Of those, the ones included are: chevron-down, chevron-left, chevron-right,
chevron-up, code, corner-down-right, database, info, italic, layers, life-buoy, log-out, minus,
moon, plus, search, server, square, table-2, trash, type, x, zoom-in, zoom-out.

```
ISC License

Copyright (c) 2026 Lucide Icons and Contributors

Permission to use, copy, modify, and/or distribute this software for any
purpose with or without fee is hereby granted, provided that the above
copyright notice and this permission notice appear in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES
WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR
ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN
ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF
OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.
```

```
The MIT License (MIT) (for the icons derived from Feather)

Copyright (c) 2013-present Cole Bemis

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

---

## Test Reports

`ReportTests/Reports/RealWorld/` holds real-world RDL reports used only by the tests, to check
how RDL 2008+ reports made with Microsoft's tools render; they are not shipped in any package.
They are unmodified copies, and each source's full licence text is beside its reports.
`ReportTests/Reports/RealWorld/README.md` lists every file with its upstream path and commit.

| Folder | Source | Copyright | Licence |
|--------|--------|-----------|---------|
| `MicrosoftSqlServerSamples/` | <https://github.com/microsoft/sql-server-samples> | Copyright (c) Microsoft Corporation | MIT (`MicrosoftSqlServerSamples/LICENSE.txt`) |
| `ReportingServicesExamples/` | <https://github.com/sql-server-projects/reporting-services-examples> | Copyright (c) 2019 Anthony Duguid | MIT (`ReportingServicesExamples/LICENSE.txt`) |
