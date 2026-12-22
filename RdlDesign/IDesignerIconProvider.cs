using Majorsilence.Forms.Drawing;

namespace Majorsilence.Reporting.RdlDesign
{
    /// <summary>
    /// Lets a host application override individual designer icons by name while keeping the built-in
    /// defaults for everything it doesn't override (issue #468).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The designer window</b> (<see cref="RdlDesigner.IconProvider"/>) and <b>the embeddable
    /// designer control</b> (<see cref="RdlUserControl.IconProvider"/>) have the same ribbon, File
    /// menu and row above the ribbon, and ask for their icons the same way. Each draws its built-in
    /// icons from the Lucide set, in the theme's text colour. For each picture it asks the provider first by the id of the command the item runs --
    /// <c>"File.Save"</c>, <c>"Edit.Cut"</c>, <c>"Insert.Table"</c>, <c>"Format.Align.Lefts"</c>,
    /// <c>"View.Preview"</c>, ... -- or, for an item that is not a command, by its own key
    /// (<c>"Ribbon.Menu.More"</c>, <c>"Ribbon.Menu.Export"</c>, <c>"Ribbon.Menu.DataSets"</c>,
    /// <c>"Shell.NewReportTab"</c> for the "+" after the report tabs,
    /// <c>"View.ToggleTheme.InDarkTheme"</c> for the light/dark switch in a dark theme, ...). Where the
    /// provider gives nothing for that, the icons the designer used to show are asked for again by
    /// their older names, so a provider written for them keeps working: <c>"document_new"</c>,
    /// <c>"document_open"</c>, <c>"document_save"</c>, <c>"document_print"</c>, <c>"csv"</c>,
    /// <c>"edit_cut"</c>, <c>"edit_copy"</c>, <c>"edit_paste"</c>, <c>"edit_undo"</c>,
    /// <c>"format_text_bold"</c>, <c>"format_text_italic"</c>, <c>"format_text_underline"</c>,
    /// <c>"format_justify_left"</c>, <c>"format_justify_center"</c>, <c>"format_justify_right"</c>,
    /// <c>"chart"</c> and <c>"Image"</c>. An icon the provider gives wins over the built-in one and
    /// is shown as given, whatever the theme.
    /// </para>
    /// <para>
    /// The control's toolbars used to ask by these older names only; they are all among those above,
    /// so a provider written for the control's toolbars still has its icons used.
    /// </para>
    /// </remarks>
    public interface IDesignerIconProvider
    {
        /// <summary>
        /// Returns the replacement icon for <paramref name="name"/>, or <c>null</c> to keep the built-in
        /// default. Called at most once per name for each assignment of the provider: the answer is
        /// kept, and used again when the theme or the display scale changes.
        /// </summary>
        Image GetIcon(string name);
    }
}
