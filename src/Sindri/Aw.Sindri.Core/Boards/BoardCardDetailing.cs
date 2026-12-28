using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>One write of a card's own fields. Null leaves a field as it is; an empty text clears it.</summary>
/// <param name="Card">The card.</param>
/// <param name="Notes">The notes, or null.</param>
/// <param name="Priority">The priority word, or null.</param>
/// <param name="Due">The due date as typed, or null.</param>
/// <param name="Labels">The labels as typed, or null.</param>
/// <param name="Agent">The agent for the card's new conversations, or null.</param>
/// <param name="Title">The new title, or null; a card always has one, and a card from Linear keeps the issue's.</param>
public sealed record BoardCardDetailing(BoardCardId Card, string? Notes = null, string? Priority = null, string? Due = null, string? Labels = null, string? Agent = null, string? Title = null);
