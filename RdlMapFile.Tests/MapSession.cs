// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System.Reflection;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;
using NUnit.Framework;
using Point = System.Drawing.Point;

namespace Majorsilence.Reporting.RdlMapFile.Tests
{
    // A map designer window on the headless backend, driven as a user drives it: with the pointer and
    // the keys on its canvas, and with its commands.
    internal sealed class MapSession : IDisposable
    {
        public MapSession(string file = null)
        {
            Window = new MapFile(file) { WindowState = FormWindowState.Normal };
            Window.Show();
            Paint();
            Canvas.Focus();
        }

        public MapFile Window { get; }

        public DesignXmlDraw Canvas => (DesignXmlDraw)typeof(MapFile).GetField("map", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(Window);

        // Wide enough that the points the tests use are on the canvas, between its panels.
        public byte[] Paint(int width = 1500, int height = 800) => HeadlessRenderer.CapturePng(Window, width, height);

        // Where a point of the canvas is in the window.
        private Point At(int x, int y) => Window.PointToClient(Canvas.PointToScreen(new Point(x, y)));

        public void Click(int x, int y, MouseButtons button = MouseButtons.Left)
        {
            Point p = At(x, y);
            HeadlessRenderer.MouseDown(Window, p.X, p.Y, button);
            HeadlessRenderer.MouseUp(Window, p.X, p.Y, button);
        }

        public void Drag(int fromX, int fromY, int toX, int toY)
        {
            Point from = At(fromX, fromY), to = At(toX, toY);
            HeadlessRenderer.MouseDown(Window, from.X, from.Y);
            HeadlessRenderer.MouseMove(Window, (from.X + to.X) / 2, (from.Y + to.Y) / 2, MouseButtons.Left);
            HeadlessRenderer.MouseMove(Window, to.X, to.Y, MouseButtons.Left);
            HeadlessRenderer.MouseUp(Window, to.X, to.Y);
        }

        public void Press(Keys keys)
        {
            HeadlessRenderer.KeyDown(Window, keys);
            HeadlessRenderer.KeyUp(Window, keys);
        }

        // Runs a command as its ribbon item and its menu entry do.
        public void Do(string command) => Window.Chrome.Commands[command].Execute();

        public void SaveAs(string file)
        {
            HeadlessRenderer.SaveFileResponse = _ => file;
            try
            {
                Do("File.SaveAs");
                HeadlessRenderer.PumpUntil(() => File.Exists(file) && !Canvas.Modified);
            }
            finally
            {
                HeadlessRenderer.SaveFileResponse = null;
            }
        }

        public void Dispose()
        {
            Canvas.Modified = false;        // or closing asks
            Window.Close();
            Window.Dispose();
        }
    }
}
