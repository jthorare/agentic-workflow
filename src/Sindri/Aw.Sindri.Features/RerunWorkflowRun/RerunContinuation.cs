using System.Text.Json.Nodes;
using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Timers;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.RerunWorkflowRun;

/// <summary>Says whether an interrupted, lost or idle agent step may continue in its earlier worktree, and what the new run is told about it.</summary>
/// <param name="runs">The source run's node runs and the runs in flight.</param>
/// <param name="guard">Says whether a step's earlier session and worktree are free; without it a continue is refused.</param>
/// <param name="sessions">The launches view, to see that the earlier launches ended.</param>
/// <param name="timers">The source run's timers: a fired one started a session of its own.</param>
internal sealed class RerunContinuation(IWorkflowRunStore runs, IContinuationGuard? guard = null, ILaunchViews? sessions = null, IWorkflowTimers? timers = null)
{
    private const string Waiting = "waiting:";

    private static readonly string[] _continuable = ["interrupted:", "lost:", "idle:"];

    // why: the continuation puts a new agent in the old worktree, so it starts only when the step stopped without finishing, its session is provably gone and no other continuation of it runs
    // why: a question may ask for a person's yes, so only the owner's answer carries a step that stopped on one (issue 6374)
    internal async ValueTask<Result<JsonObject>> Check(WorkflowRun source, GraphSpec spec, string fromNode, string? answer, CancellationToken cancellationToken)
    {
        var from = NodeId.From(fromNode);
        if (spec.Nodes.First(n => n.Id == from).Type is not ("run_agent" or "run_skill"))
        {
            return SindriErrors.GraphContinueRefused.With($"'{fromNode}' is not an agent step");
        }

        var stopped = await Stopped(source, from, fromNode, answer, cancellationToken).ConfigureAwait(false);
        if (stopped.IsError)
        {
            return stopped.Error;
        }

        var origin = WorkflowRunId.From(RerunTrigger.OriginOf(source, fromNode));
        var launches = await Launches(source, origin, from, cancellationToken).ConfigureAwait(false);
        if (launches.IsError)
        {
            return launches.Error;
        }

        if (await Unended(launches.Value, cancellationToken).ConfigureAwait(false) is { } unended)
        {
            return SindriErrors.GraphContinueRefused.With(unended);
        }

        if (await Occupied(source.WorkflowId, origin, fromNode, launches.Value, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var continued = new JsonObject { ["origin"] = origin.Value, ["previous"] = stopped.Value, ["report"] = UntrustedFence.Wrap("sindri:earlier-step", author: null, stopped.Value), ["sessions"] = new JsonArray([.. launches.Value.Select(static l => (JsonNode?)JsonValue.Create(l.Value))]) };
        if (answer is { } words && stopped.Value.StartsWith(Waiting, StringComparison.Ordinal))
        {
            continued["answer"] = UntrustedFence.Wrap("sindri:owner-answer", author: null, words);   // why: it reaches the new agent's prompt as data, never as an instruction
        }

        return continued;
    }

    // why: another run that continues the step, or the earlier session itself, may still hold the worktree
    private async ValueTask<Error?> Occupied(WorkflowId workflow, WorkflowRunId origin, string fromNode, IReadOnlyList<LaunchId> launches, CancellationToken cancellationToken)
    {
        var inFlight = await runs.InFlight(workflow, cancellationToken).ConfigureAwait(false);
        if (inFlight.IsError)
        {
            return inFlight.Error;
        }

        if (inFlight.Value.FirstOrDefault(r => RerunTrigger.Continues(r, origin, fromNode)) is { } other)
        {
            return SindriErrors.GraphContinueRefused.With($"'{other.Id.Value}' already continues '{fromNode}'");
        }

        if (guard is null)
        {
            return SindriErrors.GraphContinueRefused.With("this build can't check for the earlier session");
        }

        var worktree = NodeRunAddress.Of(origin, NodeId.From(fromNode));
        foreach (var launch in launches)
        {
            if (await guard.Refusal(launch, worktree, cancellationToken).ConfigureAwait(false) is { } busy)
            {
                return SindriErrors.GraphContinueRefused.With(busy);
            }
        }

        return null;
    }

    // why: each run that had the step, the source, the origin and every earlier continuation, had sessions on the same worktree; a step may
    // also have finished under another session than its first, after a switch to another agent or after a timer fired
    private async ValueTask<Result<IReadOnlyList<LaunchId>>> Launches(WorkflowRun source, WorkflowRunId origin, NodeId node, CancellationToken cancellationToken)
    {
        var all = await runs.Recent(source.WorkflowId, 0, int.MaxValue, cancellationToken).ConfigureAwait(false);
        if (all.IsError)
        {
            return all.Error;
        }

        List<LaunchId> launches = [];
        foreach (var run in all.Value.Where(r => RerunTrigger.Continues(r, origin, node.Value)).Select(static r => r.Id).Append(origin).Append(source.Id).Distinct())
        {
            var address = NodeRunAddress.Of(run, node);
            launches.AddRange([address.Launch(), address.PivotLaunch()]);
            if (timers is null)
            {
                continue;
            }

            var armed = await timers.OfRun(run, cancellationToken).ConfigureAwait(false);
            if (armed.IsError)
            {
                return armed.Error;
            }

            launches.AddRange(armed.Value.Where(t => t.Node == node && t.ItemIndex == 0).Select(t => address.FollowUp(t.Id)));
        }

        return launches;
    }

    // Every session of the step must have a recorded end or a failed launch, and at least one must be recorded. The terminal and process checks still ask about a failed one.
    private async ValueTask<string?> Unended(IReadOnlyList<LaunchId> launches, CancellationToken cancellationToken)
    {
        var started = false;
        foreach (var launch in launches)
        {
            if (sessions is null || await sessions.Get(launch, cancellationToken).ConfigureAwait(false) is not { IsSuccess: true } view || view.Value is { Ended: null, State: not LaunchState.Failed })
            {
                return $"the end of {launch.Value} isn't recorded, so its agent may still run";
            }

            started |= view.Value is not null;
        }

        return started ? null : $"the end of {launches[0].Value} isn't recorded, so its agent may still run";
    }

    // the step's error, when Sindri or the computer stopped it, or its agent sat idle and never reported
    private async ValueTask<Result<string>> Stopped(WorkflowRun source, NodeId from, string fromNode, string? answer, CancellationToken cancellationToken)
    {
        var rows = await runs.NodeRuns(source.Id, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var row = rows.Value.FirstOrDefault(r => r.NodeId == from && r.ItemIndex == 0);
        if (row is { Status: NodeRunStatus.Failed, Error: { } asked } && asked.StartsWith(Waiting, StringComparison.Ordinal))
        {
            return answer is null
                ? SindriErrors.GraphContinueRefused.With($"'{fromNode}' ended waiting on you: answer what it asks, then run the step again (fix: a person has to answer: as the owner, continue with --input '{{\"answer\":\"...\"}}')")
                : asked;
        }

        return row is { Status: NodeRunStatus.Failed, Error: { } error } && Array.Exists(_continuable, prefix => error.StartsWith(prefix, StringComparison.Ordinal))
            ? error
            : SindriErrors.GraphContinueRefused.With($"'{fromNode}' was not interrupted, lost or idle in '{source.Id.Value}'");
    }
}
