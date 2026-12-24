namespace Aw.Sindri.Core.Home;

/// <summary>One stored fact that ties work to a board card (issue 5250): a card's own pull request and issue, or a session linked to the card.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="PrimaryPr">The pull request ('owner/name#42'), or null.</param>
/// <param name="IssueKey">The tracker issue's key, or null.</param>
/// <param name="Session">The linked session's id, or null for a card's own row.</param>
public sealed record HomeCardFact(string Card, string? PrimaryPr, string? IssueKey, string? Session = null);
