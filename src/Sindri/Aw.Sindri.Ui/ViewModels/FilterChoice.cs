namespace Aw.Sindri.Ui.ViewModels;

/// <summary>One choice of a filter drop-down.</summary>
/// <param name="Value">What the filter matches on (a repo, a project, an urgency, a team key, an id); null leaves the filter off.</param>
/// <param name="Text">The words shown in the drop-down.</param>
internal sealed record FilterChoice(string? Value, string Text);
