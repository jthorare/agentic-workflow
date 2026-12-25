namespace Aw.Sindri.Ui.ViewModels.Controls;

/// <summary>One answer of a question.</summary>
/// <param name="Id">The choice's id.</param>
/// <param name="Label">Its words.</param>
/// <param name="Suggested">Marked as suggested; it is never chosen for the person.</param>
internal sealed record QuestionChoice(string Id, string Label, bool Suggested = false);
