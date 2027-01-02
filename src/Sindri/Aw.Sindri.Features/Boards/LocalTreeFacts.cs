namespace Aw.Sindri.Features.Boards;

/// <summary>What one pass over the worktrees under '.claude/worktrees' reads before its first tree.</summary>
/// <param name="Keep">How long the tree of an ended agent, or of a run that did not succeed, stays.</param>
/// <param name="OpenCards">The ids of the sessions that cards in work link: their agents may be woken in their trees.</param>
/// <param name="MergedHeads">The head commits of the cards' merged pull requests.</param>
/// <param name="Pulls">The open pull requests.</param>
internal sealed record LocalTreeFacts(TimeSpan Keep, IReadOnlySet<string> OpenCards, IReadOnlySet<string> MergedHeads, OpenPullGuard Pulls);
