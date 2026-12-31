using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>What <see cref="IBoardCards.Link"/> writes.</summary>
/// <param name="Card">The card.</param>
/// <param name="Kind">What to link.</param>
/// <param name="Reference">The reference: 'owner/name#42' for a PR, an id for a run or a session, 'owner/name:branch', a link or a path for evidence.</param>
/// <param name="Primary">Make the PR the card's primary PR (a PR only).</param>
/// <param name="From">What makes the link (a run, a session, a note), or null.</param>
/// <param name="Version">The card version the caller saw; null writes on whatever the card is now.</param>
public sealed record BoardCardLinking(BoardCardId Card, BoardCardLinkKind Kind, string Reference, bool Primary = false, string? From = null, long? Version = null);
