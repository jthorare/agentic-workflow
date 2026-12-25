using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What an 'open_draft_pr' node asks <see cref="IDraftPullPort"/> to publish (issue 6266). It names no repository, branch or commit: Sindri finds them from the run and the node.</summary>
/// <param name="Run">The run the node belongs to.</param>
/// <param name="From">The 'run_agent' node of this run whose branch goes out.</param>
/// <param name="Card">The card the pull request is for; the remote branch and the marker are made from its id.</param>
/// <param name="Title">The pull request's title. Untrusted text: a model or an issue wrote it.</param>
/// <param name="Body">The pull request's body. Untrusted text.</param>
public sealed record DraftPullAsk(WorkflowRunId Run, NodeId From, BoardCardId Card, string Title, string Body)
{
    /// <summary>The item of a 'for_each' the node runs for, counted from 1; 0 for a node that runs once. The step's branch carries the same number when the step is in the same loop.</summary>
    public int Item { get; init; }
}
