namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>What picking a row did to a field's text: the new text and where the caret goes (#3033).</summary>
/// <param name="Text">The field's new text.</param>
/// <param name="Caret">The caret's place in it: right after the reference, or after the closing braces.</param>
internal sealed record FieldPickerEdit(string Text, int Caret);
