// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

namespace Majorsilence.Reporting.RdlViewer.Tests
{
    // The viewer and its toolbar are what host applications put on their own forms: what they compile
    // against must not change when the look does.
    [TestFixture]
    public class ViewerApiTests
    {
        /// <summary>
        /// The public and protected members a type declares, as a signature each: the kind,
        /// the accessibility, the type and the name, and for a method its parameters.
        /// </summary>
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

        // Written from Surface() as the types stood in 27.0.0-alpha.21.
        // Each line is something a host application may use.
        private static readonly string[] RdlViewerBefore =
        {
            "ctor public ()",
            "event public Majorsilence.Reporting.RdlViewer.RdlViewer+HyperlinkEventHandler Hyperlink",
            "event public Majorsilence.Reporting.RdlViewer.RdlViewer+PageNavigationEventHandler PageNavigation",
            "event public System.EventHandler<Majorsilence.Reporting.Rdl.SubreportDataRetrievalEventArgs> SubreportDataRetrieval",
            "field public Majorsilence.Reporting.Rdl.NeedPassword GetDataSourceReferencePassword",
            "method protected System.Void Dispose(System.Boolean)",
            "method protected System.Void OnThemeChanged(System.EventArgs)",
            "method public System.Boolean Focus()",
            "method public System.Threading.Tasks.Task EnsureRendered()",
            "method public System.Threading.Tasks.Task FindNext()",
            "method public System.Threading.Tasks.Task Print(Majorsilence.Forms.Printing.PrintDocument)",
            "method public System.Threading.Tasks.Task Rebuild()",
            "method public System.Threading.Tasks.Task SaveAs(System.String, Majorsilence.Reporting.Rdl.OutputPresentationType, Majorsilence.Pdf.Security.PdfSecurity = null, Majorsilence.Pdf.Security.PdfSignatureOptions = null)",
            "method public System.Threading.Tasks.Task ScrollToDocumentMapEntry(Majorsilence.Reporting.Rdl.DocumentMapEntry)",
            "method public System.Threading.Tasks.Task ScrollToPageItem(Majorsilence.Reporting.Rdl.PageItem)",
            "method public System.Threading.Tasks.Task SetReport(Majorsilence.Reporting.Rdl.Report)",
            "method public System.Threading.Tasks.Task SetSourceFile(System.Uri)",
            "method public System.Threading.Tasks.Task SetSourceRdl(System.String)",
            "method public System.Threading.Tasks.Task SortItem(System.String, System.Boolean = False)",
            "method public System.Threading.Tasks.Task ToggleItem(System.String)",
            "method public System.Threading.Tasks.Task<Majorsilence.Forms.Printing.PrintDocument> CreatePrintDocument()",
            "method public System.Threading.Tasks.Task<Majorsilence.Reporting.Rdl.PageItem> Find(System.String)",
            "method public System.Threading.Tasks.Task<Majorsilence.Reporting.Rdl.PageItem> Find(System.String, Majorsilence.Reporting.Rdl.PageItem, Majorsilence.Reporting.RdlViewer.RdlViewerFinds)",
            "method public System.Threading.Tasks.Task<Majorsilence.Reporting.Rdl.Report> Report()",
            "method public System.Threading.Tasks.Task<System.Boolean> PrintWithDialog(Majorsilence.Forms.Form)",
            "method public System.Void Copy()",
            "method public System.Void HideRunButton()",
            "method public System.Void SetReportParameters(System.Collections.Generic.IDictionary<System.String, System.String>)",
            "method public System.Void SetReportParametersAmpersandSeparated(System.String)",
            "method public System.Void SetReportParametersAsJson(System.String)",
            "method public System.Void ShowRunButton()",
            "property Majorsilence.Reporting.Rdl.CrossDelegate+GetContent dSubReportGetContent get:public set:public",
            "property Majorsilence.Reporting.Rdl.PageItem HighlightPageItem get:public set:public",
            "property Majorsilence.Reporting.RdlViewer.ScrollModeEnum ScrollMode get:public set:public",
            "property Majorsilence.Reporting.RdlViewer.ZoomEnum ZoomMode get:public set:public",
            "property System.Boolean CanCopy get:public",
            "property System.Boolean HasDocumentMap get:public",
            "property System.Boolean HighlightAll get:public set:public",
            "property System.Boolean HighlightCaseSensitive get:public set:public",
            "property System.Boolean SelectTool get:public set:public",
            "property System.Boolean ShowDocumentMap get:public set:public",
            "property System.Boolean ShowFindPanel get:public set:public",
            "property System.Boolean ShowParameterPanel get:public set:public",
            "property System.Boolean ShowWaitDialog get:public set:public",
            "property System.Boolean UseTrueMargins get:public set:public",
            "property System.Collections.Generic.IReadOnlyList<Majorsilence.Reporting.Rdl.DocumentMapEntry> DocumentMap get:public",
            "property System.Drawing.Color HighlightAllColor get:public set:public",
            "property System.Drawing.Color HighlightItemColor get:public set:public",
            "property System.Int32 DocumentMapWidth get:public set:public",
            "property System.Int32 PageCount get:public",
            "property System.Int32 PageCurrent get:public set:public",
            "property System.Single PageHeight get:public",
            "property System.Single PageWidth get:public",
            "property System.Single Zoom get:public set:public",
            "property System.String Folder get:public set:public",
            "property System.String HighlightText get:public set:public",
            "property System.String Parameters get:public set:public",
            "property System.String ReportAuthor get:public",
            "property System.String ReportDescription get:public",
            "property System.String ReportName get:public set:public",
            "property System.String SelectText get:public",
            "property System.String SourceRdl get:public",
            "property System.String SourceRdlNoLoad get:public set:public",
            "property System.Uri SourceFile get:public",
            "type public HyperlinkEventHandler",
            "type public PageNavigationEventHandler",
        };

        private static readonly string[] ViewerToolstripBefore =
        {
            "ctor public ()",
            "ctor public (Majorsilence.Reporting.RdlViewer.RdlViewer)",
            "property Majorsilence.Reporting.RdlViewer.RdlViewer Viewer get:public set:public",
        };

        private static readonly string[] RdlViewerFindBefore =
        {
            "ctor public ()",
            "method protected System.Void OnThemeChanged(System.EventArgs)",
            "method public System.Threading.Tasks.Task FindNext()",
            "method public System.Threading.Tasks.Task FindPrevious()",
            "property Majorsilence.Reporting.RdlViewer.RdlViewer Viewer get:public set:public",
        };

        private static readonly string[] PageDrawingBefore =
        {
            "ctor public ()",
            "ctor public (Majorsilence.Reporting.Rdl.Pages)",
            "method protected System.Boolean IsInputKey(Majorsilence.Forms.Keys)",
            "method protected System.Void OnMouseDown(Majorsilence.Forms.MouseEventArgs)",
            "method protected System.Void OnMouseLeave(System.EventArgs)",
            "method protected System.Void OnMouseMove(Majorsilence.Forms.MouseEventArgs)",
            "method protected System.Void OnMouseUp(Majorsilence.Forms.MouseEventArgs)",
            "method public System.Threading.Tasks.Task Draw(Majorsilence.Forms.Drawing.Graphics, System.Int32, System.Drawing.Rectangle, System.Boolean, System.Drawing.PointF)",
            "method public System.Threading.Tasks.Task Draw(Majorsilence.Forms.Drawing.Graphics, System.Single, System.Single, System.Single, System.Single, System.Single, System.Drawing.Rectangle, Majorsilence.Reporting.Rdl.PageItem, System.String, System.Boolean, System.Boolean)",
        };

        private static readonly string[] TypesBefore =
        {
            "Majorsilence.Reporting.RdlViewer.ChromeColors",
            "Majorsilence.Reporting.RdlViewer.DataSourcePassword",
            "Majorsilence.Reporting.RdlViewer.DialogMessages",
            "Majorsilence.Reporting.RdlViewer.PageDrawing",
            "Majorsilence.Reporting.RdlViewer.RdlViewer",
            "Majorsilence.Reporting.RdlViewer.RdlViewerFinds",
            "Majorsilence.Reporting.RdlViewer.ScrollModeEnum",
            "Majorsilence.Reporting.RdlViewer.ZoomEnum",
            "Majorsilence.Reporting.RdlViewer.HyperlinkEventArgs",
            "Majorsilence.Reporting.RdlViewer.PageNavigationEventArgs",
            "Majorsilence.Reporting.RdlViewer.RdlViewerFind",
            "Majorsilence.Reporting.RdlViewer.ReportingBranding",
            "Majorsilence.Reporting.RdlViewer.ViewerToolstrip",
            "Majorsilence.Reporting.RdlViewer.RdlViewer+HyperlinkEventHandler",
            "Majorsilence.Reporting.RdlViewer.RdlViewer+PageNavigationEventHandler",
        };

        // What was added since; nothing else may be added without a decision to. The overrides
        // redraw what follows the theme and the display's scale.
        private static readonly string[] RdlViewerAdded =
        {
            "method public System.Threading.Tasks.Task SaveAs(System.IO.Stream, Majorsilence.Reporting.Rdl.OutputPresentationType, Majorsilence.Pdf.Security.PdfSecurity = null, Majorsilence.Pdf.Security.PdfSignatureOptions = null)",
            "method public Majorsilence.Reporting.RdlViewer.ViewerThemeResult UseTheme(System.String, System.String = null)",
            "method public Majorsilence.Reporting.RdlViewer.ViewerThemeResult UseThemeCss(System.String)",
            "property Majorsilence.Reporting.Rdl.IExternalImageResolver ExternalImageResolver get:public set:public",
            "property System.Func<System.String, System.Collections.Generic.IReadOnlyDictionary<System.String, System.String>, System.Threading.Tasks.Task> ShowDrillthrough get:public set:public",
            "property System.Boolean ShowProgress get:public set:public",
            "property System.Boolean ShowThumbnails get:public set:public",
            "property System.Int32 ThumbnailsWidth get:public set:public",
            "property System.String UserID get:public set:public",
        };

        private static readonly string[] ViewerToolstripAdded =
        {
            "method protected System.Void Dispose(System.Boolean)",
            "method protected System.Void OnDpiChangedAfterParent(System.EventArgs)",
            "method protected System.Void OnParentChanged(System.EventArgs)",
            "method protected System.Void OnThemeChanged(System.EventArgs)",
        };

        private static readonly string[] RdlViewerFindAdded =
        {
            "method protected System.Void OnPaint(Majorsilence.Forms.PaintEventArgs)",
            "method protected System.Void OnSizeChanged(System.EventArgs)",
        };

        [Test]
        public void ThePublicAndProtectedMembers_AreThoseTheyWere_PlusTheOnesAdded()
        {
            Check(typeof(RdlViewer), RdlViewerBefore, RdlViewerAdded);
            Check(typeof(ViewerToolstrip), ViewerToolstripBefore, ViewerToolstripAdded);
            Check(typeof(RdlViewerFind), RdlViewerFindBefore, RdlViewerFindAdded);
            Check(typeof(PageDrawing), PageDrawingBefore, Array.Empty<string>());
        }

        [Test]
        public void ThePublicTypes_AreThoseTheyWere_PlusTheThemeResult()
        {
            string[] now = typeof(RdlViewer).Assembly.GetExportedTypes().Select(t => t.FullName).ToArray();

            Assert.That(now, Is.EquivalentTo(TypesBefore.Append(typeof(ViewerThemeResult).FullName)));
        }

        private static void Check(Type type, string[] before, string[] added)
        {
            string[] now = Surface(type);

            Assert.That(before.Where(s => !now.Contains(s)), Is.Empty, type.Name + ": members that went or changed");
            Assert.That(now.Where(s => !before.Contains(s) && !added.Contains(s)), Is.Empty, type.Name + ": members that were added");
            Assert.That(added.Where(s => !now.Contains(s)), Is.Empty, type.Name + ": the members added");
        }
    }
}
