namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>A stored card as a board shows it.</summary>
/// <param name="Card">The card.</param>
/// <param name="Pr">Its PR's live state; null when it is bound to none or the PR is no longer open.</param>
/// <param name="Worktrees">The tracked worktrees of the card or its PR.</param>
/// <param name="Sessions">The sessions linked to the card or its PR.</param>
/// <param name="RexBlocks">The Rex blocks those sessions run in; null or empty when none runs in Rex, and Open in Rex stays off.</param>
/// <param name="Decisions">The open decision ids waiting on the owner for this card; null or empty when none.</param>
/// <param name="LatestRun">The latest live workflow run bound to this card; null when none.</param>
/// <param name="WorkingSessions">How many of the sessions are running now.</param>
/// <param name="Status">The status line; null until the server fills it.</param>
/// <param name="PrMerged">Whether its PR merged, once that is no longer open: true merged, false closed without a merge; null when it is open or not known.</param>
/// <param name="HadAgent">True when a workflow run of the card, ended or not, started an agent.</param>
/// <param name="Subtasks">The subtasks of its issue; null when it has none.</param>
/// <param name="PartOf">The issue its issue is a subtask of.</param>
/// <param name="OfIssue">Whether the card stands for the issue it shows.</param>
/// <param name="AgentEnded">True when its agent ended and can be resumed; false means unknown, also from an older server.</param>
/// <param name="ResumeRefusal">Why Resume would be refused for the ended agent; null when nothing refuses it.</param>
/// <param name="AgentStopped">True when a person stopped the ended agent.</param>
internal sealed record BoardCardView(
    BoardCardRowView Card,
    BoardPrStatusView? Pr = null,
    IReadOnlyList<string>? Worktrees = null,
    IReadOnlyList<string>? Sessions = null,
    IReadOnlyList<string>? RexBlocks = null,
    IReadOnlyList<string>? Decisions = null,
    BoardCardRunSummaryView? LatestRun = null,
    int WorkingSessions = 0,
    CardStatusView? Status = null,
    bool? PrMerged = null,
    bool HadAgent = false,
    BoardSubtasksView? Subtasks = null,
    string? PartOf = null,
    bool OfIssue = false,
    bool AgentEnded = false,
    CardSeatRefusalView? ResumeRefusal = null,
    bool AgentStopped = false);
