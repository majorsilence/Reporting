// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;
using Majorsilence.Forms.Skia;
using SkiaSharp;
using Bitmap = Majorsilence.Forms.Drawing.Bitmap;
using Color = System.Drawing.Color;

namespace Majorsilence.Reporting.RdlViewer.Icons
{
    /// <summary>
    /// The Lucide icons (https://github.com/lucide-icons/lucide, ISC licence; see
    /// <c>Icons/Lucide/LICENSE</c> and THIRD_PARTY_NOTICES.md) embedded in one assembly, rendered from
    /// their SVG source. The viewer embeds the ones it and the reader show (<see cref="ViewerIcons"/>);
    /// the designer embeds the rest of its own and falls back to these, so no icon is shipped twice.
    /// </summary>
    /// <remarks>
    /// Neither the toolkit nor the engine reads SVG, and a general SVG library would be a new
    /// dependency for a few dozen line drawings. Lucide icons are a small, fixed subset of SVG -- a
    /// 24-unit view box, a 2-unit round stroke in the current colour, no fill, and only
    /// <c>path</c>, <c>circle</c>, <c>rect</c>, <c>line</c>, <c>polyline</c>, <c>polygon</c> and
    /// <c>ellipse</c> -- so that subset is all this reads. Everything else is refused rather than
    /// drawn wrongly.
    /// </remarks>
    internal sealed class LucideIconSet
    {
        private const string SvgExtension = ".svg";

        private readonly Assembly _assembly;
        private readonly LucideIconSet _fallback;

        // The parsed drawings, by Lucide name; null for one that could not be read, so it is not read again.
        private readonly ConcurrentDictionary<string, LucideDrawing> _drawings = new ConcurrentDictionary<string, LucideDrawing>(StringComparer.Ordinal);

        // The bitmaps made from them. An item keeps the bitmap it is given, so the same request must
        // give the same instance: (name, logical size, scale, colour).
        private readonly ConcurrentDictionary<(string Name, int Size, float Scale, int Argb), Bitmap> _bitmaps =
            new ConcurrentDictionary<(string, int, float, int), Bitmap>();

        /// <param name="assembly">The assembly the icons are embedded in.</param>
        /// <param name="resourcePrefix">See <see cref="ResourcePrefix"/>.</param>
        /// <param name="fallback">Where an icon this set does not have is looked for; null for nowhere.</param>
        internal LucideIconSet(Assembly assembly, string resourcePrefix, LucideIconSet fallback = null)
        {
            _assembly = assembly ?? throw new ArgumentNullException(nameof(assembly));
            ResourcePrefix = resourcePrefix ?? throw new ArgumentNullException(nameof(resourcePrefix));
            _fallback = fallback;
        }

        /// <summary>Where the embedded icons are, in the assembly's manifest resources: this, then the Lucide name, then ".svg".</summary>
        internal string ResourcePrefix { get; }

        /// <summary>The Lucide names of the icons embedded in the set's own assembly.</summary>
        internal IEnumerable<string> EmbeddedNames()
        {
            foreach (string resource in _assembly.GetManifestResourceNames())
            {
                if (resource.StartsWith(ResourcePrefix, StringComparison.Ordinal) && resource.EndsWith(SvgExtension, StringComparison.Ordinal))
                    yield return resource.Substring(ResourcePrefix.Length, resource.Length - ResourcePrefix.Length - SvgExtension.Length);
            }
        }

        // Whether the set's own assembly has the icon.
        private bool Embeds(string name) => _assembly.GetManifestResourceInfo(ResourcePrefix + name + SvgExtension) != null;

        /// <summary>True when the named Lucide icon is in this set or the one it falls back to.</summary>
        internal bool Exists(string name) => name != null && (Embeds(name) || (_fallback != null && _fallback.Exists(name)));

        /// <summary>
        /// The named icon, <paramref name="logicalSize"/> logical pixels square at a display scale
        /// of <paramref name="scale"/> (so a bitmap of <c>logicalSize × scale</c> pixels), drawn in
        /// <paramref name="color"/>. Null when the icon is not embedded or cannot be read: a
        /// missing picture is better than an exception in the middle of building the window.
        /// </summary>
        /// <remarks>Asked again with the same arguments, it gives the same instance.</remarks>
        internal Bitmap Render(string name, int logicalSize, float scale, Color color)
        {
            if (string.IsNullOrEmpty(name) || logicalSize <= 0)
                return null;
            if (_fallback != null && !Embeds(name))
                return _fallback.Render(name, logicalSize, scale, color);
            if (!(scale > 0) || float.IsInfinity(scale))
                scale = 1;

            var key = (name, logicalSize, scale, color.ToArgb());
            if (_bitmaps.TryGetValue(key, out Bitmap cached))
                return cached;

            LucideDrawing drawing = _drawings.GetOrAdd(name, Load);
            if (drawing == null)
                return null;

            Bitmap bitmap = ToBitmap(drawing, PixelSize(logicalSize, scale), color);
            return bitmap == null ? null : _bitmaps.GetOrAdd(key, bitmap);
        }

        /// <summary>
        /// An icon from SVG text in the Lucide subset, <paramref name="pixels"/> square, in
        /// <paramref name="color"/>; null when the text cannot be read. Not cached: for tests, and
        /// for checking an icon before it is embedded.
        /// </summary>
        internal static Bitmap RenderSvg(string svg, int pixels, Color color)
        {
            LucideDrawing drawing = TryParse(svg, "inline SVG");
            return drawing == null ? null : ToBitmap(drawing, pixels, color);
        }

        // A bitmap's side for a logical size at a scale: rounded, never less than a pixel.
        private static int PixelSize(int logicalSize, float scale) => Math.Max(1, (int)Math.Round(logicalSize * scale));

        private LucideDrawing Load(string name)
        {
            using Stream stream = _assembly.GetManifestResourceStream(ResourcePrefix + name + SvgExtension);
            if (stream == null)
            {
                Trace.TraceWarning("Lucide icon '{0}' is not embedded in {1}.", name, _assembly.GetName().Name);
                return null;
            }
            using var reader = new StreamReader(stream);
            return TryParse(reader.ReadToEnd(), name);
        }

        private static LucideDrawing TryParse(string svg, string what)
        {
            try
            {
                return LucideDrawing.Parse(svg);
            }
            catch (Exception ex) when (ex is XmlException || ex is FormatException)
            {
                Trace.TraceWarning("Lucide icon '{0}' could not be read: {1}", what, ex.Message);
                return null;
            }
        }

        private static Bitmap ToBitmap(LucideDrawing drawing, int pixels, Color color)
        {
            if (pixels <= 0)
                return null;
            using SKBitmap rendered = drawing.Render(pixels, color.ToSKColor());
            return rendered == null ? null : rendered.ToBitmap();
        }
    }

    /// <summary>
    /// One Lucide icon read into Skia paths: each element's outline and how it is painted.
    /// </summary>
    internal sealed class LucideDrawing : IDisposable
    {
        // How an element is painted: its outline, whether and in what it is filled and stroked. A
        // null colour is the current colour (what the icon is drawn in).
        private sealed class Shape
        {
            public SKPath Path;
            public bool Fill;
            public SKColor? FillColor;
            public bool Stroke;
            public SKColor? StrokeColor;
            public float StrokeWidth;
            public SKStrokeCap Cap;
            public SKStrokeJoin Join;
        }

        private readonly List<Shape> _shapes = new List<Shape>();
        private SKRect _viewBox;

        private LucideDrawing()
        {
        }

        /// <summary>
        /// Reads an icon from SVG text in the Lucide subset.
        /// </summary>
        /// <exception cref="XmlException">The text is not XML.</exception>
        /// <exception cref="FormatException">It is XML but not an icon this can draw: not an <c>svg</c>
        /// element, an element or attribute value this does not understand, or nothing to draw.</exception>
        internal static LucideDrawing Parse(string svg)
        {
            var document = new XmlDocument { XmlResolver = null };
            using (var reader = XmlReader.Create(new StringReader(svg ?? ""), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                document.Load(reader);

            XmlElement root = document.DocumentElement;
            if (root == null || root.LocalName != "svg")
                throw new FormatException("the root element is not <svg>");

            var drawing = new LucideDrawing { _viewBox = ViewBox(root) };
            // What the root says is every element's default: Lucide sets the stroke there.
            var defaults = new Shape
            {
                Fill = true,                // SVG's own default; Lucide's root says fill="none"
                Stroke = false,
                StrokeWidth = 1,
                Cap = SKStrokeCap.Butt,
                Join = SKStrokeJoin.Miter,
            };
            ApplyPaint(root, defaults);

            try
            {
                foreach (XmlNode node in root.ChildNodes)
                {
                    if (node is not XmlElement element)
                        continue;
                    if (element.LocalName == "title" || element.LocalName == "desc")
                        continue;   // text for people, nothing to draw

                    SKPath path = Outline(element);
                    var shape = new Shape
                    {
                        Path = path,
                        Fill = defaults.Fill,
                        FillColor = defaults.FillColor,
                        Stroke = defaults.Stroke,
                        StrokeColor = defaults.StrokeColor,
                        StrokeWidth = defaults.StrokeWidth,
                        Cap = defaults.Cap,
                        Join = defaults.Join,
                    };
                    drawing._shapes.Add(shape);     // added before the paint is read, so it is disposed if that throws
                    ApplyPaint(element, shape);
                }
            }
            catch
            {
                drawing.Dispose();
                throw;
            }

            if (drawing._shapes.Count == 0)
            {
                drawing.Dispose();
                throw new FormatException("the icon has nothing to draw");
            }
            return drawing;
        }

        /// <summary>The icon drawn <paramref name="pixels"/> square in <paramref name="color"/>, on a clear background.</summary>
        internal SKBitmap Render(int pixels, SKColor color)
        {
            var bitmap = new SKBitmap(new SKImageInfo(pixels, pixels, SKColorType.Rgba8888, SKAlphaType.Premul));
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.Transparent);
            canvas.Scale(pixels / _viewBox.Width, pixels / _viewBox.Height);
            canvas.Translate(-_viewBox.Left, -_viewBox.Top);

            using var paint = new SKPaint { IsAntialias = true };
            foreach (Shape shape in _shapes)
            {
                if (shape.Fill)
                {
                    paint.Style = SKPaintStyle.Fill;
                    paint.Color = shape.FillColor ?? color;
                    canvas.DrawPath(shape.Path, paint);
                }
                if (shape.Stroke && shape.StrokeWidth > 0)
                {
                    paint.Style = SKPaintStyle.Stroke;
                    paint.Color = shape.StrokeColor ?? color;
                    paint.StrokeWidth = shape.StrokeWidth;
                    paint.StrokeCap = shape.Cap;
                    paint.StrokeJoin = shape.Join;
                    canvas.DrawPath(shape.Path, paint);
                }
            }
            canvas.Flush();
            return bitmap;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            foreach (Shape shape in _shapes)
                shape.Path?.Dispose();
            _shapes.Clear();
        }

        private static SKRect ViewBox(XmlElement root)
        {
            string viewBox = root.GetAttribute("viewBox");
            if (viewBox.Length == 0)
            {
                // without one, the width and height are the drawing's units
                float width = Number(root, "width", 24), height = Number(root, "height", 24);
                return Positive(SKRect.Create(0, 0, width, height));
            }

            float[] values = Numbers(viewBox);
            if (values.Length != 4)
                throw new FormatException("viewBox is not four numbers");
            return Positive(SKRect.Create(values[0], values[1], values[2], values[3]));
        }

        private static SKRect Positive(SKRect box)
        {
            if (!(box.Width > 0) || !(box.Height > 0))
                throw new FormatException("the view box is empty");
            return box;
        }

        // The outline of one element, in the view box's units.
        private static SKPath Outline(XmlElement element)
        {
            switch (element.LocalName)
            {
                case "path":
                    SKPath parsed = SKPath.ParseSvgPathData(element.GetAttribute("d"));
                    if (parsed == null)
                        throw new FormatException("a path's data could not be read");
                    return parsed;

                case "circle":
                {
                    float r = Number(element, "r");
                    var path = new SKPath();
                    if (r > 0)
                        path.AddCircle(Number(element, "cx"), Number(element, "cy"), r);
                    return path;
                }

                case "ellipse":
                {
                    float rx = Number(element, "rx"), ry = Number(element, "ry");
                    float cx = Number(element, "cx"), cy = Number(element, "cy");
                    var path = new SKPath();
                    if (rx > 0 && ry > 0)
                        path.AddOval(new SKRect(cx - rx, cy - ry, cx + rx, cy + ry));
                    return path;
                }

                case "rect":
                {
                    float x = Number(element, "x"), y = Number(element, "y");
                    float width = Number(element, "width"), height = Number(element, "height");
                    // SVG: a corner radius given on one axis only is used for both; neither is more
                    // than half the side.
                    float? rx = OptionalNumber(element, "rx"), ry = OptionalNumber(element, "ry");
                    float cornerX = Math.Min(rx ?? ry ?? 0, width / 2), cornerY = Math.Min(ry ?? rx ?? 0, height / 2);
                    var path = new SKPath();
                    if (width > 0 && height > 0)
                    {
                        var bounds = SKRect.Create(x, y, width, height);
                        if (cornerX > 0 && cornerY > 0)
                            path.AddRoundRect(bounds, cornerX, cornerY);
                        else
                            path.AddRect(bounds);
                    }
                    return path;
                }

                case "line":
                {
                    var path = new SKPath();
                    path.MoveTo(Number(element, "x1"), Number(element, "y1"));
                    path.LineTo(Number(element, "x2"), Number(element, "y2"));
                    return path;
                }

                case "polyline":
                case "polygon":
                {
                    float[] values = Numbers(element.GetAttribute("points"));
                    if (values.Length < 4 || values.Length % 2 != 0)
                        throw new FormatException("a " + element.LocalName + "'s points are not pairs of numbers");
                    var path = new SKPath();
                    path.MoveTo(values[0], values[1]);
                    for (int i = 2; i < values.Length; i += 2)
                        path.LineTo(values[i], values[i + 1]);
                    if (element.LocalName == "polygon")
                        path.Close();
                    return path;
                }

                default:
                    throw new FormatException("<" + element.LocalName + "> is not drawn by this reader");
            }
        }

        // The presentation attributes an element sets on itself; what it leaves out stays as given.
        private static void ApplyPaint(XmlElement element, Shape shape)
        {
            if (element.HasAttribute("fill"))
                shape.Fill = Paint(element.GetAttribute("fill"), out shape.FillColor);
            if (element.HasAttribute("stroke"))
                shape.Stroke = Paint(element.GetAttribute("stroke"), out shape.StrokeColor);
            if (element.HasAttribute("stroke-width"))
                shape.StrokeWidth = Number(element, "stroke-width");
            if (element.HasAttribute("stroke-linecap"))
            {
                shape.Cap = element.GetAttribute("stroke-linecap") switch
                {
                    "round" => SKStrokeCap.Round,
                    "square" => SKStrokeCap.Square,
                    "butt" => SKStrokeCap.Butt,
                    string other => throw new FormatException("stroke-linecap '" + other + "' is not understood"),
                };
            }
            if (element.HasAttribute("stroke-linejoin"))
            {
                shape.Join = element.GetAttribute("stroke-linejoin") switch
                {
                    "round" => SKStrokeJoin.Round,
                    "bevel" => SKStrokeJoin.Bevel,
                    "miter" => SKStrokeJoin.Miter,
                    string other => throw new FormatException("stroke-linejoin '" + other + "' is not understood"),
                };
            }
        }

        // A fill or stroke value: false for "none"; true with no colour for the current colour; true
        // with the colour for one given outright.
        private static bool Paint(string value, out SKColor? color)
        {
            color = null;
            value = value.Trim();
            if (value == "none")
                return false;
            if (value == "currentColor")
                return true;
            if (SKColor.TryParse(value, out SKColor parsed))
            {
                color = parsed;
                return true;
            }
            throw new FormatException("the paint '" + value + "' is not understood");
        }

        private static float Number(XmlElement element, string attribute, float absent = 0) =>
            OptionalNumber(element, attribute) ?? absent;

        private static float? OptionalNumber(XmlElement element, string attribute)
        {
            if (!element.HasAttribute(attribute))
                return null;
            string text = element.GetAttribute(attribute).Trim();
            if (text.EndsWith("px", StringComparison.Ordinal))
                text = text.Substring(0, text.Length - 2);
            if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) && float.IsFinite(value))
                return value;
            throw new FormatException(attribute + " '" + text + "' is not a number");
        }

        // A list of numbers separated by spaces and/or commas, as viewBox and points are written.
        private static float[] Numbers(string text)
        {
            return text.Split(new[] { ' ', ',', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(part => float.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) && float.IsFinite(value)
                    ? value
                    : throw new FormatException("'" + part + "' is not a number"))
                .ToArray();
        }
    }
}
