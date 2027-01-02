using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>A link a card asked for and did not get, because another card holds the target (issue 5247, SND-CARD-001). It stays on the card until the card gets the link.</summary>
/// <param name="Target">What was asked for ('pr:owner/name#42').</param>
/// <param name="HeldBy">The card that holds it.</param>
/// <param name="At">When the conflict was recorded.</param>
/// <param name="From">What asked for the link, or null.</param>
public sealed record BoardCardConflict(string Target, BoardCardId HeldBy, DateTimeOffset At, string? From);
