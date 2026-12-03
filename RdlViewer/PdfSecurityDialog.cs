using System;
using System.Drawing;
using Majorsilence.Forms;
using Majorsilence.Pdf.Security;

namespace Majorsilence.Reporting.RdlViewer
{
    /// <summary>
    /// Asks whether an exported PDF should be password protected, and with which passwords, permissions
    /// and encryption. After <see cref="DialogResult.OK"/>, <see cref="Security"/> holds the choice: null for
    /// an unprotected PDF.
    /// </summary>
    public class PdfSecurityDialog : Form
    {
        internal readonly CheckBox ProtectCheck;
        internal readonly Panel SecurityPanel;
        internal readonly TextBox UserPasswordBox;
        internal readonly TextBox OwnerPasswordBox;
        internal readonly CheckBox AllowPrintCheck;
        internal readonly CheckBox AllowHiResPrintCheck;
        internal readonly CheckBox AllowCopyCheck;
        internal readonly CheckBox AllowModifyCheck;
        internal readonly CheckBox AllowAnnotateCheck;
        internal readonly CheckBox AllowFillFormsCheck;
        internal readonly CheckBox AllowAssembleCheck;
        internal readonly ComboBox EncryptionCombo;
        internal readonly Label ValidationLabel;
        internal readonly Button SaveButton;

        /// <summary>The protection chosen: null when the PDF is not to be protected.</summary>
        public PdfSecurity Security { get; private set; }

        /// <param name="initial">Settings to start from, e.g. the viewer's <see cref="RdlViewer.PdfSecurity"/>.</param>
        public PdfSecurityDialog(PdfSecurity initial = null)
        {
            Text = "PDF Security";
            AllowMaximize = false;
            AllowMinimize = false;
            Size = new Size(460, 500);
            StartPosition = FormStartPosition.CenterParent;

            ProtectCheck = Add(this, new CheckBox { Text = "Password-protect this PDF", Left = 14, Top = 14, Width = 400 });

            SecurityPanel = Add(this, new Panel { Left = 14, Top = 44, Width = 420, Height = 370, Visible = false });
            Add(SecurityPanel, new Label { Text = "User password (required to open the document)", Left = 0, Top = 0, Width = 420 });
            UserPasswordBox = Add(SecurityPanel, new TextBox { Left = 0, Top = 22, Width = 400, UseSystemPasswordChar = true });
            Add(SecurityPanel, new Label { Text = "Owner password (required to change security settings — optional)", Left = 0, Top = 56, Width = 420 });
            OwnerPasswordBox = Add(SecurityPanel, new TextBox { Left = 0, Top = 78, Width = 400, UseSystemPasswordChar = true });

            Add(SecurityPanel, new Label { Text = "What users may do with the document:", Left = 0, Top = 114, Width = 420 });
            int top = 138;
            CheckBox Permission(string text, bool on)
            {
                var check = Add(SecurityPanel, new CheckBox { Text = text, Left = 10, Top = top, Width = 400, Checked = on });
                top += 26;
                return check;
            }
            AllowPrintCheck = Permission("Print", true);
            AllowHiResPrintCheck = Permission("High-quality printing", true);
            AllowCopyCheck = Permission("Copy text and graphics", true);
            AllowModifyCheck = Permission("Modify document content", false);
            AllowAnnotateCheck = Permission("Add or edit annotations", true);
            AllowFillFormsCheck = Permission("Fill in form fields", true);
            AllowAssembleCheck = Permission("Assemble document (insert/delete pages)", false);

            Add(SecurityPanel, new Label { Text = "Encryption strength", Left = 0, Top = top + 6, Width = 150 });
            EncryptionCombo = Add(SecurityPanel, new ComboBox { Left = 150, Top = top + 4, Width = 250, DropDownStyle = ComboBoxStyle.DropDownList });
            EncryptionCombo.Items.Add("AES-256 (recommended, PDF 2.0)");
            EncryptionCombo.Items.Add("AES-128 (PDF 1.6 compatible)");
            EncryptionCombo.SelectedIndex = 0;

            ValidationLabel = Add(this, new Label { Left = 14, Top = 418, Width = 420, Visible = false, ForeColor = Color.Firebrick });

            SaveButton = Add(this, new Button { Text = "Save", Width = 80, Left = 262, Top = 438 });
            var cancel = Add(this, new Button { Text = "Cancel", Width = 80, Left = 354, Top = 438 });
            SaveButton.Click += (_, _) =>
            {
                if (Commit())
                    DialogResult = DialogResult.OK;
            };
            cancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
            AcceptButton = SaveButton;
            CancelButton = cancel;

            ProtectCheck.CheckedChanged += (_, _) => SecurityPanel.Visible = ProtectCheck.Checked;

            if (initial != null)
                Prefill(initial);
        }

        private static T Add<T>(Control parent, T control) where T : Control
        {
            parent.Controls.Add(control);
            return control;
        }

        private static T Add<T>(Form parent, T control) where T : Control
        {
            parent.Controls.Add(control);
            return control;
        }

        private void Prefill(PdfSecurity s)
        {
            ProtectCheck.Checked = true;
            SecurityPanel.Visible = true;
            UserPasswordBox.Text = s.UserPassword ?? string.Empty;
            OwnerPasswordBox.Text = s.OwnerPassword ?? string.Empty;
            AllowPrintCheck.Checked = s.Permissions.HasFlag(PdfPermissions.Print);
            AllowHiResPrintCheck.Checked = s.Permissions.HasFlag(PdfPermissions.PrintHighQuality);
            AllowCopyCheck.Checked = s.Permissions.HasFlag(PdfPermissions.CopyText);
            AllowModifyCheck.Checked = s.Permissions.HasFlag(PdfPermissions.ModifyContent);
            AllowAnnotateCheck.Checked = s.Permissions.HasFlag(PdfPermissions.AddAnnotations);
            AllowFillFormsCheck.Checked = s.Permissions.HasFlag(PdfPermissions.FillForms);
            AllowAssembleCheck.Checked = s.Permissions.HasFlag(PdfPermissions.Assemble);
            EncryptionCombo.SelectedIndex = s.EncryptionVersion == PdfEncryptionVersion.AES128 ? 1 : 0;
        }

        // Takes the choices into Security. A missing user password keeps the dialog open with the reason.
        private bool Commit()
        {
            if (!ProtectCheck.Checked)
            {
                Security = null;
                return true;
            }

            string userPassword = UserPasswordBox.Text ?? string.Empty;
            if (userPassword.Length == 0)
            {
                ValidationLabel.Text = "Enter a user password, or uncheck password protection.";
                ValidationLabel.Visible = true;
                return false;
            }
            ValidationLabel.Visible = false;

            PdfPermissions permissions = PdfPermissions.None;
            if (AllowPrintCheck.Checked) permissions |= PdfPermissions.Print;
            if (AllowHiResPrintCheck.Checked) permissions |= PdfPermissions.PrintHighQuality;
            if (AllowCopyCheck.Checked) permissions |= PdfPermissions.CopyText | PdfPermissions.ExtractText;
            if (AllowModifyCheck.Checked) permissions |= PdfPermissions.ModifyContent;
            if (AllowAnnotateCheck.Checked) permissions |= PdfPermissions.AddAnnotations;
            if (AllowFillFormsCheck.Checked) permissions |= PdfPermissions.FillForms;
            if (AllowAssembleCheck.Checked) permissions |= PdfPermissions.Assemble;

            string ownerPassword = OwnerPasswordBox.Text;
            Security = PdfSecurity
                .Protect(userPassword, string.IsNullOrEmpty(ownerPassword) ? null : ownerPassword)
                .WithPermissions(permissions)
                .WithEncryptionVersion(EncryptionCombo.SelectedIndex == 1 ? PdfEncryptionVersion.AES128 : PdfEncryptionVersion.AES256);
            return true;
        }
    }
}
