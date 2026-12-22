using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Loops;
using Aw.Sindri.Core.Graph.Rerun;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Skills;

namespace Aw.Sindri.Features.RerunWorkflowRun;

/// <summary>
/// Re-runs an ended run from one step (Workflows page spec §7.3, P7): a new run of the source run's revision that takes the stored node runs of every step the chosen step does not feed,
/// runs the chosen step and everything after it again, and carries the source run's id in its trigger. Refuses an unknown run (SND-GRAPH-101), a deleted workflow (SND-GRAPH-008),
/// a step the revision lacks or a loop body step (SND-GRAPH-001), a run that has not ended (SND-GRAPH-125), a step before the chosen one that did not succeed (SND-GRAPH-126),
/// a step whose every parent was skipped on a branch nobody took (SND-GRAPH-127), an output the store cut at 64 KB (SND-GRAPH-108) and an input that is not a JSON object (SND-GRAPH-106).
/// The new run keeps the source run's mode: a test run's re-run is a test run with the same test options. A session may not re-run a test that ran the model or agents (SND-AUTH-002).
/// </summary>
/// <param name="workflows">The workflows and their revisions.</param>
/// <param name="runs">The source run and its node runs; the next occurrence comes from them.</param>
/// <param name="starter">Starts or queues the new run and stores the restored node runs before its walk.</param>
/// <param name="callers">Who asks; a session may not re-run a draft or a pushing 'run_skill' workflow (#4915). Null in a test with no caller.</param>
/// <param name="skills">The loaded skill blocks, to tell which push; null for none.</param>
/// <param name="guard">Says whether a step's earlier session and worktree are free; without it a continue is refused.</param>
/// <param name="sessions">The launches view, to see that the earlier launch ended.</param>
/// <param name="launches">Which run launched the asking session, for the board card the new run takes. Null in a test with no caller.</param>
internal sealed class RerunWorkflowRunService(IWorkflowStore workflows, IWorkflowRunStore runs, IGraphRunStarter starter, ICallerContextAccessor? callers = null, ISkillBlocks? skills = null, IGraphLaunchRuns? launches = null, IContinuationGuard? guard = null, ILaunchViews? sessions = null) : IService<RerunWorkflowRunRequest, RerunWorkflowRunResponse>
{
    private const int Attempts = 50;

    // one continuation is checked and started at a time, or two calls could both see the step free and put two agents in one worktree
    private static readonly SemaphoreSlim _continuing = new(1, 1);

    public async ValueTask<Result<RerunWorkflowRunResponse>> Handle(RerunWorkflowRunRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = Input(request.Input);
        var source = input.IsError ? input.Error : await runs.Get(request.Run, cancellationToken).ConfigureAwait(false);
        if (source.IsError)
        {
            return source.Error;
        }

        if (source.Value.Status is WorkflowRunStatus.Queued or WorkflowRunStatus.Running or WorkflowRunStatus.Waiting)
        {
            return SindriErrors.GraphRerunNotEnded.With($"'{request.Run.Value}' is {source.Value.Status}; wait for it to end or cancel it first");
        }

        var plan = await Prepare(source.Value, request.FromNode, request.Continue, cancellationToken).ConfigureAwait(false);
        if (plan.IsError)
        {
            return plan.Error;
        }

        if (!request.Continue)
        {
            return await Start(request, source.Value, plan.Value, input.Value, continued: null, cancellationToken).ConfigureAwait(false);
        }

        await _continuing.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var continued = await Continuation(source.Value, plan.Value, request.FromNode, cancellationToken).ConfigureAwait(false);
            return continued.IsError ? continued.Error : await Start(request, source.Value, plan.Value, input.Value, continued.Value, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _continuing.Release();
        }
    }

    // why: the continuation puts a new agent in the old worktree, so it starts only when the step stopped from outside, its session is provably gone and no other continuation of it runs
    private async ValueTask<Result<JsonObject>> Continuation(WorkflowRun source, Plan plan, string fromNode, CancellationToken cancellationToken)
    {
        var from = NodeId.From(fromNode);
        if (plan.Spec.Nodes.First(n => n.Id == from).Type is not ("run_agent" or "run_skill"))
        {
            return SindriErrors.GraphContinueRefused.With($"'{fromNode}' is not an agent step");
        }

        var rows = await runs.NodeRuns(source.Id, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var row = rows.Value.FirstOrDefault(r => r.NodeId == from && r.ItemIndex == 0);
        if (row is not { Status: NodeRunStatus.Failed, Error: { } error } || !(error.StartsWith("interrupted:", StringComparison.Ordinal) || error.StartsWith("lost:", StringComparison.Ordinal)))
        {
            return SindriErrors.GraphContinueRefused.With($"'{fromNode}' was not interrupted or lost in '{source.Id.Value}'");
        }

        var launch = NodeRunAddress.Of(source.Id, from).Launch();
        if (sessions is null || await sessions.Get(launch, cancellationToken).ConfigureAwait(false) is not { IsSuccess: true } view || view.Value?.Ended is null)
        {
            return SindriErrors.GraphContinueRefused.With($"the end of {launch.Value} isn't recorded, so its agent may still run");
        }

        var origin = WorkflowRunId.From(RerunTrigger.OriginOf(source, fromNode));
        var inFlight = await runs.InFlight(source.WorkflowId, cancellationToken).ConfigureAwait(false);
        if (inFlight.IsError)
        {
            return inFlight.Error;
        }

        if (inFlight.Value.FirstOrDefault(r => RerunTrigger.Continues(r, origin, fromNode)) is { } other)
        {
            return SindriErrors.GraphContinueRefused.With($"'{other.Id.Value}' already continues '{fromNode}'");
        }

        var busy = guard is null ? "this build can't check for the earlier session" : await guard.Refusal(launch, NodeRunAddress.Of(origin, from), cancellationToken).ConfigureAwait(false);
        return busy is null
            ? new JsonObject { ["origin"] = origin.Value, ["previous"] = error }
            : SindriErrors.GraphContinueRefused.With(busy);
    }

    private async ValueTask<Result<Plan>> Prepare(WorkflowRun source, string fromNode, bool continuing, CancellationToken cancellationToken)
    {
        var listed = await workflows.List(includeArchived: false, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        if (listed.Value.FirstOrDefault(r => r.Id == source.WorkflowId) is not { } record)
        {
            return SindriErrors.GraphNotFound.With("the run's workflow was deleted; its runs open read-only");
        }

        var revision = await workflows.GetRevision(source.WorkflowId, source.Revision, cancellationToken).ConfigureAwait(false);
        if (revision.IsError)
        {
            return revision.Error;
        }

        var rows = await runs.NodeRuns(source.Id, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var spec = revision.Value.Spec;
        if (!NodeId.TryFrom(fromNode, out var from) || spec.Nodes.All(n => n.Id != from))
        {
            return SindriErrors.GraphInvalid.With($"revision {source.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture)} has no step '{fromNode}'");
        }

        var restored = RerunPlan.Restored(spec, from, rows.Value);
        var refused = TestRefusal(source) ?? (continuing ? null : SkillRefusal(spec, record.ActiveRevision != source.Revision)) ?? Refusal(spec, from, restored, rows.Value);
        return refused is { } error ? error : Split(record, spec, from, restored, rows.Value);
    }

    // why: a step inside a for_each body runs once per item; restoring the loop's own row and then running one body step alone would skip the loop. The owner re-runs from the for_each step.
    private static Error? LoopRefusal(GraphSpec spec, NodeId from)
    {
        foreach (var node in spec.Nodes.Where(static n => string.Equals(n.Type, LoopBody.ForEachType, StringComparison.Ordinal)))
        {
            if (LoopBody.Find(spec, node.Id) is { IsSuccess: true } loop && loop.Value.PerItem.Any(n => n.Id == from))
            {
                return SindriErrors.GraphInvalid.With($"'{from.Value}' runs once per item of '{node.Id.Value}'; re-run from '{node.Id.Value}' instead");
            }
        }

        return null;
    }

    // why: a step before the chosen one is taken from the source run; one that failed, never ran, or was skipped only because the walk halted is not, so the chosen step would read nothing
    private static Error? UpstreamRefusal(GraphSpec spec, NodeId from, IReadOnlyList<NodeId> restored)
    {
        var missing = RerunPlan.Before(spec, from).Where(n => !restored.Contains(n)).Take(1).ToList();
        return missing.Count == 0
            ? null
            : SindriErrors.GraphRerunUpstreamNotDone.With($"'{missing[0].Value}' comes before '{from.Value}' and did not succeed in that run; re-run from '{missing[0].Value}' instead");
    }

    // why: the walk opens the edge from a restored step into the chosen one, but a parent skipped on a dead branch has no output, so '{{p.*}}' in the chosen step would resolve empty. One parent that ran is enough.
    private static Error? BranchRefusal(GraphSpec spec, NodeId from, IReadOnlyList<NodeRun> rows)
    {
        var parents = spec.Edges.Where(e => e.To == from).Select(static e => e.From).Distinct().ToList();
        if (parents.Count == 0 || parents.Exists(p => rows.Any(r => r.NodeId == p && r.Status == NodeRunStatus.Succeeded)))
        {
            return null;
        }

        // why: the way out is the skipped step whose own parent ran: re-running from it opens that edge on purpose and runs the branch down to the chosen step (#4495)
        var instead = FirstSkippedWithParentThatRan(spec, parents, rows);
        return instead is { } step
            ? SindriErrors.GraphRerunBranchNotTaken.With($"'{step.Value}' was skipped in that run, because the branch to it was not taken, so '{from.Value}' would run with nothing from it; re-run from '{step.Value}' instead, which runs that branch on purpose")
            : SindriErrors.GraphRerunBranchNotTaken.With($"'{parents[0].Value}' was skipped in that run, because the branch to it was not taken, so '{from.Value}' would run with nothing from it; re-run from a step on the branch that ran");
    }

    // Climbs from the chosen step's parents through steps that did not succeed; the one step with a parent that succeeded is where to re-run from. Null when there is none or more than one.
    private static NodeId? FirstSkippedWithParentThatRan(GraphSpec spec, IReadOnlyList<NodeId> parents, IReadOnlyList<NodeRun> rows)
    {
        var ran = rows.Where(static r => r.Status == NodeRunStatus.Succeeded).Select(static r => r.NodeId).ToHashSet();
        var (seen, queue, found) = (new HashSet<NodeId>(), new Queue<NodeId>(parents), new List<NodeId>());
        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            if (ran.Contains(node) || !seen.Add(node))
            {
                continue;
            }

            var above = spec.Edges.Where(e => e.To == node).Select(static e => e.From).Distinct().ToList();
            if (above.Exists(ran.Contains))
            {
                found.Add(node);
            }
            else
            {
                above.ForEach(queue.Enqueue);
            }
        }

        return found.Count == 1 ? found[0] : null;
    }

    private static Result<Plan> Split(WorkflowRecord record, GraphSpec spec, NodeId from, IReadOnlyList<NodeId> restored, IReadOnlyList<NodeRun> rows)
    {
        var cut = rows.FirstOrDefault(r => restored.Contains(r.NodeId) && r.Truncated);
        if (cut is not null)
        {
            return SindriErrors.GraphOutputTruncated.With(CutAdvice(spec, from, cut.NodeId));
        }

        return new Plan(record, spec, restored, [.. spec.Nodes.Select(static n => n.Id).Where(id => !restored.Contains(id))], [.. rows.Where(r => restored.Contains(r.NodeId))]);
    }

    // why: re-running from a cut step restores the chosen step's inputs only when the cut step comes before it; a cut step on a side branch can't be fixed that way, and the advice would run neither
    private static string CutAdvice(GraphSpec spec, NodeId from, NodeId cut)
    {
        var head = $"the output of '{cut.Value}' was cut at 64 KB in that run, so it can't be restored; ";
        return RerunPlan.Before(spec, from).Contains(cut)
            ? head + $"re-run from '{cut.Value}' instead"
            : head + $"'{cut.Value}' does not come before '{from.Value}', so re-running from '{cut.Value}' would not run '{from.Value}'";
    }

    private async ValueTask<Result<RerunWorkflowRunResponse>> Start(RerunWorkflowRunRequest request, WorkflowRun source, Plan plan, JsonObject? input, JsonObject? continued, CancellationToken cancellationToken)
    {
        // why: the live count can't see test runs, so a test re-run numbered there would take the number the next live run needs; it counts in the test band, as every test run does.
        var next = string.Equals(source.Mode, WorkflowRunMode.Test, StringComparison.Ordinal)
            ? await runs.NextTestOccurrence(source.WorkflowId, source.Revision, cancellationToken).ConfigureAwait(false)
            : await WorkflowRunNumbers.Next(runs, source.WorkflowId, cancellationToken).ConfigureAwait(false);
        if (next.IsError)
        {
            return next.Error;
        }

        var trigger = await Bound(RerunTrigger.Build(request, source, input, continued), cancellationToken).ConfigureAwait(false);
        if (trigger.IsError)
        {
            return trigger.Error;
        }

        var concurrency = Concurrency(plan.Spec.Concurrency);
        var occurrence = next.Value;
        // why: manual runs and re-runs share one count (WorkflowRunNumbers), but two starts at once read the same number (hashed connection and call runs start at 100,000,000 and never hold a counted one, so only that race takes it); the starter refuses a used id with SND-GRAPH-100 and the next number is tried.
        for (var attempt = 0; attempt < Attempts; attempt++, occurrence++)
        {
            var id = WorkflowRunId.Of(plan.Record.Slug, source.Revision, occurrence);
            var restored = plan.Rows.Select(r => r with { RunId = id }).ToList();
            // why: a re-run keeps the source run's mode and test options, so re-running a test never makes a live run that launches agents and pushes (#5218).
            var start = new GraphStartRequest(source.WorkflowId, plan.Record.Slug, source.Revision, occurrence, trigger.Value, concurrency, source.Mode, restored, source.TestOptions);
            var started = await starter.Start(start, cancellationToken).ConfigureAwait(false);
            if (started.IsSuccess)
            {
                return Answer(started.Value, request.Run, plan);
            }

            if (started.Error.Code != SindriErrors.GraphRunIdTaken.Code)
            {
                return started.Error;
            }
        }

        return SindriErrors.GraphRunIdTaken.With("no free run number after 50 tries");
    }

    // why: a session of a card-bound run takes that card (boards spec REQ-9), so it cannot re-run a run bound to another card; the owner, the Mate and an unbound session keep the source run's card.
    private async ValueTask<Result<string>> Bound(JsonObject trigger, CancellationToken cancellationToken)
    {
        var json = trigger.ToJsonString();
        if (launches is null || callers?.Current is not { IsMate: false, Launch: { } launch })
        {
            return json;
        }

        var launching = await launches.RunOf(launch, cancellationToken).ConfigureAwait(false);
        if (launching.IsError || launching.Value is not { } run)
        {
            return launching.IsError ? launching.Error : json;
        }

        var parent = await runs.Get(run, cancellationToken).ConfigureAwait(false);
        return parent.IsError ? parent.Error : ApplySessionCard(trigger, json, parent.Value);
    }

    private static Result<string> ApplySessionCard(JsonObject trigger, string json, WorkflowRun parent)
    {
        if (CardBoundRun.CardOf(parent.Trigger) is { } own && CardBoundRun.CardOf(json) is { } asked && asked != own)
        {
            return SindriErrors.CardHandsOff.With($"This session belongs to the card {own.Value} and cannot re-run a run of another card ({asked.Value}).");
        }

        CardBoundRun.Inherit(trigger, parent);
        return trigger.ToJsonString();
    }

    private static Result<JsonObject?> Input(string? text)
    {
        if (text is null)
        {
            return (JsonObject?)null;
        }

        try
        {
            return JsonNode.Parse(text) is JsonObject input ? input : SindriErrors.GraphBadPayload.With("the input is valid JSON but not an object");
        }
        catch (JsonException e)
        {
            return SindriErrors.GraphBadPayload.With($"the input is not valid JSON: {e.Message}");
        }
    }

    private static Result<RerunWorkflowRunResponse> Answer(GraphStart start, WorkflowRunId source, Plan plan) => start.Kind switch
    {
        GraphStartKind.Started => new RerunWorkflowRunResponse(start.RunId, "started", source, Names(plan.Restored), Names(plan.Again)),
        GraphStartKind.Queued => new RerunWorkflowRunResponse(start.RunId, "queued", source, Names(plan.Restored), Names(plan.Again)),
        GraphStartKind.Skipped => new RerunWorkflowRunResponse(start.RunId, "skipped", source, [], []),
        _ => throw new ArgumentOutOfRangeException(nameof(start)),
    };

    private static List<string> Names(IReadOnlyList<NodeId> ids) => [.. ids.Select(static i => i.Value)];

    private static GraphConcurrency Concurrency(string? mode) => mode switch
    {
        "queue" => GraphConcurrency.Queue,
        "unlimited" => GraphConcurrency.Unlimited,
        _ => GraphConcurrency.OnePerWorkflow,
    };

    private sealed record Plan(WorkflowRecord Record, GraphSpec Spec, IReadOnlyList<NodeId> Restored, IReadOnlyList<NodeId> Again, IReadOnlyList<NodeRun> Rows);

    private static Error? Refusal(GraphSpec spec, NodeId from, IReadOnlyList<NodeId> restored, IReadOnlyList<NodeRun> rows) =>
        LoopRefusal(spec, from) ?? UpstreamRefusal(spec, from, restored) ?? BranchRefusal(spec, from, rows);

    // why: the re-run keeps the test options, so a session re-running the owner's test would start the model or agents that the test route refuses it (#5218)
    private Error? TestRefusal(WorkflowRun source) =>
        callers?.Current is { Class: CallerClass.Session, IsMate: false }
        && string.Equals(source.Mode, WorkflowRunMode.Test, StringComparison.Ordinal)
        && !string.Equals(TestedMode.Of(source.TestOptions), TestedMode.Fenced, StringComparison.Ordinal)
            ? SindriErrors.AuthRefused.With("That test ran the model or agents, so its re-run spends the owner's usage; a session can re-run a fenced test only (fix: ask the owner to re-run it)")
            : null;

    // why: D7 holds on every start path (#4915): a session (other than the verified Mate) may not re-run a draft or a pushing run_skill workflow
    private Error? SkillRefusal(GraphSpec spec, bool draft) =>
        callers?.Current is { IsMate: true }
            ? null
            : RunSkillStartGuard.Refusal(spec, callers?.Current?.Class, draft, Pushes) is { } reason ? SindriErrors.AuthRefused.With(reason) : null;

    private bool Pushes(string id) => skills?.Loaded.Any(b => string.Equals(b.Manifest.Name, id, StringComparison.Ordinal) && b.Manifest.Pushes) == true;
}
