using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A card asked for a link another card holds (issue 5247, SND-CARD-001): the conflict shows on the asking card, and neither card changes hands.</summary>
/// <param name="Card">The card that asked.</param>
/// <param name="Kind">What it asked to be linked to.</param>
/// <param name="Reference">The reference.</param>
/// <param name="HeldBy">The card that holds it.</param>
/// <param name="From">What asked for the link, or null.</param>
public sealed record BoardCardLinkConflicted(BoardCardId Card, BoardCardLinkKind Kind, string Reference, BoardCardId HeldBy, string? From);
