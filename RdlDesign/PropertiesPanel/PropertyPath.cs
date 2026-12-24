// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Forms.Design;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// A property of a selection wrapper (<see cref="PropertyReportItem"/>, <see cref="PropertyReport"/>
    /// and the rest) by its path of property names, as the property grid reaches it: "Value", or
    /// "Size.Width" for the Width row under the expanded Size row. The Common view of the properties
    /// panel reads and writes through this, so that an edit there goes through the very descriptor,
    /// type converter and setter an edit in the grid does, with the same validation, the same parsing
    /// of units and expressions, and the same undo step.
    /// </summary>
    internal sealed class PropertyPath
    {
        private readonly string[] _names;

        /// <param name="path">Property names separated by dots, outermost first.</param>
        internal PropertyPath(string path)
        {
            Path = path ?? throw new ArgumentNullException(nameof(path));
            _names = path.Split('.');
        }

        /// <summary>The path as it was given ("Size.Width").</summary>
        internal string Path { get; }

        /// <summary>The name of the last property on the path ("Width").</summary>
        internal string LeafName => _names[_names.Length - 1];

        /// <summary>One step of a resolved path: the object a descriptor belongs to, and the descriptor.</summary>
        internal readonly struct Step
        {
            internal Step(object owner, PropertyDescriptor descriptor)
            {
                Owner = owner;
                Descriptor = descriptor;
            }

            internal object Owner { get; }
            internal PropertyDescriptor Descriptor { get; }
        }

        /// <summary>
        /// Follows the path from a wrapper. The first property is looked up among the descriptors the
        /// grid lists for the wrapper (which hides what does not apply, such as the size of a text box
        /// in a table cell); each further one among the parts the previous value's converter exposes,
        /// as the grid finds the child rows of an expanded row.
        /// </summary>
        /// <returns>The steps, outermost first; null when a property on the way is not there.</returns>
        internal Step[] Resolve(object root)
        {
            if (root == null)
                return null;

            var steps = new Step[_names.Length];
            object owner = root;
            PropertyDescriptorCollection candidates;
            try
            {
                candidates = TypeDescriptor.GetProperties(root);
            }
            catch
            {
                return null;
            }

            for (int i = 0; i < _names.Length; i++)
            {
                PropertyDescriptor descriptor = candidates?.Find(_names[i], false);
                if (descriptor == null || !descriptor.IsBrowsable)
                    return null;
                steps[i] = new Step(owner, descriptor);

                if (i == _names.Length - 1)
                    break;

                try
                {
                    object value = descriptor.GetValue(owner);
                    if (value == null || !descriptor.Converter.GetPropertiesSupported())
                        return null;
                    candidates = descriptor.Converter.GetProperties(value);
                    owner = value;
                }
                catch
                {
                    return null;
                }
            }
            return steps;
        }

        /// <summary>Whether the wrapper has the property.</summary>
        internal bool Exists(object root) => Resolve(root) != null;

        /// <summary>The descriptor of the property; null when the wrapper does not have it.</summary>
        internal PropertyDescriptor Descriptor(object root)
        {
            Step[] steps = Resolve(root);
            return steps?[steps.Length - 1].Descriptor;
        }

        /// <summary>The property's value; null when the wrapper does not have it or it cannot be read.</summary>
        internal object ReadValue(object root)
        {
            Step[] steps = Resolve(root);
            if (steps == null)
                return null;
            Step leaf = steps[steps.Length - 1];
            try
            {
                return leaf.Descriptor.GetValue(leaf.Owner);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// The property's value as the grid shows it: its converter's text. Null when the wrapper
        /// does not have the property.
        /// </summary>
        internal string ReadText(object root)
        {
            Step[] steps = Resolve(root);
            if (steps == null)
                return null;
            Step leaf = steps[steps.Length - 1];
            try
            {
                object value = leaf.Descriptor.GetValue(leaf.Owner);
                // as the grid shows a value: its converter's text, asked with no context
                return value == null ? "" : leaf.Descriptor.Converter.ConvertToString(value) ?? "";
            }
            catch
            {
                return "";
            }
        }

        /// <summary>
        /// Writes text into the property as a committed edit in the grid does: parsed by the property's
        /// converter, set through its descriptor on the object it belongs to, and each part written back
        /// through the property it is part of where that property can be set. Throws what the converter
        /// or the setter throws for a value they refuse; nothing is written then.
        /// </summary>
        /// <exception cref="InvalidOperationException">The wrapper does not have the property.</exception>
        internal void WriteText(object root, string text)
        {
            Step[] steps = Resolve(root) ?? throw new InvalidOperationException(Path + " is not a property of " + root?.GetType().Name);
            Step leaf = steps[steps.Length - 1];
            // as the grid parses an edit: the converter, asked with no context, in the current culture
            object parsed = leaf.Descriptor.Converter.ConvertFromString(text);
            SetValue(steps, parsed);
        }

        /// <summary>Writes a value already of the property's type, as <see cref="WriteText"/> does text.</summary>
        internal void WriteValue(object root, object value)
        {
            Step[] steps = Resolve(root) ?? throw new InvalidOperationException(Path + " is not a property of " + root?.GetType().Name);
            SetValue(steps, value);
        }

        // The leaf is set on its owner, then, as the grid's PropagateToParent does, each owner is set
        // back on the object above it. The wrappers' parts write straight to the report and are held by
        // read-only properties, so in practice only the leaf's setter runs; a settable parent is still
        // written so that a part that is a copy reaches its owner.
        private static void SetValue(Step[] steps, object value)
        {
            Step leaf = steps[steps.Length - 1];
            if (leaf.Descriptor.IsReadOnly)
                throw new InvalidOperationException(leaf.Descriptor.Name + " is read-only");
            leaf.Descriptor.SetValue(leaf.Owner, value);

            for (int i = steps.Length - 2; i >= 0; i--)
            {
                Step parent = steps[i];
                if (!parent.Descriptor.IsReadOnly)
                    parent.Descriptor.SetValue(parent.Owner, steps[i + 1].Owner);
            }
        }

        /// <summary>
        /// The values the property's converter offers, as text; null when it offers none.
        /// </summary>
        /// <param name="root">The wrapper.</param>
        /// <param name="exclusive">Whether the value must be one of them (a drop-down list rather than a box with suggestions).</param>
        internal IReadOnlyList<string> StandardValues(object root, out bool exclusive)
        {
            exclusive = false;
            Step[] steps = Resolve(root);
            if (steps == null)
                return null;
            Step leaf = steps[steps.Length - 1];
            var context = new Context(leaf);
            try
            {
                TypeConverter converter = leaf.Descriptor.Converter;
                if (!converter.GetStandardValuesSupported(context))
                    return null;
                ICollection values = converter.GetStandardValues(context);
                if (values == null)
                    return null;
                exclusive = converter.GetStandardValuesExclusive(context);
                return values.Cast<object>().Select(v => v is string s ? s : converter.ConvertToString(context, v) ?? "").ToList();
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Whether the property has a modal editor (the "…" of the old property sheet).</summary>
        internal bool HasEditor(object root)
        {
            Step[] steps = Resolve(root);
            return steps != null && EditorOf(steps[steps.Length - 1].Descriptor) != null;
        }

        /// <summary>
        /// Opens the property's modal editor (the expression editor of an expression, the border dialog
        /// of a border) the way a property sheet does: through its <see cref="DialogPropertyEditor"/>, with an
        /// editor service whose dialogs <paramref name="showDialog"/> shows. A value the editor returns
        /// in place of the one it was given is written as <see cref="WriteValue"/> writes it; an editor
        /// that changes the report itself (the border, visibility and grouping dialogs) has already
        /// done so, in an undo step of its own.
        /// </summary>
        /// <returns>Whether the editor ran and gave a new value or changed the report.</returns>
        internal async Task<bool> EditAsync(object root, Func<Form, Task<DialogResult>> showDialog)
        {
            Step[] steps = Resolve(root);
            if (steps == null)
                return false;
            Step leaf = steps[steps.Length - 1];
            DialogPropertyEditor editor = EditorOf(leaf.Descriptor);
            if (editor == null)
                return false;

            object before;
            try
            {
                before = leaf.Descriptor.GetValue(leaf.Owner);
            }
            catch
            {
                return false;
            }

            var service = new EditorService(showDialog);
            object after = await editor.EditValueAsync(new Context(leaf), service, before);
            if (ReferenceEquals(after, before) || after == null)
                return service.Accepted;

            if (!leaf.Descriptor.IsReadOnly)
                SetValue(steps, after);
            return true;
        }

        // The modal editor of a property: an [Editor] on the property or on its type. The attributes
        // name the editor's base type in two ways (this toolkit's UITypeEditor and the framework's), so
        // the attribute is read here rather than through TypeDescriptor.GetEditor, which matches only one.
        private static DialogPropertyEditor EditorOf(PropertyDescriptor descriptor)
        {
            IEnumerable<EditorAttribute> attributes = descriptor.Attributes.OfType<EditorAttribute>()
                .Concat(TypeDescriptor.GetAttributes(descriptor.PropertyType).OfType<EditorAttribute>());
            foreach (EditorAttribute attribute in attributes)
            {
                Type type = Type.GetType(attribute.EditorTypeName, false);
                if (type == null || !typeof(DialogPropertyEditor).IsAssignableFrom(type))
                    continue;
                try
                {
                    var editor = (DialogPropertyEditor)Activator.CreateInstance(type, nonPublic: true);
                    if (editor.GetEditStyle(null) == UITypeEditorEditStyle.Modal)
                        return editor;
                }
                catch (MissingMethodException)
                {
                }
            }
            return null;
        }

        // What a converter or an editor is told about the property it works on: the object the property
        // belongs to (several of the wrappers' converters read the report through it).
        private sealed class Context : ITypeDescriptorContext
        {
            private readonly Step _step;

            public Context(Step step)
            {
                _step = step;
            }

            public IContainer Container => null;
            public object Instance => _step.Owner;
            public PropertyDescriptor PropertyDescriptor => _step.Descriptor;
            public object GetService(Type serviceType) => null;
            public bool OnComponentChanging() => true;
            public void OnComponentChanged() { }
        }

        // The property sheet's service a modal editor shows its dialog with.
        private sealed class EditorService : IServiceProvider, IDialogEditorService
        {
            private readonly Func<Form, Task<DialogResult>> _showDialog;

            public EditorService(Func<Form, Task<DialogResult>> showDialog)
            {
                _showDialog = showDialog;
            }

            // Whether a dialog the editor showed was closed with OK.
            public bool Accepted { get; private set; }

            public object GetService(Type serviceType) =>
                serviceType == typeof(IDialogEditorService) ? this : null;

            public async Task<DialogResult> ShowDialogAsync(Form dialog)
            {
                DialogResult result = await _showDialog(dialog);
                if (result == DialogResult.OK)
                    Accepted = true;
                return result;
            }
        }
    }
}
