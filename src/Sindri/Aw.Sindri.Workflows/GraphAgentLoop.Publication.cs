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
    // why: the wait is bounded so a fix that never arrives can't hold a one-at-a-time workflow for good
    private static readonly TimeSpan _publicationCap = TimeSpan.FromMinutes(30);

    private async Task<PublicationEnd> Published(PrPublication publication, AgentLaunched launched, AgentNodeClosed closed, NodeRunAddress address, NodeAgentRecorder events)
    {
        if (closed.Commit is not { Length: > 0 } commit)
        {
            return new(Failure: "publication: the fix commit can't be read from the run's worktree, so the PR can't be checked for it");
        }

        var unchanged = launched.StartHead is { } start ? string.Equals(start, commit, StringComparison.OrdinalIgnoreCase) : closed.EmptyDiff;
        var ask = publication with { Commit = commit, Since = launched.StartHead, Unchanged = unchanged };
        var state = await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.CheckPublicationAsync(ask), _agentRead).ConfigureAwait(true);
        if (!ask.SettledBy(state))
        {
            state = await WaitForPublication(ask, state, address, events).ConfigureAwait(true);
        }

        return PublicationEnd.Of(ask, state);
    }

    private async Task<PrPublicationState> WaitForPublication(PrPublication ask, PrPublicationState state, NodeRunAddress address, NodeAgentRecorder events)
    {
        await Announce(wait: null).ConfigureAwait(true);   // the session is closed: there is nothing to take over
        var until = new DateTimeOffset(Workflow.UtcNow) + _publicationCap;
        events.DeadlineAt(until);
        await events.Record(NodeAgentStates.WaitingOnYou, string.Create(CultureInfo.InvariantCulture,
            $"publication of {ask.Commit} from branch {address.WorkBranch} to PR #{ask.Number} (its head is {state.Head ?? "unreadable"}; if the push was refused or failed, push that branch to the PR's branch)")).ConfigureAwait(true);
        var bounded = ask with { Until = until };
        return await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.AwaitPublicationAsync(bounded), WatchOptions(Workflow.CancellationToken)).ConfigureAwait(true);
    }
}
