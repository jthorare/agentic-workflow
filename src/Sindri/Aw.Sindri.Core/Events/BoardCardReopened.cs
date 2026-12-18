using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A card was reopened (issue 5247): the same card, back in <paramref name="Column"/>, with the reason on it.</summary>
/// <param name="Card">The card.</param>
/// <param name="Column">The column it is in after the reopen.</param>
/// <param name="Reason">Why, one line.</param>
/// <param name="RevertPr">The PR that reverted the card's fix ('owner/name#42'), or null.</param>
/// <param name="Version">The card's version after the reopen.</param>
public sealed record BoardCardReopened(BoardCardId Card, string Column, string Reason, string? RevertPr, long Version);
