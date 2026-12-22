using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.HomeReads;

/// <summary>The exact thing an answer goes to (issue 5251). What is not known is null.</summary>
/// <param name="Source">The decision source that asks ('workflow-questions', 'aw-meta-owner').</param>
/// <param name="Ref">The question as its source names it.</param>
/// <param name="Run">The workflow run that waits.</param>
/// <param name="Workflow">The run's workflow.</param>
/// <param name="Node">The node that asks.</param>
/// <param name="LoopItem">The item's position inside a loop, counted from 1.</param>
/// <param name="WorkItem">The work item the run is for: its tracker key, else its id.</param>
/// <param name="Branch">The branch of the card's one tracked worktree; null when it has none or several.</param>
/// <param name="Card">The board card's id.</param>
/// <param name="CardTitle">The board card's title.</param>
public sealed record HomeAskTarget(
    string Source,
    string Ref,
    WorkflowRunId? Run = null,
    WorkflowSlug? Workflow = null,
    NodeId? Node = null,
    int? LoopItem = null,
    string? WorkItem = null,
    string? Branch = null,
    BoardCardId? Card = null,
    string? CardTitle = null);
