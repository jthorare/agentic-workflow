namespace Aw.Sindri.Features.Boards;

/// <summary>One card of a call that adds several.</summary>
/// <param name="Title">The card's title: 1 to 300 characters on one line.</param>
/// <param name="Notes">The card's notes, at most 8000 characters, or null.</param>
internal sealed record NewBoardCard(string Title, string? Notes = null);
