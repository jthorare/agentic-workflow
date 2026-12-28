using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A person's own fields on a card changed (issue 5808). Null leaves a field as it is; an empty text clears it.</summary>
/// <param name="Card">The card.</param>
/// <param name="Notes">The notes, or null.</param>
/// <param name="Priority">The priority word, or null.</param>
/// <param name="Due">The due date as typed, or null.</param>
/// <param name="Labels">The labels as typed, or null.</param>
/// <param name="Agent">The agent chosen for the card's new conversations, or null to leave it.</param>
/// <param name="Model">The model chosen with <paramref name="Agent"/>, or null for the agent's own default.</param>
public sealed record BoardCardDetailsSet(BoardCardId Card, string? Notes, string? Priority, string? Due, string? Labels, string? Agent = null, string? Model = null);
