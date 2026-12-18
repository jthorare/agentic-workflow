using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A card's title or issue key changed (issue 5247): the same card at the same version. Its column, hands-off flag and links stay.</summary>
/// <param name="Card">The card.</param>
/// <param name="Title">The title now.</param>
/// <param name="IssueKey">The issue key now ('AW-12' may change when an issue moves teams), or null.</param>
/// <param name="Version">The card's version as the writer read it: a title or key edit does not move it, and the card keeps a newer one it already has.</param>
public sealed record BoardCardUpdated(BoardCardId Card, string Title, string? IssueKey, long Version);
