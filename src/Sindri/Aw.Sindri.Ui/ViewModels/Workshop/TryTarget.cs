namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>The card whose app is tried.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Title">What the page calls it.</param>
/// <param name="Worktrees">The ids of the card's worktrees.</param>
internal sealed record TryTarget(string Card, string Title, IReadOnlyList<string> Worktrees);
