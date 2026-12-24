// Copyright (C) 2026 Peter Gill <peter@majorsilence.com>
// Licensed under the Apache License, Version 2.0.

using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Forms.Design;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// The editor of a property that is edited in a dialog. It is awaited, where <see cref="UITypeEditor.EditValue"/>
    /// has to block until the dialog is closed, which a browser (WebAssembly) does not allow.
    /// </summary>
    internal abstract class DialogPropertyEditor : UITypeEditor
    {
        public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext context) => UITypeEditorEditStyle.Modal;

        /// <summary>Lets the user edit a value.</summary>
        /// <param name="context">The property and the object it belongs to.</param>
        /// <param name="provider">Has the <see cref="IDialogEditorService"/> that shows the dialog.</param>
        /// <param name="value">The value now.</param>
        /// <returns>The new value, or <paramref name="value"/> itself when nothing replaces it.</returns>
        public abstract Task<object> EditValueAsync(ITypeDescriptorContext context, IServiceProvider provider, object value);
    }

    /// <summary>What a <see cref="DialogPropertyEditor"/> shows its dialog with.</summary>
    internal interface IDialogEditorService
    {
        Task<DialogResult> ShowDialogAsync(Form dialog);
    }
}
