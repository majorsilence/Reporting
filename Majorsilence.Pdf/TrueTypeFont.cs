// SPDX-License-Identifier: MIT OR Apache-2.0 OR BSD-3-Clause
// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Majorsilence.Pdf
{
    // Minimal TrueType/OpenType font parser.
    // Extracts only what is needed for embedding a CIDFont Type2 in a PDF:
    //   PostScript name, metrics (UPM, ascender, descender, bounding box),
    //   per-glyph advance widths, and the Unicode → glyph-ID mapping.
    public sealed class TrueTypeFont
    {
        private readonly byte[] _data;
        private readonly int _fontOffset; // 0 for plain TTF/OTF; >0 when font lives inside a TTC collection
        private readonly int _faceIndex;
        private int _unitsPerEm;
        private short _ascender;
        private short _descender;
        private short _lineGap;
        private int _numGlyphs;
        private int[]? _glyphOffsets;   // loca as byte offsets; built on first Subset, never changed after
        private int _numberOfHMetrics;
        private ushort[]? _advanceWidths;
        private Dictionary<int, ushort> _charToGlyph = new Dictionary<int, ushort>();
        private string? _postScriptName;
        private short _xMin, _yMin, _xMax, _yMax;
        private int _kernOffset = -1;   // the legacy 'kern' table, read on first use (see GetKerning)
        private Dictionary<uint, short>? _kernPairs;
        private int _gsubOffset = -1, _gsubLength;     // read on first use (see Ligatures)
        private Dictionary<ushort, List<ushort[]>>? _ligatures;

        // Color bitmap (CBDT/CBLC) fields — populated only when no outline glyf table is present.
        private bool _isColorBitmapOnly;
        private bool _isCff;
        private bool _isItalic;
        private int _cbdtPpem;
        // Maps glyph ID → (absolute byte offset in _data, record length)
        private readonly Dictionary<ushort, (int offset, int length)> _cbdtGlyphs =
            new Dictionary<ushort, (int, int)>();

        public int UnitsPerEm => _unitsPerEm;
        public short Ascender => _ascender;
        public short Descender => _descender;
        public short LineGap => _lineGap;
        public int NumGlyphs => _numGlyphs;
        public string PostScriptName => _postScriptName ?? "UnknownFont";
        public short XMin => _xMin;
        public short YMin => _yMin;
        public short XMax => _xMax;
        public short YMax => _yMax;
        public byte[] Data => _data;

        /// <summary>
        /// Which font of a TrueType collection this is (0 for a single-font file). <see cref="Data"/>
        /// is the whole file, so a shaper opens the font as face <see cref="FaceIndex"/> of it.
        /// </summary>
        public int FaceIndex => _faceIndex;

        /// <summary>
        /// True for an OpenType font with CFF outlines (a <c>CFF </c> table and no <c>glyf</c>),
        /// which a PDF embeds as a CIDFontType0 in <c>/FontFile3</c> rather than as TrueType.
        /// </summary>
        public bool IsCff => _isCff;

        // True for an italic or oblique face, by any of the places a font says so: a face marked in
        // only one of them already leans.
        internal bool IsItalic => _isItalic;

        // True when the font contains only color bitmap glyphs (CBDT/CBLC) and no outlines.
        public bool IsColorBitmapOnly => _isColorBitmapOnly;

        // Pixels per em for the color bitmap strike (e.g. 109 for NotoColorEmoji).
        public int ColorBitmapPpem => _cbdtPpem;

        public TrueTypeFont(string path) : this(File.ReadAllBytes(path)) { }

        public TrueTypeFont(byte[] data) : this(data, 0) { }

        /// <summary>
        /// Open one font of a TrueType collection. <paramref name="faceIndex"/> is ignored for a
        /// single-font file.
        /// </summary>
        public TrueTypeFont(byte[] data, int faceIndex)
        {
            _data = data;
            _fontOffset = DetectFontOffset(faceIndex, out _faceIndex);
            Parse();
        }

        // Returns the byte offset of the sfnt OffsetTable within _data.
        // For a plain TTF/OTF this is 0; for a TTC we jump to the requested font entry.
        private int DetectFontOffset(int faceIndex, out int usedFaceIndex)
        {
            usedFaceIndex = 0;
            if (_data.Length < 4) return 0;
            // TTC magic: 't','t','c','f'
            if (_data[0] == 0x74 && _data[1] == 0x74 && _data[2] == 0x63 && _data[3] == 0x66)
            {
                // numFonts at offset 8; the font offsets follow from offset 12
                int numFonts = _data.Length >= 12 ? S32(_data, 8) : 0;
                if (faceIndex < 0 || faceIndex >= numFonts) faceIndex = 0;
                if (_data.Length >= 16 + faceIndex * 4)
                {
                    int off = S32(_data, 12 + faceIndex * 4);
                    if (off > 0 && off < _data.Length - 12) { usedFaceIndex = faceIndex; return off; }
                }
            }
            return 0;
        }

        // ── binary helpers (big-endian) ──────────────────────────────────────

        private static ushort U16(byte[] b, int o) => (ushort)((b[o] << 8) | b[o + 1]);
        private static short  S16(byte[] b, int o) => (short)((b[o] << 8) | b[o + 1]);
        private static int    S32(byte[] b, int o) => (b[o] << 24) | (b[o+1] << 16) | (b[o+2] << 8) | b[o+3];

        // ── parsing ──────────────────────────────────────────────────────────

        private void Parse()
        {
            int numTables = U16(_data, _fontOffset + 4);
            var tables = new Dictionary<string, (int offset, int length)>(numTables, StringComparer.Ordinal);
            for (int i = 0; i < numTables; i++)
            {
                int e = _fontOffset + 12 + i * 16;
                string tag = Encoding.ASCII.GetString(_data, e, 4);
                int off = S32(_data, e + 8);
                int len = S32(_data, e + 12);
                tables[tag] = (off, len);
            }

            ParseHead(tables);
            ParseHhea(tables);
            ParseMaxp(tables);
            ParseHmtx(tables);
            ParseCmap(tables);
            ParseName(tables);
            ParseItalic(tables);
            if (tables.TryGetValue("kern", out var kern) && kern.length >= 4) _kernOffset = kern.offset;
            if (tables.TryGetValue("GSUB", out var gsub) && gsub.length >= 10) (_gsubOffset, _gsubLength) = gsub;
            _isCff = tables.ContainsKey("CFF ") && !tables.ContainsKey("glyf");
            if (!tables.ContainsKey("glyf") && tables.ContainsKey("CBDT") && tables.ContainsKey("CBLC"))
            {
                _isColorBitmapOnly = true;
                ParseColorBitmaps(tables);
            }
        }

        private void ParseHead(Dictionary<string, (int offset, int length)> t)
        {
            if (!t.TryGetValue("head", out var e)) return;
            int o = e.offset;
            _unitsPerEm = U16(_data, o + 18);
            _xMin = S16(_data, o + 36);
            _yMin = S16(_data, o + 38);
            _xMax = S16(_data, o + 40);
            _yMax = S16(_data, o + 42);
        }

        private void ParseItalic(Dictionary<string, (int offset, int length)> t)
        {
            // OS/2 fsSelection: bit 0 italic, bit 9 oblique
            if (t.TryGetValue("OS/2", out var os2) && os2.length >= 64)
                _isItalic |= (U16(_data, os2.offset + 62) & 0x0201) != 0;
            // head macStyle: bit 1 italic
            if (t.TryGetValue("head", out var head) && head.length >= 46)
                _isItalic |= (U16(_data, head.offset + 44) & 0x0002) != 0;
            // post italicAngle
            if (t.TryGetValue("post", out var post) && post.length >= 8)
                _isItalic |= S32(_data, post.offset + 4) != 0;
        }

        private void ParseHhea(Dictionary<string, (int offset, int length)> t)
        {
            if (!t.TryGetValue("hhea", out var e)) return;
            int o = e.offset;
            _ascender         = S16(_data, o + 4);
            _descender        = S16(_data, o + 6);
            _lineGap          = S16(_data, o + 8);
            _numberOfHMetrics = U16(_data, o + 34);
        }

        private void ParseMaxp(Dictionary<string, (int offset, int length)> t)
        {
            if (!t.TryGetValue("maxp", out var e)) return;
            _numGlyphs = U16(_data, e.offset + 4);
        }

        private void ParseHmtx(Dictionary<string, (int offset, int length)> t)
        {
            if (!t.TryGetValue("hmtx", out var e)) return;
            int o = e.offset;
            _advanceWidths = new ushort[_numGlyphs];
            int nHM = Math.Min(_numberOfHMetrics, _numGlyphs);
            for (int i = 0; i < nHM; i++)
                _advanceWidths[i] = U16(_data, o + i * 4);
            ushort last = nHM > 0 ? _advanceWidths[nHM - 1] : (ushort)0;
            for (int i = nHM; i < _numGlyphs; i++)
                _advanceWidths[i] = last;
        }

        private void ParseCmap(Dictionary<string, (int offset, int length)> t)
        {
            _charToGlyph = new Dictionary<int, ushort>();
            if (!t.TryGetValue("cmap", out var e)) return;
            int tableBase = e.offset;
            int numSub = U16(_data, tableBase + 2);

            // Prefer: platform 3 enc 10 format 12, then 3/1 format 4, then 0/* format 4, then
            // a symbol font's own table (3/0 format 4)
            int bestOff = -1, bestPri = -2;
            bool symbol = false;
            for (int i = 0; i < numSub; i++)
            {
                int r = tableBase + 4 + i * 8;
                int pid = U16(_data, r);
                int eid = U16(_data, r + 2);
                int subOff = tableBase + S32(_data, r + 4);
                int fmt = U16(_data, subOff);
                int pri = -1;
                if (pid == 3 && eid == 10 && fmt == 12) pri = 3;
                else if (pid == 3 && eid ==  1 && fmt ==  4) pri = 2;
                else if (pid == 0 && eid ==  3 && fmt ==  4) pri = 1;
                else if (pid == 0 &&               fmt ==  4) pri = 0;
                else if (pid == 3 && eid ==  0 && fmt ==  4) pri = -1;
                else continue;
                if (pri > bestPri) { bestPri = pri; bestOff = subOff; symbol = pri == -1; }
            }

            if (bestOff < 0) return;
            int format = U16(_data, bestOff);
            if (format == 4)  ParseCmapFormat4(bestOff);
            if (format == 12) ParseCmapFormat12(bestOff);

            // A symbol font (Wingdings, Webdings, Symbol) keeps its glyphs at U+F020 to U+F0FF,
            // and text set in it holds the characters 0x20 to 0xFF: a bullet in Wingdings is
            // the character 0xA7. Each glyph answers to both.
            if (symbol)
            {
                for (int c = 0x20; c <= 0xFF; c++)
                    if (!_charToGlyph.ContainsKey(c) && _charToGlyph.TryGetValue(0xF000 + c, out ushort gid))
                        _charToGlyph[c] = gid;
            }
        }

        private void ParseCmapFormat4(int o)
        {
            int segCount      = U16(_data, o + 6) / 2;
            int endCodesOff   = o + 14;
            int startCodesOff = endCodesOff + 2 + segCount * 2;
            int idDeltaOff    = startCodesOff + segCount * 2;
            int idRangeOffOff = idDeltaOff + segCount * 2;

            for (int i = 0; i < segCount; i++)
            {
                int endCode = U16(_data, endCodesOff + i * 2);
                if (endCode == 0xFFFF) break;
                int startCode = U16(_data, startCodesOff + i * 2);
                int delta     = S16(_data, idDeltaOff + i * 2);
                int rangeOff  = U16(_data, idRangeOffOff + i * 2);

                for (int c = startCode; c <= endCode; c++)
                {
                    ushort gid;
                    if (rangeOff == 0)
                    {
                        gid = (ushort)((c + delta) & 0xFFFF);
                    }
                    else
                    {
                        int ptr = idRangeOffOff + i * 2 + rangeOff + (c - startCode) * 2;
                        if (ptr + 1 >= _data.Length) { gid = 0; }
                        else
                        {
                            ushort raw = U16(_data, ptr);
                            gid = raw == 0 ? (ushort)0 : (ushort)((raw + delta) & 0xFFFF);
                        }
                    }
                    if (gid != 0) _charToGlyph[c] = gid;
                }
            }
        }

        private void ParseCmapFormat12(int o)
        {
            int numGroups = S32(_data, o + 12);
            for (int i = 0; i < numGroups; i++)
            {
                int e2    = o + 16 + i * 12;
                int start = S32(_data, e2);
                int end   = S32(_data, e2 + 4);
                int glyph = S32(_data, e2 + 8);
                for (int c = start; c <= end; c++)
                    _charToGlyph[c] = (ushort)(glyph + (c - start));
            }
        }

        private void ParseName(Dictionary<string, (int offset, int length)> t)
        {
            if (!t.TryGetValue("name", out var e)) return;
            int o = e.offset;
            int count   = U16(_data, o + 2);
            int strBase = o + U16(_data, o + 4);
            string? latinName = null, unicodeName = null;
            for (int i = 0; i < count; i++)
            {
                int r   = o + 6 + i * 12;
                int pid = U16(_data, r);
                int nid = U16(_data, r + 6);
                int len = U16(_data, r + 8);
                int off = U16(_data, r + 10);
                if (nid != 6) continue;
                if (pid == 3) unicodeName = Encoding.BigEndianUnicode.GetString(_data, strBase + off, len);
                else          latinName   = Encoding.ASCII.GetString(_data, strBase + off, len);
            }
            _postScriptName = unicodeName ?? latinName;
        }

        // ── CBDT / CBLC color bitmap parsing ────────────────────────────────

        // Parses the CBLC index and maps every glyph ID to its record position in CBDT.
        // Supports IndexSubTable formats 1 (uint32 offsets) and 3 (uint16 offsets).
        // Images are expected to be CBDT format 17: SmallGlyphMetrics(5) + uint32 length + PNG.
        private void ParseColorBitmaps(Dictionary<string, (int offset, int length)> tables)
        {
            if (!tables.TryGetValue("CBLC", out var cblcEntry) ||
                !tables.TryGetValue("CBDT", out var cbdtEntry)) return;

            int cblc = cblcEntry.offset;
            int cbdt = cbdtEntry.offset;

            int numSizes = S32(_data, cblc + 4);
            if (numSizes <= 0) return;

            // Pick the size table with the largest ppem (best quality).
            int bestPpem = -1, bestBst = -1;
            for (int si = 0; si < numSizes; si++)
            {
                int bst = cblc + 8 + si * 48;
                int ppem = _data[bst + 44]; // ppemX
                if (ppem > bestPpem) { bestPpem = ppem; bestBst = bst; }
            }
            if (bestBst < 0) return;
            _cbdtPpem = bestPpem;

            int idxArrOff = S32(_data, bestBst);      // offset within CBLC
            int numSubTables = S32(_data, bestBst + 8);
            int istaBase = cblc + idxArrOff;

            for (int sti = 0; sti < numSubTables; sti++)
            {
                int entry = istaBase + sti * 8;
                int firstGlyph = U16(_data, entry);
                int lastGlyph  = U16(_data, entry + 2);
                int addlOff    = S32(_data, entry + 4); // from istaBase
                int ist = istaBase + addlOff;           // IndexSubTable header

                int idxFmt     = U16(_data, ist);
                // imageFormat at ist+2 (not needed — we always parse as format 17)
                int imgDataOff = S32(_data, ist + 4);   // offset from CBDT start

                if (idxFmt == 1)
                {
                    // uint32 offsets
                    for (int gi = firstGlyph; gi <= lastGlyph; gi++)
                    {
                        int idx = gi - firstGlyph;
                        int o0 = S32(_data, ist + 8 + idx * 4);
                        int o1 = S32(_data, ist + 8 + (idx + 1) * 4);
                        if (o1 <= o0) continue;
                        _cbdtGlyphs[(ushort)gi] = (cbdt + imgDataOff + o0, o1 - o0);
                    }
                }
                else if (idxFmt == 3)
                {
                    // uint16 offsets
                    for (int gi = firstGlyph; gi <= lastGlyph; gi++)
                    {
                        int idx = gi - firstGlyph;
                        int o0 = U16(_data, ist + 8 + idx * 2);
                        int o1 = U16(_data, ist + 8 + (idx + 1) * 2);
                        if (o1 <= o0) continue;
                        _cbdtGlyphs[(ushort)gi] = (cbdt + imgDataOff + o0, o1 - o0);
                    }
                }
            }
        }

        // Extracts the raw PNG bytes for a color bitmap glyph and returns its pixel metrics.
        // The record layout is: SmallGlyphMetrics(5 bytes) + uint32 pngLength + PNG data.
        public bool TryGetGlyphPng(ushort glyphId,
            out byte[] pngData,
            out byte pixelWidth, out byte pixelHeight,
            out sbyte bearingX, out sbyte bearingY)
        {
            pngData = Array.Empty<byte>();
            pixelWidth = pixelHeight = 0;
            bearingX = bearingY = 0;

            if (!_cbdtGlyphs.TryGetValue(glyphId, out var rec)) return false;
            int o = rec.offset;
            if (o + 9 > _data.Length) return false;

            pixelHeight = _data[o];
            pixelWidth  = _data[o + 1];
            bearingX    = (sbyte)_data[o + 2];
            bearingY    = (sbyte)_data[o + 3];
            // advance at _data[o + 4] — use hmtx instead

            int pngLen = S32(_data, o + 5);
            if (pngLen <= 0 || o + 9 + pngLen > _data.Length) return false;

            pngData = new byte[pngLen];
            Buffer.BlockCopy(_data, o + 9, pngData, 0, pngLen);
            return true;
        }

        // ── public API ───────────────────────────────────────────────────────

        public ushort GetGlyphId(int codePoint)
        {
            _charToGlyph.TryGetValue(codePoint, out var gid);
            return gid;
        }

        public ushort GetAdvanceWidth(ushort glyphId)
        {
            if (_advanceWidths == null || glyphId >= _advanceWidths.Length) return 0;
            return _advanceWidths[glyphId];
        }

        public float GetWidthPoint(string text, float fontSize) => GetWidthPoint(text, fontSize, false);

        /// <summary>
        /// The width of <paramref name="text"/> in points; with <paramref name="kerning"/>, each
        /// pair of consecutive glyphs moved together or apart by the font's pair kerning
        /// (<see cref="GetKerning"/>).
        /// </summary>
        public float GetWidthPoint(string text, float fontSize, bool kerning) => GetWidthPoint(text, fontSize, kerning, null);

        /// <summary>
        /// <see cref="GetWidthPoint(string, float, bool)"/>, with no pair kerned of which either
        /// character is one of <paramref name="unkerned"/>.
        /// </summary>
        public float GetWidthPoint(string text, float fontSize, bool kerning, string? unkerned)
        {
            if (_unitsPerEm == 0 || _advanceWidths == null || text == null) return 0f;
            float total = 0f;
            kerning = kerning && HasKerning;
            ushort previous = 0;
            int previousCp = 0;
            for (int i = 0; i < text.Length; i++)
            {
                int cp;
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    cp = char.ConvertToUtf32(text[i], text[i + 1]);
                    i++;
                }
                else
                {
                    cp = text[i];
                }
                ushort gid = GetGlyphId(cp);
                total += GetAdvanceWidth(gid);
                if (kerning)
                {
                    if (previous != 0 && !IsUnkerned(unkerned, previousCp, cp)) total += GetKerning(previous, gid);
                    previous = gid;
                    previousCp = cp;
                }
            }
            return total / _unitsPerEm * fontSize;
        }

        /// <summary>
        /// <see cref="GetWidthPoint(string, float, bool, string)"/> with the font size, each glyph's
        /// advance and each pair's kerning rounded to whole units of 1/<paramref name="unitsPerInch"/>
        /// inch, a half up: the width a print layout kept in such units gives the text. An advance is
        /// taken in whole thousandths of the em, as a PDF's width tables give it, before it is one in units.
        /// </summary>
        public float GetWidthPoint(string text, float fontSize, bool kerning, string? unkerned, int unitsPerInch)
        {
            if (unitsPerInch <= 0) return GetWidthPoint(text, fontSize, kerning, unkerned);
            if (_unitsPerEm == 0 || _advanceWidths == null || text == null) return 0f;
            long size = Thousandths(fontSize, unitsPerInch);
            long total = 0;
            kerning = kerning && HasKerning;
            ushort previous = 0;
            int previousCp = 0;
            for (int i = 0; i < text.Length; i++)
            {
                int cp = text[i];
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                    cp = char.ConvertToUtf32(text[i], text[++i]);
                ushort gid = GetGlyphId(cp);
                total += WholeAdvance(gid, size);
                if (kerning && previous != 0 && !IsUnkerned(unkerned, previousCp, cp))
                {
                    int pair = GetKerning(previous, gid);
                    total += Math.Sign(pair) * RoundHalfUp(Math.Abs(pair) * size, 1000L * _unitsPerEm);
                }
                previous = gid;
                previousCp = cp;
            }
            return (float)(total * 72.0 / unitsPerInch);
        }

        /// <summary>
        /// The width of <paramref name="text"/> kerned a stretch at a time (<see cref="KerningStretches"/>), each
        /// pair by whole units of 1/<paramref name="kerningUnitsPerInch"/> inch (<see cref="StretchKerning"/>).
        /// The advances are the font's own, or whole units with <paramref name="wholeAdvances"/>.
        /// </summary>
        public float GetStretchWidthPoint(string text, float fontSize, int kerningUnitsPerInch, bool wholeAdvances)
        {
            if (_unitsPerEm == 0 || _advanceWidths == null || text == null) return 0f;
            long size = Thousandths(fontSize, kerningUnitsPerInch);
            double perFontUnit = size / 1000.0 / _unitsPerEm;
            double total = 0;
            for (int i = 0; i < text.Length; i++)
            {
                int cp = text[i];
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                    cp = char.ConvertToUtf32(text[i], text[++i]);
                ushort gid = GetGlyphId(cp);
                total += wholeAdvances ? WholeAdvance(gid, size) : GetAdvanceWidth(gid) * perFontUnit;
            }
            if (StretchKerning(text, fontSize, kerningUnitsPerInch) is { } kerning)
                foreach (int units in kerning)
                    total += units;
            return (float)(total * 72.0 / kerningUnitsPerInch);
        }

        // The glyph's advance in whole thousandths of the em: Calibri's "n", 1076/2048, is 525 of them, so
        // 103.4 twips at 9.85pt and not 103.502, which would count as 104.
        private long TabledAdvance(ushort glyphId) =>
            (long)Math.Round(GetAdvanceWidth(glyphId) * 1000.0 / _unitsPerEm);

        // The font size in thousandths of a unit. One such as 8.95 is not a whole number of units as a float; it is
        // taken as the one it is nearest. What follows is worked out in whole numbers, so that a half is one: as
        // doubles, 340 thousandths of 8.75pt, 59.5 twips, are a little under it.
        private static long Thousandths(float fontSize, int unitsPerInch) =>
            (long)Math.Round(fontSize * 1000.0 * unitsPerInch / 72);

        private long WholeAdvance(ushort glyphId, long size) => RoundHalfUp(TabledAdvance(glyphId) * size, 1000000);

        // value / divisor as a whole number, a half up
        private static long RoundHalfUp(long value, long divisor)
        {
            long twice = 2 * value + divisor;
            return twice >= 0 ? twice / (2 * divisor) : -((-twice + 2 * divisor - 1) / (2 * divisor));
        }

        /// <summary>
        /// The kerning before each character of <paramref name="text"/> in units of 1/<paramref name="unitsPerInch"/>
        /// inch, or null where there is none. Pairs are kerned within the stretches <see cref="KerningStretches"/>
        /// says are, never across the end of one. A pair takes what its kerning changes the first glyph's advance
        /// by, both rounded to a whole unit, a half up: an advance of 94.4 units kerned by 1.8 is 93, one less than 94.
        /// </summary>
        public int[]? StretchKerning(string text, float fontSize, int unitsPerInch)
        {
            if (string.IsNullOrEmpty(text) || !HasKerning || unitsPerInch <= 0 || _unitsPerEm == 0) return null;
            long size = Thousandths(fontSize, unitsPerInch);
            int[]? kerning = null;
            foreach (var (start, length, kerned) in Stretches(text))
            {
                if (!kerned) continue;
                ushort previous = 0;
                for (int i = start; i < start + length; i++)
                {
                    int at = i, cp = text[i];
                    if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                        cp = char.ConvertToUtf32(text[i], text[++i]);
                    ushort gid = GetGlyphId(cp);
                    int pair = at > start ? GetKerning(previous, gid) : 0;
                    if (pair != 0)
                    {
                        long advance = TabledAdvance(previous);
                        (kerning ??= new int[text.Length])[at] = (int)(
                            RoundHalfUp((advance * _unitsPerEm + 1000L * pair) * size, 1000000L * _unitsPerEm) - RoundHalfUp(advance * size, 1000000));
                    }
                    previous = gid;
                }
            }
            return kerning;
        }

        /// <summary>
        /// The parts of <paramref name="text"/> a print layout that kerns a stretch at a time sets one after
        /// the other: those it kerns and those it does not, by turns. A stretch is letters, digits or ASCII
        /// punctuation with the spaces after them; characters outside ASCII count as letters. None is kerned
        /// that holds a ligature of the font's (its standard, <c>liga</c>, ones for Latin), which such a
        /// layout does not draw but gives up kerning for: in Calibri, the whole of "utility service".
        /// </summary>
        public IReadOnlyList<(int Start, int Length, bool Kerned)> KerningStretches(string text)
        {
            var parts = new List<(int Start, int Length, bool Kerned)>();
            if (string.IsNullOrEmpty(text)) return parts;
            foreach (var stretch in Stretches(text))
            {
                if (parts.Count > 0 && parts[parts.Count - 1].Kerned == stretch.Kerned)
                    parts[parts.Count - 1] = (parts[parts.Count - 1].Start, parts[parts.Count - 1].Length + stretch.Length, stretch.Kerned);
                else
                    parts.Add(stretch);
            }
            return parts;
        }

        private IEnumerable<(int Start, int Length, bool Kerned)> Stretches(string text)
        {
            int start = 0, kind = 0;
            for (int i = 0; i <= text.Length; i++)
            {
                int next = i == text.Length ? -1 : StretchKind(text[i]);
                if (next == 0 || next == kind) continue;
                if (kind != 0 || next == -1)
                {
                    if (i > start) yield return (start, i - start, IsKernedStretch(text, start, i));
                    start = i;
                }
                kind = next;
            }
        }

        // 0 for a space, which goes with what is before it.
        private static int StretchKind(char c) =>
            c == ' ' ? 0 : c >= '0' && c <= '9' ? 2 : c > ' ' && c < 0x7F && !(c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z') ? 3 : 1;

        // Whether some pair of the stretch is one the font kerns, and no run of its glyphs is a ligature.
        private bool IsKernedStretch(string text, int start, int end)
        {
            if (!HasKerning) return false;
            var glyphs = new List<ushort>(end - start);
            for (int i = start; i < end; i++)
            {
                int cp = text[i];
                if (char.IsHighSurrogate(text[i]) && i + 1 < end && char.IsLowSurrogate(text[i + 1]))
                    cp = char.ConvertToUtf32(text[i], text[++i]);
                glyphs.Add(GetGlyphId(cp));
            }
            bool kerned = false;
            for (int i = 0; i < glyphs.Count; i++)
            {
                if (Ligatures.TryGetValue(glyphs[i], out var ligatures))
                    foreach (ushort[] rest in ligatures)
                    {
                        int k = 0;
                        while (k < rest.Length && i + 1 + k < glyphs.Count && glyphs[i + 1 + k] == rest[k]) k++;
                        if (k == rest.Length) return false;
                    }
                kerned |= i > 0 && GetKerning(glyphs[i - 1], glyphs[i]) != 0;
            }
            return kerned;
        }

        // The glyph sequences the font's GSUB table joins in Latin text by its standard ligatures: the
        // glyphs after the first, by the first. Read once, on first use, as KernPairs is.
        private Dictionary<ushort, List<ushort[]>> Ligatures
        {
            get
            {
                var ligatures = _ligatures;
                if (ligatures != null) return ligatures;
                ligatures = new Dictionary<ushort, List<ushort[]>>();
                if (_gsubOffset >= 0)
                {
                    try { ReadLigatures(_gsubOffset, ligatures); }
                    catch (Exception e) when (e is IndexOutOfRangeException or ArgumentOutOfRangeException)
                    { ligatures.Clear(); }   // a damaged table: the font has none
                }
                _ligatures = ligatures;
                return ligatures;
            }
        }

        private void ReadLigatures(int gsub, Dictionary<ushort, List<ushort[]>> ligatures)
        {
            int scripts = gsub + U16(_data, gsub + 4), features = gsub + U16(_data, gsub + 6), lookups = gsub + U16(_data, gsub + 8);
            int script = -1;
            for (int i = 0; i < U16(_data, scripts); i++)
            {
                string tag = Encoding.ASCII.GetString(_data, scripts + 2 + i * 6, 4);
                if (tag == "latn" || tag == "DFLT" && script < 0) script = scripts + U16(_data, scripts + 6 + i * 6);
            }
            if (script < 0 || U16(_data, script) == 0) return;
            int language = script + U16(_data, script);
            for (int i = 0; i < U16(_data, language + 4); i++)
            {
                int record = features + 2 + U16(_data, language + 6 + i * 2) * 6;
                if (Encoding.ASCII.GetString(_data, record, 4) != "liga") continue;
                int feature = features + U16(_data, record + 4);
                for (int k = 0; k < U16(_data, feature + 2); k++)
                {
                    int lookup = lookups + U16(_data, lookups + 2 + U16(_data, feature + 4 + k * 2) * 2);
                    for (int s = 0; s < U16(_data, lookup + 4); s++)
                    {
                        int type = U16(_data, lookup), sub = lookup + U16(_data, lookup + 6 + s * 2);
                        if (type == 7) { type = U16(_data, sub + 2); sub += S32(_data, sub + 4); }    // an extension subtable
                        if (type == 4 && sub < gsub + _gsubLength) ReadLigatureSubtable(sub, ligatures);
                    }
                }
            }
        }

        private void ReadLigatureSubtable(int sub, Dictionary<ushort, List<ushort[]>> ligatures)
        {
            int coverage = sub + U16(_data, sub + 2), format = U16(_data, coverage), count = U16(_data, coverage + 2);
            for (int i = 0; i < count; i++)
            {
                if (format == 1)
                    ReadLigatureSet(U16(_data, coverage + 4 + i * 2), i);
                else
                {
                    int range = coverage + 4 + i * 6, first = U16(_data, range);
                    for (int g = first; g <= U16(_data, range + 2); g++)
                        ReadLigatureSet((ushort)g, U16(_data, range + 4) + g - first);
                }
            }

            void ReadLigatureSet(ushort glyph, int index)
            {
                if (index >= U16(_data, sub + 4)) return;
                int set = sub + U16(_data, sub + 6 + index * 2);
                if (!ligatures.TryGetValue(glyph, out var ofGlyph)) ligatures[glyph] = ofGlyph = new List<ushort[]>();
                for (int l = 0; l < U16(_data, set); l++)
                {
                    int ligature = set + U16(_data, set + 2 + l * 2);
                    var rest = new ushort[Math.Max(0, U16(_data, ligature + 2) - 1)];
                    for (int c = 0; c < rest.Length; c++) rest[c] = U16(_data, ligature + 4 + c * 2);
                    if (rest.Length > 0) ofGlyph.Add(rest);
                }
            }
        }

        /// <summary>Whether the pair of <paramref name="first"/> and <paramref name="second"/> is left unkerned: either is one of <paramref name="unkerned"/>.</summary>
        public static bool IsUnkerned(string? unkerned, int first, int second) =>
            unkerned != null && (first < 0x10000 && unkerned.IndexOf((char)first) >= 0 || second < 0x10000 && unkerned.IndexOf((char)second) >= 0);

        /// <summary>Whether the font has a horizontal pair kerning table (the legacy <c>kern</c> table).</summary>
        public bool HasKerning => KernPairs.Count > 0;

        /// <summary>
        /// How much closer (negative) or further apart (positive) the glyph <paramref name="right"/>
        /// is set after <paramref name="left"/>, in font units, from the font's <c>kern</c> table;
        /// 0 for a pair it does not list.
        /// </summary>
        public short GetKerning(ushort left, ushort right)
        {
            KernPairs.TryGetValue(((uint)left << 16) | right, out short value);
            return value;
        }

        private static readonly Dictionary<uint, short> NoKernPairs = new Dictionary<uint, short>();

        // The pairs of the kern table's horizontal format 0 subtables (the Windows version 0
        // layout), summed over the subtables, or replaced by one with the override bit. Subtables
        // of minimum values or cross-stream (vertical) adjustments are not kerning in the line's
        // direction and are skipped. Read once, on first use; a race only reads the same pairs twice.
        private Dictionary<uint, short> KernPairs
        {
            get
            {
                var pairs = _kernPairs;
                if (pairs != null) return pairs;
                pairs = _kernOffset < 0 ? NoKernPairs : ReadKernPairs(_kernOffset);
                _kernPairs = pairs;
                return pairs;
            }
        }

        private Dictionary<uint, short> ReadKernPairs(int o)
        {
            if (U16(_data, o) != 0) return NoKernPairs;     // the Apple (version 1) layout is not read
            var pairs = new Dictionary<uint, short>();
            int nTables = U16(_data, o + 2);
            int sub = o + 4;
            for (int t = 0; t < nTables && sub + 6 <= _data.Length; t++)
            {
                int length = U16(_data, sub + 2);
                int coverage = U16(_data, sub + 4);
                int next = sub + Math.Max(length, 6);
                if ((coverage >> 8) == 0 && sub + 14 <= _data.Length)
                {
                    int nPairs = U16(_data, sub + 6);
                    // A large table's 16-bit length overflows, so the pairs end where their count says.
                    next = sub + 14 + nPairs * 6;
                    bool usable = (coverage & 0x07) == 0x01;  // horizontal, not minimum, not cross-stream
                    bool replace = (coverage & 0x08) != 0;
                    for (int p = 0; usable && p < nPairs && sub + 14 + p * 6 + 6 <= _data.Length; p++)
                    {
                        int r = sub + 14 + p * 6;
                        uint key = ((uint)U16(_data, r) << 16) | U16(_data, r + 2);
                        short value = S16(_data, r + 4);
                        if (!replace && pairs.TryGetValue(key, out short existing)) value = (short)(existing + value);
                        pairs[key] = value;
                    }
                }
                sub = next;
            }
            return pairs.Count == 0 ? NoKernPairs : pairs;
        }

        private Dictionary<ushort, int>? _glyphToChar;

        /// <summary>
        /// The character the font's cmap maps to the glyph (the lowest, when it maps several), or
        /// false when none does. The glyphs a shaper substitutes - Arabic joining forms, ligatures,
        /// Indic conjuncts - mostly have none, or only an Arabic presentation-form character.
        /// </summary>
        public bool TryGetCharacterFor(ushort glyphId, out int codePoint)
        {
            var map = _glyphToChar;
            if (map == null)
            {
                // Built once; a race only builds the same map twice. Never changed once published.
                map = new Dictionary<ushort, int>(_charToGlyph.Count);
                foreach (var kv in _charToGlyph)
                    if (!map.TryGetValue(kv.Value, out int existing) || kv.Key < existing)
                        map[kv.Value] = kv.Key;
                _glyphToChar = map;
            }
            return map.TryGetValue(glyphId, out codePoint);
        }

        /// <summary>Whether some character maps to the glyph in the font's cmap.</summary>
        public bool HasCharacterFor(ushort glyphId) => TryGetCharacterFor(glyphId, out _);

        // Returns all Unicode code-point → glyph-ID pairs present in the font.
        public IEnumerable<(int codePoint, ushort glyphId)> GetCharGlyphMappings()
            => _charToGlyph.Select(kv => (kv.Key, kv.Value));

        // ── font subsetting ──────────────────────────────────────────────────

        // Tables removed when subsetting. A PDF viewer positions every glyph from the content
        // stream, so OpenType/AAT layout tables are never consulted; the rest are rasterizer
        // hints, legacy metrics, or (DSIG) a signature that subsetting invalidates anyway.
        // Left in, they dominate the embedded font: for NotoSans-Regular, GPOS alone is 67 KB
        // and the version 2.0 post (glyph names) another 35 KB, against 660 bytes of outlines
        // for a three-glyph subset.
        private static readonly HashSet<string> DiscardedInSubset = new(StringComparer.Ordinal)
        {
            // OpenType layout
            "GPOS", "GSUB", "GDEF", "BASE", "JSTF", "MATH",
            // Apple Advanced Typography
            "morx", "mort", "feat", "prop", "lcar", "opbd", "bsln", "just", "trak", "Zapf",
            // device metrics and rasterizer hints
            "hdmx", "LTSH", "VDMX", "gasp", "PCLT", "fdsc", "fmtx",
            // kerning is applied by the producer, not the viewer
            "kern",
            // invalidated by any modification to the font
            "DSIG",
        };

        // A version 3.0 post table: same header fields as version 2.0 but no glyph-name array.
        // italicAngle/underline/isFixedPitch are zeroed - nothing in a PDF reads them, and the
        // FontDescriptor carries the values that matter.
        private static readonly byte[] PostVersion3 =
        {
            0x00, 0x03, 0x00, 0x00, // version 3.0
            0x00, 0x00, 0x00, 0x00, // italicAngle
            0x00, 0x00,             // underlinePosition
            0x00, 0x00,             // underlineThickness
            0x00, 0x00, 0x00, 0x00, // isFixedPitch
            0x00, 0x00, 0x00, 0x00, // minMemType42
            0x00, 0x00, 0x00, 0x00, // maxMemType42
            0x00, 0x00, 0x00, 0x00, // minMemType1
            0x00, 0x00, 0x00, 0x00, // maxMemType1
        };


        /// <summary>
        /// For a CFF-outline font, the bare <c>CFF </c> table reduced to <paramref name="usedGlyphIds"/>
        /// (glyph 0 is always kept; glyph IDs and CIDs are the same number). This is what a PDF
        /// embeds as <c>/FontFile3</c> with <c>/Subtype /CIDFontType0C</c>: the viewer needs none
        /// of the other OpenType tables, which for a CJK font are most of its size.
        /// </summary>
        public byte[] SubsetCff(HashSet<ushort> usedGlyphIds)
        {
            int numTables = U16(_data, _fontOffset + 4);
            for (int i = 0; i < numTables; i++)
            {
                int e = _fontOffset + 12 + i * 16;
                if (Encoding.ASCII.GetString(_data, e, 4) != "CFF ") continue;
                var cff = new byte[S32(_data, e + 12)];
                Buffer.BlockCopy(_data, S32(_data, e + 8), cff, 0, cff.Length);
                return CffSubsetter.Subset(cff, usedGlyphIds);
            }
            throw new InvalidOperationException("The font has no CFF table.");
        }

        // Returns a new font binary containing only the glyphs in usedGlyphIds
        // (plus glyph 0 / .notdef and any composite components).
        // All other glyph slots are present in loca/glyf as zero-length entries
        // so original glyph IDs remain valid — no re-encoding needed.
        public byte[] Subset(HashSet<ushort> usedGlyphIds)
        {
            // Parse table directory (honoring TTC offset when applicable)
            int numTables = U16(_data, _fontOffset + 4);
            var tables = new Dictionary<string, (int offset, int length)>(numTables, StringComparer.Ordinal);
            for (int i = 0; i < numTables; i++)
            {
                int e = _fontOffset + 12 + i * 16;
                string tag = Encoding.ASCII.GetString(_data, e, 4);
                tables[tag] = (S32(_data, e + 8), S32(_data, e + 12));
            }

            byte[]? newCff = null;
            byte[]? newGlyfData = null, newLocaData = null, newHead = null;
            if (_isCff)
            {
                if (!tables.ContainsKey("CFF ")) return _data;
                newCff = SubsetCff(usedGlyphIds);
            }
            else
            {
                if (!tables.TryGetValue("loca", out var locaEntry) ||
                    !tables.TryGetValue("glyf", out var glyfEntry) ||
                    !tables.TryGetValue("head", out var headEntry))
                    return _data; // can't subset without these tables
                SubsetGlyf(usedGlyphIds, locaEntry, glyfEntry, headEntry, out newGlyfData, out newLocaData, out newHead);
            }

            // Assemble the tables: replace glyf / loca / head, stub out post, drop the ones a PDF
            // consumer never reads. Dropping is by explicit list rather than keeping a fixed set,
            // so tables this code does not know about - CBDT/CBLC colour bitmaps most importantly
            // (see IsColorBitmapOnly) - survive untouched.
            var tagList = new List<string>(tables.Keys.Count);
            foreach (var tag in tables.Keys)
                if (!DiscardedInSubset.Contains(tag))
                    tagList.Add(tag);
            tagList.Sort(StringComparer.Ordinal);
            int nT = tagList.Count;

            // Where each table's bytes come from: a rebuilt array, or the original font data copied as it is.
            var srcArray = new byte[nT][];
            var srcOffset = new int[nT];
            var srcLength = new int[nT];
            for (int t = 0; t < nT; t++)
            {
                string tag = tagList[t];
                if      (tag == "glyf") srcArray[t] = newGlyfData!;
                else if (tag == "loca") srcArray[t] = newLocaData!;
                else if (tag == "head" && newHead != null) srcArray[t] = newHead;
                else if (tag == "CFF " && newCff != null) srcArray[t] = newCff;
                else if (tag == "post") srcArray[t] = PostVersion3;
                else
                {
                    var (off, len) = tables[tag];
                    srcArray[t] = _data;
                    srcOffset[t] = off;
                    srcLength[t] = len;
                    continue;
                }
                srcLength[t] = srcArray[t].Length;
            }

            // Lay out the tables (each padded to 4 bytes)
            int headerBytes = 12 + nT * 16;
            var tableOffset = new int[nT];
            int cursor = headerBytes;
            int headIndex = -1;
            for (int t = 0; t < nT; t++)
            {
                tableOffset[t] = cursor;
                if (tagList[t] == "head") headIndex = t;
                cursor += srcLength[t];
                if (cursor % 4 != 0) cursor += 4 - cursor % 4;
            }

            // Write font bytes
            byte[] output = new byte[cursor];

            // Offset table (sfVersion, numTables, searchRange, entrySelector, rangeShift)
            int sfVer = S32(_data, _fontOffset); // for TTC _fontOffset points to the actual OffsetTable
            WriteU32(output, 0, (uint)sfVer);
            WriteU16(output, 4, (ushort)nT);
            int p2 = 1; while (p2 * 2 <= nT) p2 *= 2;
            WriteU16(output, 6, (ushort)(p2 * 16));
            int es = 0; int tmp = p2; while (tmp > 1) { tmp >>= 1; es++; }
            WriteU16(output, 8,  (ushort)es);
            WriteU16(output, 10, (ushort)((nT - p2) * 16));

            // Table directory + data
            int dirBase = 12;
            for (int t = 0; t < nT; t++)
            {
                uint tcs = TableChecksum(srcArray[t], srcOffset[t], srcLength[t]);
                string tag = tagList[t];
                for (int c = 0; c < 4; c++)
                    output[dirBase + c] = c < tag.Length ? (byte)tag[c] : (byte)' ';
                WriteU32(output, dirBase + 4,  tcs);
                WriteU32(output, dirBase + 8,  (uint)tableOffset[t]);
                WriteU32(output, dirBase + 12, (uint)srcLength[t]);
                dirBase += 16;
                Buffer.BlockCopy(srcArray[t], srcOffset[t], output, tableOffset[t], srcLength[t]);
            }

            // Fix head.checkSumAdjustment (bytes 8-11 of the head table in output)
            int headOutOff = tableOffset[headIndex];
            output[headOutOff + 8] = output[headOutOff + 9] =
            output[headOutOff + 10] = output[headOutOff + 11] = 0;
            uint whole = TableChecksum(output, 0, output.Length);
            WriteU32(output, headOutOff + 8, 0xB1B0AFBA - whole);

            return output;
        }

        // Copy only the used glyphs (and composite components) of a TrueType font's glyf table, as a long-format loca.
        private void SubsetGlyf(HashSet<ushort> usedGlyphIds,
            (int offset, int length) locaEntry, (int offset, int length) glyfEntry, (int offset, int length) headEntry,
            out byte[] newGlyfData, out byte[] newLocaData, out byte[] newHead)
        {
            int locFormat = S16(_data, headEntry.offset + 50); // 0=short, 1=long

            // Read loca once per font: the fonts are shared by every document, and the array is never changed
            // after it is built, so two threads racing to build it publish equal contents.
            int[]? glyphOffsets = _glyphOffsets;
            if (glyphOffsets == null)
            {
                glyphOffsets = new int[_numGlyphs + 1];
                if (locFormat == 0)
                    for (int i = 0; i <= _numGlyphs; i++)
                        glyphOffsets[i] = U16(_data, locaEntry.offset + i * 2) * 2;
                else
                    for (int i = 0; i <= _numGlyphs; i++)
                        glyphOffsets[i] = (int)(uint)S32(_data, locaEntry.offset + i * 4);
                _glyphOffsets = glyphOffsets;
            }

            // Expand to include glyph 0 and composite components
            var needed = new HashSet<ushort>(usedGlyphIds) { 0 };
            var queue = new Queue<ushort>(needed);
            while (queue.Count > 0)
            {
                ushort gid = queue.Dequeue();
                if (gid >= _numGlyphs) continue;
                int gLen = glyphOffsets[gid + 1] - glyphOffsets[gid];
                if (gLen < 10) continue;
                int gOff = glyfEntry.offset + glyphOffsets[gid];
                if (S16(_data, gOff) >= 0) continue; // simple glyph, no components

                // Composite glyph — walk component records
                int pos = gOff + 10;
                while (pos + 4 <= _data.Length)
                {
                    ushort flags = U16(_data, pos);
                    ushort compGid = U16(_data, pos + 2);
                    pos += 4;
                    pos += (flags & 0x0001) != 0 ? 4 : 2; // ARG_1_AND_2_ARE_WORDS
                    if      ((flags & 0x0080) != 0) pos += 8; // WE_HAVE_A_TWO_BY_TWO
                    else if ((flags & 0x0040) != 0) pos += 4; // WE_HAVE_AN_X_AND_Y_SCALE
                    else if ((flags & 0x0008) != 0) pos += 2; // WE_HAVE_A_SCALE
                    if (needed.Add(compGid)) queue.Enqueue(compGid);
                    if ((flags & 0x0020) == 0) break;         // MORE_COMPONENTS
                }
            }

            // New loca (always long format to keep it simple). First it holds each needed glyph's length, then
            // it is turned into running offsets in place; the glyphs are copied to those offsets.
            newLocaData = new byte[(_numGlyphs + 1) * 4];
            int totalGlyf = 0;
            foreach (ushort gid in needed)
            {
                if (gid >= _numGlyphs) continue;
                int srcLen = glyphOffsets[gid + 1] - glyphOffsets[gid];
                if (srcLen <= 0) continue;
                WriteU32(newLocaData, gid * 4, (uint)srcLen);
                totalGlyf += srcLen;
            }
            newGlyfData = new byte[totalGlyf];
            int running = 0;
            for (int gid = 0; gid < _numGlyphs; gid++)
            {
                int len = (int)ReadU32(newLocaData, gid * 4);
                WriteU32(newLocaData, gid * 4, (uint)running);
                if (len > 0)
                    Buffer.BlockCopy(_data, glyfEntry.offset + glyphOffsets[gid], newGlyfData, running, len);
                running += len;
            }
            WriteU32(newLocaData, _numGlyphs * 4, (uint)running);

            // Patch head.indexToLocFormat = 1 (long)
            newHead = new byte[headEntry.length];
            Buffer.BlockCopy(_data, headEntry.offset, newHead, 0, headEntry.length);
            newHead[50] = 0; newHead[51] = 1;

        }

        // ── binary write helpers ─────────────────────────────────────────────

        private static void WriteU16(byte[] b, int o, ushort v)
            { b[o] = (byte)(v >> 8); b[o + 1] = (byte)v; }

        private static void WriteU32(byte[] b, int o, uint v)
            { b[o] = (byte)(v >> 24); b[o+1] = (byte)(v >> 16); b[o+2] = (byte)(v >> 8); b[o+3] = (byte)v; }

        private static uint ReadU32(byte[] b, int o) =>
            ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];

        private static uint TableChecksum(byte[] data, int offset, int length)
        {
            uint sum = 0;
            int end = offset + length;
            int i = offset;
            for (; i + 3 < end; i += 4)
                sum += ((uint)data[i] << 24) | ((uint)data[i+1] << 16) | ((uint)data[i+2] << 8) | data[i+3];
            if (i < end)
            {
                uint tail = 0;
                for (int j = i; j < end; j++)
                    tail |= (uint)data[j] << ((3 - (j - i)) * 8);
                sum += tail;
            }
            return sum;
        }
    }
}
