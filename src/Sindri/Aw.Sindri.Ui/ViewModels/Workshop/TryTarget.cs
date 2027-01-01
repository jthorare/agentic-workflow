namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>The card whose app is tried.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Title">What the page calls it.</param>
/// <param name="Pr">The pull request the card shows, or null.</param>
/// <param name="Sessions">The session refs the card shows.</param>
/// <param name="BoardId">The id of the board the card was opened from, when known.</param>
internal sealed record TryTarget(
    string Card,
    string Title,
    string? Pr = null,
    IReadOnlyList<string>? Sessions = null,
    string? BoardId = null);
