using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// What the run rows say before a red pull request wakes its card's agent (issue 5979): whether an earlier run already acted on this commit, whether another event run works on the pull request, and
/// whether a run of the card is on its checks or at a step that only reads the code. Only the rows count, never the node's config.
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
    /// <returns>Why nobody is woken now, or null; and whether the card has an open run.</returns>
    internal async ValueTask<Result<(BoardWakeBusy? Busy, bool CardRun)>> Read(BoardWakeAsk ask, BoardCardId card, CancellationToken cancellationToken)
    {
        var self = await runs.Get(ask.Run, cancellationToken).ConfigureAwait(false);
        if (self.IsError)
        {
            return self.Error;
        }

        // why: the previous run records its wake and finishes outside the card lock. Read open runs first so a run that just disappeared has already published its wake.
        var open = await runs.InFlight(cancellationToken).ConfigureAwait(false);
        if (open.IsError)
        {
            return open.Error;
        }

        var acted = await Acted(ask, self.Value, cancellationToken).ConfigureAwait(false);
        if (acted.IsError || acted.Value)
        {
            return acted.IsError ? acted.Error : (new BoardWakeBusy("an earlier run already acted on this commit", AskAgain: false), false);
        }

        var others = open.Value.Where(r => r.Id != ask.Run && string.Equals(r.Mode, WorkflowRunMode.Live, StringComparison.Ordinal)).ToList();
        var working = await SamePull(ask, self.Value, others.FindAll(r => IsAbout(r, ask)), cancellationToken).ConfigureAwait(false);
        if (working.IsError || working.Value is not null)
        {
            return working.IsError ? working.Error : (working.Value, false);
        }

        return await CardRuns(others.FindAll(r => CardBoundRun.CardOf(r.Trigger) == card), cancellationToken).ConfigureAwait(false);
    }

    // The other open runs an event of the pull request started.
    // why: two runs of this workflow that both ask see each other. The older one gives way and ends, and the newer one waits for that, so exactly one of them wakes somebody, for the newest commit
    private async ValueTask<Result<BoardWakeBusy?>> SamePull(BoardWakeAsk ask, WorkflowRun self, List<WorkflowRun> about, CancellationToken cancellationToken)
    {
        var same = about.FindAll(r => r.WorkflowId == self.WorkflowId);
        foreach (var run in same)
        {
            var woke = await WokeSomebody(run, ask.Node, key: null, cancellationToken).ConfigureAwait(false);
            if (woke.IsError || woke.Value)
            {
                return woke.IsError ? woke.Error : new BoardWakeBusy($"the run {run.Id.Value} already works on this pull request", AskAgain: false);
            }
        }

        if (same.Find(r => IsNewer(r, self)) is { } newer)
        {
            return new BoardWakeBusy($"the newer run {newer.Id.Value} asks for this pull request", AskAgain: false);
        }

        return about.Count > 0
            ? new BoardWakeBusy($"the run {about[0].Id.Value} is still open for this pull request", AskAgain: true)
            : Results.Success<BoardWakeBusy?>(value: null);
    }

    private async ValueTask<Result<(BoardWakeBusy? Busy, bool CardRun)>> CardRuns(List<WorkflowRun> bound, CancellationToken cancellationToken)
    {
        BoardWakeBusy? reads = null;
        foreach (var run in bound)
        {
            var steps = await RunningSteps(run, cancellationToken).ConfigureAwait(false);
            if (steps.IsError)
            {
                return steps.Error;
            }

            if (steps.Value.Exists(IsOnChecks))
            {
                return (new BoardWakeBusy($"the card's run {run.Id.Value} already works on the checks", AskAgain: false), true);
            }

            if (steps.Value.Exists(OnlyReads))
            {
                reads = new BoardWakeBusy($"the agent of the card's run {run.Id.Value} only reads the code now", AskAgain: true);
            }
        }

        return (reads, bound.Count > 0);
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
            var woke = await WokeSomebody(run, ask.Node, ask.Conflict ? ask.EventKey : null, cancellationToken).ConfigureAwait(false);
            if (woke.IsError || woke.Value)
            {
                return woke;
            }
        }

        return false;
    }

    private async ValueTask<Result<bool>> WokeSomebody(WorkflowRun run, NodeId wake, string? key, CancellationToken cancellationToken)
    {
        var nodes = await runs.NodeRuns(run.Id, cancellationToken).ConfigureAwait(false);
        return nodes.IsError ? nodes.Error : nodes.Value.Any(n => n.NodeId == wake && Woke(n.Output, key));
    }

    // why: a key is given for a conflict, whose base may have moved since that run
    private static bool Woke(string? output, string? key) =>
        JsonObjects.TryParse(output) is { } parsed && JsonObjects.Text(parsed, BoardCardWakeBlock.OutcomeField) is { } outcome
        && !string.Equals(outcome, BoardCardWakeBlock.Name(BoardWakeBranch.Skip), StringComparison.Ordinal)
        && (key is null || string.Equals(JsonObjects.Text(parsed, BoardCardWakeBlock.EventKeyField), key, StringComparison.Ordinal));

    private async ValueTask<Result<List<GraphNode>>> RunningSteps(WorkflowRun run, CancellationToken cancellationToken)
    {
        var revision = await workflows.GetRevision(run.WorkflowId, run.Revision, cancellationToken).ConfigureAwait(false);
        var nodes = await runs.NodeRuns(run.Id, cancellationToken).ConfigureAwait(false);
        if (revision.IsError || nodes.IsError)
        {
            return revision.IsError ? revision.Error : nodes.Error;
        }

        var running = nodes.Value.Where(static n => n.Status is NodeRunStatus.Running or NodeRunStatus.Waiting).Select(static n => n.NodeId).ToHashSet();
        return revision.Value.Spec.Nodes.Where(n => running.Contains(n.Id)).ToList();
    }

    // a pull request's champion step, or its wait for the checks
    private static bool IsOnChecks(GraphNode node) =>
        string.Equals(node.Type, PrWaitBlock.TypeName, StringComparison.Ordinal)
        || string.Equals(SkillOf(node), ChampionSkill, StringComparison.Ordinal);

    // why: a reviewer or an investigator told to push would change the code it judges, and the commit would count as told
    private static bool OnlyReads(GraphNode node) => SkillOf(node) is { } skill
        && (string.Equals(skill, "review", StringComparison.Ordinal) || string.Equals(skill, "root-cause", StringComparison.Ordinal));

    private static string? SkillOf(GraphNode node) => string.Equals(node.Type, "run_skill", StringComparison.Ordinal) ? JsonObjects.Text(node.Config, "skill") : null;

    // a poll writes the event's fields at the top of the trigger, and a re-run keeps them there
    private static bool IsAbout(WorkflowRun run, BoardWakeAsk ask) =>
        JsonObjects.TryParse(run.Trigger) is { } trigger
        && JsonObjects.Text(trigger, "repo") is { } repo
        && trigger["number"] is JsonValue value && value.TryGetValue<long>(out var number)
        && string.Equals(string.Create(CultureInfo.InvariantCulture, $"{repo}#{number}"), ask.Pr, StringComparison.OrdinalIgnoreCase);

    private static bool IsSameCommit(WorkflowRun run, BoardWakeAsk ask) =>
        JsonObjects.TryParse(run.Trigger) is { } trigger && string.Equals(JsonObjects.Text(trigger, "headSha"), ask.HeadSha, StringComparison.OrdinalIgnoreCase);

    private static bool IsNewer(WorkflowRun other, WorkflowRun self) =>
        other.StartedAt > self.StartedAt
        || (other.StartedAt == self.StartedAt && string.CompareOrdinal(other.Id.Value, self.Id.Value) > 0);
}
