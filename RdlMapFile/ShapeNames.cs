// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Linq;
using System.Xml;

namespace Majorsilence.Reporting.RdlMapFile
{
    /// <summary>What a shape is called in the list of shapes, the properties' header and the status bar.</summary>
    internal static class ShapeNames
    {
        /// <summary>
        /// A shape's name, and what stands beside it. A polygon is called by the longest of its keys
        /// ("WA,Washington" is Washington, WA beside it) and a text by what it says; one without either
        /// is called by its kind and <paramref name="number"/>, as a line is.
        /// </summary>
        internal static (string Name, string Detail) Of(DesignXmlDraw map, XmlNode shape, int number)
        {
            switch (shape.Name)
            {
                case "Polygon":
                    string[] keys = map.GetKeysInPolygon(shape).Select(k => k.Trim()).Where(k => k.Length > 0).ToArray();
                    if (keys.Length == 0)
                        return (MapStrings.Format("Shapes.UnnamedPolygon", number), "");
                    string name = keys.OrderByDescending(k => k.Length).First();
                    return (name, string.Join(", ", keys.Where(k => k != name)));
                case "Text":
                    string text = string.Join(" ", map.GetElementValue(shape, "Value", "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
                    return (text.Length > 0 ? text : MapStrings.Format("Shapes.UnnamedText", number), "");
                default:
                    return (MapStrings.Format("Shapes.UnnamedLine", number), "");
            }
        }

        /// <summary>
        /// A shape's kind and its name, for where both are said: "Polygon" and "North". The name of one
        /// that has none already says its kind ("Line 3"), and is all there is.
        /// </summary>
        internal static (string Title, string Name) Titled(DesignXmlDraw map, XmlNode shape, int number)
        {
            string name = Of(map, shape, number).Name;
            string unnamed = shape.Name == "Polygon" ? "Shapes.UnnamedPolygon" : shape.Name == "Text" ? "Shapes.UnnamedText" : "Shapes.UnnamedLine";
            if (name == MapStrings.Format(unnamed, number))
                return (name, "");
            return (MapStrings.Get(shape.Name == "Polygon" ? "Command.Tool.Polygon" : "Command.Tool.Text"), name);
        }
    }
}
