// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Majorsilence.Forms;
using Majorsilence.Reporting.RdlDesign.Commands;
using Majorsilence.Reporting.RdlViewer.Shell;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlDesign.Tests
{
    /// <summary>
    /// The parts of a designer a test can reach commands from: the ribbon's tabs, the File menu, the
    /// document row, the status bar and (in the window) the menu of the report tabs. The designer is
    /// the window (<see cref="RdlDesigner"/>) or the embeddable control (<see cref="RdlUserControl"/>):
    /// both have their chrome built by the ribbon shell, <see cref="DesignerChrome"/>.
    /// </summary>
    internal static class DesignerShell
    {
        /// <summary>The names of the ribbon's tabs, in the order they are shown.</summary>
        public static readonly string[] Tabs = { "Home", "Insert", "Layout", "Data", "View" };

        private const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

        /// <summary>The ribbon shell of a designer.</summary>
        public static DesignerChrome Chrome(object designer)
        {
            FieldInfo field = designer.GetType().GetField("_chrome", Instance);
            Assert.That(field, Is.Not.Null, $"{designer.GetType().Name} has no ribbon shell");
            return (DesignerChrome)field.GetValue(designer);
        }

        /// <summary>A field of the designer, or of its ribbon shell when the designer has none of the name.</summary>
        public static T Field<T>(object designer, string name) where T : class
        {
            T value = TryField<T>(designer, name, out bool found);
            Assert.That(found, Is.True, $"neither {designer.GetType().Name} nor its ribbon shell has a field '{name}'");
            return value;
        }

        /// <summary>As <see cref="Field{T}"/>, null when there is no such field.</summary>
        public static T TryField<T>(object designer, string name) where T : class => TryField<T>(designer, name, out _);

        private static T TryField<T>(object designer, string name, out bool found)
        {
            foreach (object owner in new[] { designer, Chrome(designer) })
            {
                FieldInfo field = owner.GetType().GetField(name, Instance);
                if (field != null)
                {
                    found = true;
                    return (T)field.GetValue(owner);
                }
            }
            found = false;
            return default;
        }

        /// <summary>Calls a method of the designer, or of its ribbon shell when the designer has none of the name.</summary>
        public static object Invoke(object designer, string method, params object[] args)
        {
            foreach (object owner in new[] { designer, Chrome(designer) })
            {
                MethodInfo info = owner.GetType().GetMethod(method, Instance);
                if (info != null)
                    return info.Invoke(owner, args);
            }
            Assert.Fail($"neither {designer.GetType().Name} nor its ribbon shell has a method '{method}'");
            return null;
        }

        /// <summary>The command a ribbon item, menu entry or button of a designer runs; null for none.</summary>
        public static ShellCommand CommandFor(object designer, object target) => Chrome(designer).CommandFor(target);

        public static Ribbon Ribbon(object designer) => Field<Ribbon>(designer, "ribbon");

        public static RibbonTabPage Tab(object designer, string name)
        {
            RibbonTabPage page = Ribbon(designer).TabPages.FirstOrDefault(p => p.Text == name);
            Assert.That(page, Is.Not.Null, $"the ribbon has no '{name}' tab");
            return page;
        }

        /// <summary>
        /// What is on a tab of the ribbon (on all of them, without a name): its large items and the
        /// small ones in its stacks. Drop-down buttons are among them; their entries are not.
        /// </summary>
        public static IEnumerable<ToolStripItem> TabItems(object designer, string tab = null)
        {
            IEnumerable<RibbonTabPage> pages = tab == null ? Ribbon(designer).TabPages : new[] { Tab(designer, tab) };
            foreach (RibbonTabPage page in pages)
            {
                foreach (RibbonItemGroup group in page.Groups)
                {
                    foreach (ToolStripItem item in GroupItems(group))
                        yield return item;
                }
            }
        }

        public static IEnumerable<ToolStripItem> GroupItems(RibbonItemGroup group)
        {
            foreach (MenuItem item in group.Items)
            {
                if (item is RibbonItemStack stack)
                {
                    foreach (ToolStripItem small in stack.Rows.SelectMany(row => row.Items).OfType<ToolStripItem>())
                        yield return small;
                }
                else if (item is ToolStripItem large)
                    yield return large;
            }
        }

        /// <summary>The entries of a drop-down and of the submenus in it; the submenus themselves are left out.</summary>
        public static IEnumerable<ToolStripMenuItem> Entries(ToolStripDropDownItem menu)
        {
            foreach (ToolStripMenuItem entry in menu.DropDownItems.OfType<ToolStripMenuItem>())
            {
                if (entry.DropDownItems.Count == 0)
                    yield return entry;
                else
                {
                    foreach (ToolStripMenuItem inner in Entries(entry))
                        yield return inner;
                }
            }
        }

        public static IEnumerable<ToolStripMenuItem> FileMenu(object designer) =>
            Entries(Ribbon(designer).ApplicationButton);

        public static IEnumerable<Button> DocumentRow(object designer) =>
            Field<Panel>(designer, "documentRow").Controls.OfType<Button>();

        public static IEnumerable<ToolStripItem> StatusBar(object designer) =>
            Field<StatusStrip>(designer, "statusStrip1").Items.Cast<ToolStripItem>();

        // The window's menu of a report's tab; the control, with no tabs, has none.
        public static IEnumerable<ToolStripMenuItem> TabMenu(object designer) =>
            TryField<ContextMenuStrip>(designer, "ContextMenuTB")?.Items.OfType<ToolStripMenuItem>() ?? Enumerable.Empty<ToolStripMenuItem>();

        /// <summary>
        /// Everything in the designer that does something when it is clicked: the buttons of the
        /// ribbon's tabs and the entries of their drop-downs, the File menu's entries, the document
        /// row's buttons, the status bar's units and the report tabs' menu.
        /// </summary>
        /// <remarks>
        /// Left out: the drop-downs and submenus themselves, which only open; the boxes that set a
        /// value (font, size, colours, zoom); and the two lists filled in from elsewhere, the recent
        /// files and the data sets of the report.
        /// </remarks>
        public static IEnumerable<object> Clickables(object designer)
        {
            ToolStripMenuItem recent = TryField<ToolStripMenuItem>(designer, "recentFilesMenu");
            var lists = new HashSet<object>();
            if (recent != null)
            {
                lists.Add(recent);
                lists.UnionWith(recent.DropDownItems.Cast<object>());
            }
            ToolStripDropDownItem dataSets = TryField<ToolStripDropDownButton>(designer, "dataSetsDropDown");
            ToolStripMenuItem newDataSet = TryField<ToolStripMenuItem>(designer, "dataSetsNewEntry");

            foreach (ToolStripItem item in TabItems(designer))
            {
                if (item is ToolStripControlHost)
                    continue;
                if (dataSets != null && ReferenceEquals(item, dataSets))
                    yield return newDataSet;
                else if (item is ToolStripDropDownItem dropDown)
                {
                    foreach (ToolStripMenuItem entry in Entries(dropDown))
                        yield return entry;
                }
                else
                    yield return item;
            }

            foreach (ToolStripMenuItem entry in FileMenu(designer).Where(e => !lists.Contains(e)))
                yield return entry;

            foreach (Button button in DocumentRow(designer))
                yield return button;

            foreach (ToolStripMenuItem entry in StatusBar(designer).OfType<ToolStripDropDownItem>().SelectMany(Entries))
                yield return entry;

            foreach (ToolStripMenuItem entry in TabMenu(designer))
                yield return entry;
        }

        /// <summary>The ids of the commands the designer offers, wherever.</summary>
        public static HashSet<string> ReachableCommandIds(object designer)
        {
            var ids = new HashSet<string>();
            foreach (object target in Clickables(designer).Concat(StatusBar(designer)))
            {
                ShellCommand command = CommandFor(designer, target);
                if (command != null)
                    ids.Add(command.Id);
            }
            return ids;
        }

        /// <summary>The button of a tab of the ribbon that runs a command.</summary>
        public static ToolStripItem TabItem(object designer, string tab, string commandId)
        {
            ToolStripItem item = TabItems(designer, tab).FirstOrDefault(i => CommandFor(designer, i)?.Id == commandId);
            Assert.That(item, Is.Not.Null, $"the {tab} tab has no button for {commandId}");
            return item;
        }

        /// <summary>The entry of the File menu that runs a command.</summary>
        public static ToolStripMenuItem FileEntry(object designer, string commandId)
        {
            ToolStripMenuItem entry = FileMenu(designer).FirstOrDefault(i => CommandFor(designer, i)?.Id == commandId);
            Assert.That(entry, Is.Not.Null, $"the File menu has no entry for {commandId}");
            return entry;
        }

        /// <summary>The document row's button that runs a command.</summary>
        public static Button RowButton(object designer, string commandId)
        {
            Button button = DocumentRow(designer).FirstOrDefault(b => CommandFor(designer, b)?.Id == commandId);
            Assert.That(button, Is.Not.Null, $"the document row has no button for {commandId}");
            return button;
        }

        /// <summary>
        /// Has a drop-down do what it does as it opens: fill itself in, and enable and check its
        /// entries from their commands. Nothing is shown, so no window is needed.
        /// </summary>
        public static void Opening(ToolStripDropDownItem menu)
        {
            MethodInfo raise = typeof(ToolStripDropDownItem).GetMethod("OnDropDownShow", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(raise, Is.Not.Null, "ToolStripDropDownItem has no OnDropDownShow");
            raise.Invoke(menu, new object[] { EventArgs.Empty });
        }
    }
}
