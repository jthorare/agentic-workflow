namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>One exit of a step in the edit bar's list.</summary>
/// <param name="Name">The name the edge is sent with.</param>
/// <param name="Text">The words on the button.</param>
internal sealed record ExitChoice(string Name, string Text);
