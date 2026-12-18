using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Link a card to a PR, run, session, branch or piece of evidence (POST /sindri/board-cards/link, 'sindri board card link'; issue 5247): desk class, the owner's. What another
/// card holds is refused with SND-CARD-001 and shows as a conflict on this card.
/// </summary>
/// <param name="Card">The card's id.</param>
/// <param name="Kind">What to link.</param>
/// <param name="Reference">The reference: 'owner/name#42' for a PR, an id for a run or a session, 'owner/name:branch', a link or a path for evidence.</param>
/// <param name="Primary">Make the PR the card's primary PR; the PR it replaces stays in the history.</param>
/// <param name="From">What makes the link, one line, or null.</param>
/// <param name="Version">The card version the caller saw; a card that moved on is SND-CARD-409. Null skips the check.</param>
public sealed record LinkBoardCardRequest(string Card, BoardCardLinkKind Kind, string Reference, bool Primary = false, string? From = null, long? Version = null) : ICommand<BoardCardResponse>;
