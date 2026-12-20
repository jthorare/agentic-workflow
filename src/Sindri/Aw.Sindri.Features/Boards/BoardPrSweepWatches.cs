namespace Aw.Sindri.Features.Boards;

/// <summary>Groups the scheduled watches run on every 'board-pr-sweep' tick.</summary>
internal sealed record BoardPrSweepWatches(
    BoardRevertWatch Reverts,
    BoardWorktreeWatch Worktrees,
    BoardHandsOffSweep HandsOff,
    BoardClosedIssueSweep? ClosedIssues = null);
