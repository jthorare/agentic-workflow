namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>One step as the page lists it.</summary>
/// <param name="Name">Its number and name.</param>
/// <param name="Text">The command before an approval, the state while it starts.</param>
internal sealed record TryStepRow(string Name, string Text);
