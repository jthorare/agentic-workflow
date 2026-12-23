using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// What the run rows say before a red pull request wakes its card's agent (issue 5979): whether an earlier run already acted on this commit, whether another event run works on the pull request, and
/// whether a run of the card is on its checks. Only the rows count, never the node's config.
/// </summary>
/// <param name="runs">The run rows.</param>
/// <param name="workflows">The revisions, for the type of a running node.</param>
internal sealed class BoardWakeRuns(IWorkflowRunStore runs, IWorkflowStore workflows)
{
    // why: the skill a stage runs to get a pull request's checks green, and the one 'event-pr-ci-failed' starts
    private const string ChampionSkill = "pr-champion";
    private const int Looked = 100;   // the workflow's newest runs that are searched for the same commit

    /// <summary>Reads the runs.</summary>
    /// <param name="ask">The pull request and the run that asks.</param>
    /// <param name="card">The pull request's card.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Why nobody has to be woken, or null; and whether the card has an open run.</returns>
    internal async ValueTask<Result<(string? Skip, bool CardRun)>> Read(BoardWakeAsk ask, BoardCardId card, CancellationToken cancellationToken)
    {
        var self = await runs.Get(ask.Run, cancellationToken).ConfigureAwait(false);
        if (self.IsError)
        {
            return self.Error;
        }

        var acted = await Acted(ask, self.Value, cancellationToken).ConfigureAwait(false);
        if (acted.IsError || acted.Value)
        {
            return acted.IsError ? acted.Error : ("an earlier run already acted on this commit", false);
        }

        var open = await runs.InFlight(cancellationToken).ConfigureAwait(false);
        if (open.IsError)
        {
            return open.Error;
        }

        var others = open.Value.Where(r => r.Id != ask.Run && string.Equals(r.Mode, WorkflowRunMode.Live, StringComparison.Ordinal)).ToList();
        if (others.Find(r => IsAbout(r, ask) && GoesFirst(r, self.Value)) is { } working)
        {
            return ($"the run {working.Id.Value} already works on this pull request", false);
        }

        return await CardRuns([.. others.Where(r => CardBoundRun.CardOf(r.Trigger) == card)], cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<(string? Skip, bool CardRun)>> CardRuns(List<WorkflowRun> bound, CancellationToken cancellationToken)
    {
        foreach (var run in bound)
        {
            var onChecks = await OnChecks(run, cancellationToken).ConfigureAwait(false);
            if (onChecks.IsError || onChecks.Value)
            {
                return onChecks.IsError ? onChecks.Error : ($"the card's run {run.Id.Value} already works on the checks", true);
            }
        }

        return ((string?)null, bound.Count > 0);
    }

    // an earlier run of this workflow, for the same commit, whose node told an agent or had one started
    private async ValueTask<Result<bool>> Acted(BoardWakeAsk ask, WorkflowRun self, CancellationToken cancellationToken)
    {
        var recent = await runs.Recent(self.WorkflowId, offset: 0, Looked, cancellationToken).ConfigureAwait(false);
        if (recent.IsError)
        {
            return recent.Error;
        }

        foreach (var run in recent.Value.Where(r => r.Id != ask.Run && IsAbout(r, ask) && IsSameCommit(r, ask)))
        {
            var nodes = await runs.NodeRuns(run.Id, cancellationToken).ConfigureAwait(false);
            if (nodes.IsError)
            {
                return nodes.Error;
            }

            if (nodes.Value.Any(n => n.NodeId == ask.Node && Woke(n.Output)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Woke(string? output) =>
        JsonObjects.TryParse(output) is { } parsed && JsonObjects.Text(parsed, BoardCardWakeBlock.OutcomeField) is { } outcome
        && !string.Equals(outcome, BoardCardWakeBlock.Name(BoardWakeBranch.Skip), StringComparison.Ordinal);

    // a pull request's champion step, or its wait for the checks, is running
    private async ValueTask<Result<bool>> OnChecks(WorkflowRun run, CancellationToken cancellationToken)
    {
        var revision = await workflows.GetRevision(run.WorkflowId, run.Revision, cancellationToken).ConfigureAwait(false);
        var nodes = await runs.NodeRuns(run.Id, cancellationToken).ConfigureAwait(false);
        if (revision.IsError || nodes.IsError)
        {
            return revision.IsError ? revision.Error : nodes.Error;
        }

        var running = nodes.Value.Where(static n => n.Status is NodeRunStatus.Running or NodeRunStatus.Waiting).Select(static n => n.NodeId).ToHashSet();
        return revision.Value.Spec.Nodes.Any(n => running.Contains(n.Id) && IsOnChecks(n));
    }

    private static bool IsOnChecks(GraphNode node) =>
        string.Equals(node.Type, PrWaitBlock.TypeName, StringComparison.Ordinal)
        || (string.Equals(node.Type, "run_skill", StringComparison.Ordinal) && string.Equals(JsonObjects.Text(node.Config, "skill"), ChampionSkill, StringComparison.Ordinal));

    // a poll writes the event's fields at the top of the trigger, and a re-run keeps them there
    private static bool IsAbout(WorkflowRun run, BoardWakeAsk ask) =>
        JsonObjects.TryParse(run.Trigger) is { } trigger
        && JsonObjects.Text(trigger, "repo") is { } repo
        && trigger["number"] is JsonValue value && value.TryGetValue<long>(out var number)
        && string.Equals(string.Create(CultureInfo.InvariantCulture, $"{repo}#{number}"), ask.Pr, StringComparison.OrdinalIgnoreCase);

    private static bool IsSameCommit(WorkflowRun run, BoardWakeAsk ask) =>
        JsonObjects.TryParse(run.Trigger) is { } trigger && string.Equals(JsonObjects.Text(trigger, "headSha"), ask.HeadSha, StringComparison.OrdinalIgnoreCase);

    // why: two runs of this workflow for one pull request both see each other, so the one that started first goes on; a run of another workflow never looks here, so it always counts
    private static bool GoesFirst(WorkflowRun other, WorkflowRun self) =>
        other.WorkflowId != self.WorkflowId
        || other.StartedAt < self.StartedAt
        || (other.StartedAt == self.StartedAt && string.CompareOrdinal(other.Id.Value, self.Id.Value) < 0);
}
