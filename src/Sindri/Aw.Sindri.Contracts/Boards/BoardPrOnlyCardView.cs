namespace Aw.Sindri.Contracts.Boards;

/// <summary>An open PR no card is bound to, as a PR-only card: never stored, and pinned to its column by the PR's state.</summary>
/// <param name="Pr">The PR's live state.</param>
/// <param name="Column">Its column ("In Review", or "Drafts" for a draft).</param>
/// <param name="Worktrees">The tracked worktrees of the PR.</param>
/// <param name="Sessions">The sessions linked to the PR.</param>
/// <param name="RexBlocks">The Rex blocks those sessions run in; null or empty when none runs in Rex, and Open in Rex stays off.</param>
/// <param name="WorkingSessions">How many of the sessions are running now.</param>
/// <param name="Status">The status line; null until the server fills it.</param>
public sealed record BoardPrOnlyCardView(
    BoardPrStatusView Pr,
    string Column,
    IReadOnlyList<string>? Worktrees = null,
    IReadOnlyList<string>? Sessions = null,
    IReadOnlyList<string>? RexBlocks = null,
    int WorkingSessions = 0,
    CardStatusView? Status = null);
