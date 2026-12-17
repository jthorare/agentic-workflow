using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A card's title or issue key changed (issue 5247): the same card, one version on. Its column, hands-off flag and links stay.</summary>
/// <param name="Card">The card.</param>
/// <param name="Title">The title now.</param>
/// <param name="IssueKey">The issue key now ('AW-12' may change when an issue moves teams), or null.</param>
/// <param name="Version">The card's version after the change.</param>
public sealed record BoardCardUpdated(BoardCardId Card, string Title, string? IssueKey, long Version);
