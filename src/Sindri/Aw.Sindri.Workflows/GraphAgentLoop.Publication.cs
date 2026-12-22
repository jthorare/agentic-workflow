using System.Globalization;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Launch;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>
/// Holds a finished address-review node until the PR's head holds its fix (SND-REVIEW-HEAD), so no node after it (a review, a gate, an ask) reads the unfixed head. A launch recorded before this has no
/// <see cref="SkillNodeLaunched.Publication"/>, so an old history takes no new step.
/// </summary>
internal sealed partial class GraphAgentLoop
{
    // Null when the walk may go on; else why the node fails.
    private async Task<string?> Published(PrPublication publication, AgentLaunched launched, AgentNodeClosed closed, NodeRunAddress address, NodeAgentRecorder events)
    {
        if (closed.Commit is not { Length: > 0 } commit)
        {
            return "publication: the fix commit can't be read from the run's worktree, so the PR can't be checked for it";
        }

        var ask = publication with { Commit = commit };
        var state = await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.CheckPublicationAsync(ask), _agentRead).ConfigureAwait(true);
        var unchanged = launched.StartHead is { } start ? string.Equals(start, commit, StringComparison.OrdinalIgnoreCase) : closed.EmptyDiff;
        if (unchanged && state.Head is not null)
        {
            // why: with no fix to wait for, only a head somebody else moved is worth reading again
            return string.Equals(state.Head, commit, StringComparison.OrdinalIgnoreCase)
                ? string.Create(CultureInfo.InvariantCulture, $"no change: address-review made no commit and PR #{ask.Number} is still at {commit}, so it is not reviewed again (fix: decide the open findings, or push a fix and run again)")
                : null;
        }

        if (state.Holds)
        {
            return null;
        }

        await Announce(wait: null).ConfigureAwait(true);   // the session is closed: there is nothing to take over
        events.DeadlineAt(deadline: null);   // the node's timeout was for the session; publication is waited for until the run is cancelled
        await events.Record(NodeAgentStates.WaitingOnYou, string.Create(CultureInfo.InvariantCulture,
            $"publication of {commit} from branch {address.WorkBranch} to PR #{ask.Number} (its head is {state.Head ?? "unreadable"}; if the push was refused or failed, push that branch to the PR's branch)")).ConfigureAwait(true);
        _ = await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.AwaitPublicationAsync(ask), WatchOptions(Workflow.CancellationToken)).ConfigureAwait(true);
        return null;
    }
}
