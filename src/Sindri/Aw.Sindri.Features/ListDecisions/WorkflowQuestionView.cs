using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.ListDecisions;

/// <summary>An unanswered 'ask_owner' question of a workflow run, as the pending list shows it (issue 5864).</summary>
/// <param name="Run">The run that asks.</param>
/// <param name="Workflow">Its workflow.</param>
/// <param name="Node">The node that asks.</param>
/// <param name="LoopItem">The item's position inside a 'for_each' body, or null.</param>
/// <param name="Item">The work item the run is for, or null.</param>
/// <param name="Repo">That item's repo, or null.</param>
/// <param name="Question">What is asked, scrubbed.</param>
/// <param name="Details">The choices, and what happens if nobody answers, scrubbed.</param>
/// <param name="Since">When it was asked.</param>
/// <param name="Cli">The command line that answers it.</param>
public sealed record WorkflowQuestionView(
    WorkflowRunId Run,
    WorkflowSlug Workflow,
    NodeId Node,
    int? LoopItem,
    ItemId? Item,
    RepoName? Repo,
    string Question,
    string Details,
    DateTimeOffset Since,
    string Cli);
