// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Forms.Headless;

namespace Majorsilence.Reporting.RdlViewer.Tests
{
    /// <summary>
    /// A shown window with a viewer and its toolbar, as a host application has them. Its user interface
    /// runs on the test's thread, whenever the test pumps.
    /// </summary>
    internal sealed class ViewerHost : IDisposable
    {
        private const int Width = 1000, Height = 700;
        private readonly IDisposable _context;

        internal ViewerHost(bool toolbar = true)
        {
            HeadlessRenderer.Use();
            _context = HeadlessRenderer.UseSynchronizationContext();
            Form = new Form { Width = Width, Height = Height };
            Viewer = new RdlViewer { Dock = DockStyle.Fill };
            Form.Controls.Add(Viewer);
            if (toolbar)
            {
                Toolbar = new ViewerToolstrip(Viewer) { Dock = DockStyle.Top };
                Form.Controls.Add(Toolbar);
            }
            Form.Show();
            Paint();
        }

        internal Form Form { get; }

        internal RdlViewer Viewer { get; }

        internal ViewerToolstrip Toolbar { get; }

        internal byte[] Paint() => HeadlessRenderer.CapturePng(Form, Width, Height);

        /// <summary>Paints and runs posted work until something holds.</summary>
        internal void Until(Func<bool> condition) =>
            HeadlessRenderer.PumpUntil(() =>
            {
                if (condition())
                    return true;
                Paint();
                return condition();
            }, TimeSpan.FromSeconds(20));

        internal void Run(Task task)
        {
            Until(() => task.IsCompleted);
            task.GetAwaiter().GetResult();
        }

        /// <summary>Opens a report and waits for what comes of it.</summary>
        internal void Open(string rdl)
        {
            Run(Viewer.SetSourceRdl(rdl));
            Paint();
        }

        internal T Control<T>(string name) where T : Control => (T)Find(Viewer, name);

        private static Control Find(Control parent, string name)
        {
            foreach (Control child in parent.Controls)
            {
                if (child.Name == name)
                    return child;
                Control below = Find(child, name);
                if (below != null)
                    return below;
            }
            return null;
        }

        internal ToolStripItem Item(string name) => Toolbar.Items.OfType<ToolStripItem>().Single(i => i.Name == name);

        /// <summary>Clicks the middle of a control, or a place in it, with the mouse.</summary>
        internal void Click(Control control, System.Drawing.Point? at = null)
        {
            System.Drawing.Point place = Form.PointToClient(control.PointToScreen(at ?? new System.Drawing.Point(control.Width / 2, control.Height / 2)));
            HeadlessRenderer.Click(Form, place.X, place.Y);
        }

        public void Dispose()
        {
            Form.Close();
            Form.Dispose();
            _context.Dispose();
        }
    }
}
