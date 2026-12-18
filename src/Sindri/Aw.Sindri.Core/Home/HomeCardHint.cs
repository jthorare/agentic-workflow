namespace Aw.Sindri.Core.Home;

/// <summary>What a decision's source knows about the work it belongs to (issue 5250): the facts a board card can be found by.</summary>
/// <param name="PrimaryPr">The pull request, as a board writes it ('owner/name#42'), or null.</param>
/// <param name="Session">The agent session's id, or null.</param>
/// <param name="IssueKey">The tracker issue's key, or null.</param>
public sealed record HomeCardHint(string? PrimaryPr = null, string? Session = null, string? IssueKey = null);
