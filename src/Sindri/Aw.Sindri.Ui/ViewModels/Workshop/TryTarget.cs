namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>The card whose app is tried.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Title">What the page calls it.</param>
/// <param name="Worktrees">The ids of the card's tracked worktrees.</param>
/// <param name="Sessions">The refs of the card's linked sessions, for untracked launch worktrees.</param>
/// <param name="Repo">The board's profile repo name, used to refresh worktrees when the cached list misses a new launch tree.</param>
/// <param name="BoardId">The id of the board the card was opened from, when known.</param>
internal sealed record TryTarget(
    string Card,
    string Title,
    IReadOnlyList<string> Worktrees,
    IReadOnlyList<string>? Sessions = null,
    string? Repo = null,
    string? BoardId = null);
