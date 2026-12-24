// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlDesign.Tests
{
    // RdlUserControl is the designer host applications put on their own forms: what they compile
    // against must not change when its chrome does.
    [TestFixture]
    public class EmbeddedDesignerApiTests
    {
        /// <summary>
        /// The public and protected members RdlUserControl declares, as a signature each: the kind,
        /// the accessibility, the type and the name, and for a method its parameters.
        /// </summary>
        internal static string[] Surface() => Surface(typeof(RdlUserControl));

        /// <summary>The same for another type.</summary>
        internal static string[] Surface(Type type)
        {
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            var signatures = new List<string>();

            foreach (MemberInfo member in type.GetMembers(all))
            {
                switch (member)
                {
                    case ConstructorInfo ctor when Visible(ctor):
                        signatures.Add($"ctor {Access(ctor)} ({Parameters(ctor)})");
                        break;
                    case MethodInfo method when Visible(method) && !method.IsSpecialName:
                        signatures.Add($"method {Access(method)}{(method.IsStatic ? " static" : "")} {Name(method.ReturnType)} {method.Name}({Parameters(method)})");
                        break;
                    case PropertyInfo property:
                        MethodInfo get = property.GetMethod, set = property.SetMethod;
                        string accessors = (get != null && Visible(get) ? " get:" + Access(get) : "") + (set != null && Visible(set) ? " set:" + Access(set) : "");
                        if (accessors.Length > 0)
                            signatures.Add($"property {Name(property.PropertyType)} {property.Name}{accessors}");
                        break;
                    case EventInfo evt when Visible(evt.AddMethod):
                        signatures.Add($"event {Access(evt.AddMethod)} {Name(evt.EventHandlerType)} {evt.Name}");
                        break;
                    case FieldInfo field when (field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly):
                        signatures.Add($"field {(field.IsPublic ? "public" : "protected")} {Name(field.FieldType)} {field.Name}");
                        break;
                    case Type nested when nested.IsNestedPublic || nested.IsNestedFamily || nested.IsNestedFamORAssem:
                        signatures.Add($"type {(nested.IsNestedPublic ? "public" : "protected")} {nested.Name}");
                        break;
                }
            }

            signatures.Sort(StringComparer.Ordinal);
            return signatures.ToArray();
        }

        private static bool Visible(MethodBase method) => method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly;

        private static string Access(MethodBase method) => method.IsPublic ? "public" : "protected";

        private static string Parameters(MethodBase method) =>
            string.Join(", ", method.GetParameters().Select(p => (p.IsOut ? "out " : p.ParameterType.IsByRef ? "ref " : "") + Name(p.ParameterType)
                + (p.HasDefaultValue ? " = " + (p.DefaultValue ?? "null") : "")));

        private static string Name(Type type)
        {
            if (type.IsByRef)
                return Name(type.GetElementType());
            if (!type.IsGenericType)
                return type.FullName ?? type.Name;
            string name = type.GetGenericTypeDefinition().FullName;
            name = name.Substring(0, name.IndexOf('`'));
            return name + "<" + string.Join(", ", type.GetGenericArguments().Select(Name)) + ">";
        }

        // Written by hand from Surface() as it stood before the control's chrome was replaced by the
        // ribbon shell (27.0.0-alpha.21). Each line is something a host application may use.
        private static readonly string[] Before =
        {
            "ctor public ()",
            "event public Majorsilence.Reporting.RdlDesign.RdlDesignerSavedFileEventHandler SavedFileEvent",
            "event public Majorsilence.Reporting.RdlDesign.RdlUserControl+RdlChangeHandler RdlChanged",
            "event public System.EventHandler<Majorsilence.Reporting.RdlDesign.DesignerCommandEventArgs> DataSourcesPropertiesRequested",
            "event public System.EventHandler<Majorsilence.Reporting.RdlDesign.DesignerDataSetCommandEventArgs> DataSetPropertiesRequested",
            "method protected System.Void Dispose(System.Boolean)",
            "method protected System.Void OnParentChanged(System.EventArgs)",
            "method protected System.Void OnThemeChanged(System.EventArgs)",
            "method public Majorsilence.Reporting.RdlDesign.DesignerThemeResult UseTheme(System.String, System.String = null)",
            "method public Majorsilence.Reporting.RdlDesign.DesignerThemeResult UseThemeCss(System.String)",
            "method public System.Boolean FileSave()",
            "method public System.Boolean FileSaveAs()",
            "method public System.String GetRdlText()",
            "method public System.String[] GetDataSetNames()",
            "method public System.Threading.Tasks.Task SaveAsAsync(System.String, Majorsilence.Reporting.Rdl.OutputPresentationType)",
            "method public System.Threading.Tasks.Task<System.Boolean> ExportAsync(Majorsilence.Reporting.Rdl.OutputPresentationType)",
            "method public System.Threading.Tasks.Task<System.Boolean> PrintWithDialog()",
            "method public System.Void ApplyStyleToSelected(System.String, System.String)",
            "method public System.Void OpenFile(System.String)",
            "method public System.Void OpenFile(System.Uri)",
            "method public System.Void ShowDataSetDialog(System.String = null)",
            "method public System.Void ShowDataSourcesDialog()",
            "method public System.Void ShowEditLines(System.Boolean)",
            "property Majorsilence.Reporting.RdlDesign.DialogDatabase+ConnectionType NewReportConnectionType get:public set:public",
            "property Majorsilence.Reporting.RdlDesign.IDesignerIconProvider IconProvider get:public set:public",
            "property Majorsilence.Reporting.RdlViewer.RdlViewer Viewer get:public",
            "property Majorsilence.Reporting.RdlViewer.ZoomEnum ZoomMode get:public set:public",
            "property System.Boolean Modified get:public set:public",
            "property System.Boolean NewReportHideConnectionTab get:public set:public",
            "property System.Boolean SelectionTool get:public set:public",
            "property System.Collections.Generic.List<Majorsilence.Reporting.RdlDesign.DefaultReportParameter> NewReportParameters get:public",
            "property System.Int32 PageCount get:public",
            "property System.Int32 PageCurrent get:public",
            "property System.Single PageHeight get:public",
            "property System.Single PageWidth get:public",
            "property System.Single Zoom get:public set:public",
            "property System.String CurrentInsert get:public set:public",
            "property System.String NewReportConnectionString get:public set:public",
            "property System.String SourceRdl get:public set:public",
            "property System.Uri SourceFile get:public set:public",
            "type public RdlChangeHandler",
        };

        // What the ribbon shell added; nothing else may be added without a decision to. The two
        // switches are for hosts; the overrides route the shell's keys and redraw its icons.
        private static readonly string[] Added =
        {
            "property System.Func<System.String, System.Threading.Tasks.Task<System.Boolean>> SaveReportHandler get:public set:public",
            "property System.Boolean ShowFileButton get:public set:public",
            "property System.Boolean ShowThemeSwitch get:public set:public",
            "method protected System.Boolean ProcessCmdKey(ref Majorsilence.Forms.Message, Majorsilence.Forms.Keys)",
            "method protected System.Void OnDpiChangedAfterParent(System.EventArgs)",
            "method protected System.Void OnLoad(System.EventArgs)",
            // the ones to use in a browser, where nothing may block
            "method public System.Threading.Tasks.Task OpenFileAsync(System.Uri)",
            "method public System.Threading.Tasks.Task<System.Boolean> FileSaveAsync()",
            "method public System.Threading.Tasks.Task<System.Boolean> FileSaveAsAsync()",
            "method public System.Threading.Tasks.Task ShowDataSetDialogAsync(System.String = null)",
            "method public System.Threading.Tasks.Task ShowDataSourcesDialogAsync()",
        };

        [Test]
        public void ThePublicAndProtectedMembers_AreThoseItHadBefore_PlusTheRibbonShellsSwitches()
        {
            string[] now = Surface();

            Assert.That(Before.Where(s => !now.Contains(s)), Is.Empty, "members that went or changed");
            Assert.That(now.Where(s => !Before.Contains(s) && !Added.Contains(s)), Is.Empty, "members that were added");
            Assert.That(Added.Where(s => !now.Contains(s)), Is.Empty, "the ribbon shell's switches");
        }
    }
}
