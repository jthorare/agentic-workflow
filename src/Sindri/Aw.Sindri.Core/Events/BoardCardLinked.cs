using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A card was linked to a PR, run, session, branch or piece of evidence (issue 5247). A link is a fact about the card's past: it is never taken back, and it does not move the card's version.</summary>
/// <param name="Card">The card.</param>
/// <param name="Kind">What it was linked to.</param>
/// <param name="Reference">The reference: 'owner/name#42' for a PR, an id for a run or a session, 'owner/name:branch', a link or a path for evidence.</param>
/// <param name="From">What made the link (a run, a session, a note), or null.</param>
public sealed record BoardCardLinked(BoardCardId Card, BoardCardLinkKind Kind, string Reference, string? From);
