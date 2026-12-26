using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Triggers;
using Aw.Sindri.Core.Graph.Validation;

namespace Aw.Sindri.Features.RunWorkflow;

/// <summary>
/// Starts a run of a workflow's active revision by hand: refuses an unknown workflow (SND-GRAPH-008), one with no active revision (SND-GRAPH-105)
/// and a payload that is not a JSON object (SND-GRAPH-106), and a loop (SND-GRAPH-109: the caller's session was launched by a run of this same workflow), then asks <see cref="IGraphRunStarter"/>, which starts, queues or skips by the workflow's concurrency.
/// A request that names a saved revision (#3691) runs that one once instead, and the active revision stays: the workflow must still have an active revision, the named one must exist
/// (SND-GRAPH-008) and pass the activation checks (their findings, SND-GRAPH-002, as activate refuses them). The run's id and row carry the revision it ran.
/// A run an agent session starts takes the board card of the run that launched the session (boards spec REQ-9), so hands-off refuses and cancels it too; when that run can't be read, nothing starts.
/// A request with a <see cref="RunWorkflowRequest.RequestId"/> (workflow_call, issue 6774) starts at most one run per caller and id: the caller's earlier run of the id is answered again, whatever the workflow
/// became since, and another workflow or other inputs under that id are SND-GRAPH-147. Its inputs must be what the revision declares (SND-GRAPH-148), and its trigger keeps the id.
/// </summary>
/// <param name="workflows">The workflows and their revisions.</param>
/// <param name="runs">The runs; the next occurrence comes from their manual runs and re-runs.</param>
/// <param name="starter">Starts, queues or skips the run.</param>
/// <param name="launches">Which run launched a session; the loop guard (SND-GRAPH-109) and the inherited card read it.</param>
/// <param name="callers">The caller; its launch is the session the guard looks up.</param>
/// <param name="clock">The start time a schedule trigger's fields are read from on a hand start.</param>
/// <param name="checker">The activation checks a named revision must pass (#3691).</param>
internal sealed class RunWorkflowService(IWorkflowStore workflows, IWorkflowRunStore runs, IGraphRunStarter starter, IGraphLaunchRuns launches, ICallerContextAccessor callers, TimeProvider clock, IWorkflowChecker checker)
    : IService<RunWorkflowRequest, RunWorkflowResponse>
{
    private const int Page = 200;
    private const string SetupActor = "service:setup";
    private static readonly WorkflowSlug _helloSindri = WorkflowSlug.From("hello-sindri");

    public ValueTask<Result<RunWorkflowResponse>> Handle(RunWorkflowRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.RequestId is { } id
            ? new WorkflowCalls(workflows, runs, launches, callers.Current?.Repo).Once(id, request, () => Run(request, cancellationToken), cancellationToken)
            : Run(request, cancellationToken);
    }

    private async ValueTask<Result<RunWorkflowResponse>> Run(RunWorkflowRequest request, CancellationToken cancellationToken)
    {
        var payload = ManualTrigger.Payload(request.Payload);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var launching = await Launching(request.Slug, cancellationToken).ConfigureAwait(false);
        if (launching.IsError)
        {
            return launching.Error;
        }

        var found = await Find(request.Slug, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var record = found.Value;
        if (record.ActiveRevision is not { } active)
        {
            return SindriErrors.GraphNotActive.With($"'{request.Slug.Value}' has no active revision; activate one first");
        }

        if (await SetupRefusal(record, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var revision = await Revision(record, request.Revision, active, cancellationToken).ConfigureAwait(false);
        if (revision.IsError)
        {
            return revision.Error;
        }

        return await Begin(request, new Picked(record, revision.Value, payload.Value, launching.Value), cancellationToken).ConfigureAwait(false);
    }

    // why: a workflow_call's inputs are checked against the revision that runs, its id is kept in the trigger, and its answer names the node whose output is the result (issue 6774)
    private async ValueTask<Result<RunWorkflowResponse>> Begin(RunWorkflowRequest request, Picked picked, CancellationToken cancellationToken)
    {
        var (record, revision, payload, launching) = picked;
        if (WorkflowCalls.Refusal(request, revision.Spec, payload) is { } wrong)
        {
            return wrong;
        }

        var trigger = ManualTrigger.Build(revision, payload, request.By, clock.GetUtcNow());
        WorkflowCalls.Mark(request, trigger, callers.Current?.Repo);
        var started = await Start(new Trigger(record, revision, trigger, launching), cancellationToken).ConfigureAwait(false);
        return request.RequestId is null || started.IsError ? started : started.Value with { ResultNode = revision.Spec.SingleResult() };
    }

    // The active revision, or the saved one the request names (#3691): one the workflow has, checked as activate checks it. The active revision is not changed.
    private async ValueTask<Result<WorkflowRevision>> Revision(WorkflowRecord record, int? asked, int active, CancellationToken cancellationToken)
    {
        if (asked is { } number && (number < 1 || number > record.LatestRevision))
        {
            return SindriErrors.GraphNotFound.With(string.Create(CultureInfo.InvariantCulture, $"workflow '{record.Slug.Value}' has no revision {number} (its newest is {record.LatestRevision})"));
        }

        var revision = await workflows.GetRevision(record.Id, asked ?? active, cancellationToken).ConfigureAwait(false);
        if (revision.IsError)
        {
            return revision;
        }

        if (StartGuardRefusal(revision.Value.Spec, asked, active) is { } refused)
        {
            return refused;
        }

        if (asked is null)
        {
            return revision;
        }

        var validator = await checker.Validator(cancellationToken).ConfigureAwait(false);
        var result = validator.Validate(revision.Value.Spec, GraphMode.Activate);
        return result.Passed ? revision : SindriErrors.GraphFindings.With(string.Join("; ", result.Blocking.Select(static f => f.ToString())));
    }

    // why: D7, only a person, an agent session or the verified Centralized Mate (never a service) starts a draft with sensitive steps or a workflow with a pushing run_skill / run_agent(allowPush)
    private Error? StartGuardRefusal(GraphSpec spec, int? asked, int active) =>
        callers.Current is { IsMate: true }
            ? null
            : RunSkillStartGuard.Refusal(spec, callers.Current?.Class, draft: asked is not null && asked != active, checker.SkillPushes) is { } reason
                ? SindriErrors.AuthRefused.With(reason)
                : null;

    private async ValueTask<Result<WorkflowRecord>> Find(WorkflowSlug slug, CancellationToken cancellationToken)
    {
        var listed = await workflows.List(includeArchived: false, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        return listed.Value.FirstOrDefault(r => r.Slug == slug) is { } record
            ? record
            : SindriErrors.GraphNotFound.With($"no workflow '{slug.Value}'; list the workflows to see what exists");
    }

    // The 'setup' grant on RunWorkflow is narrow (first-run spec decision 19): 'service:setup' may run only the hello-sindri workflow it made itself, and once. Every other caller is unchanged.
    private async ValueTask<Error?> SetupRefusal(WorkflowRecord record, CancellationToken cancellationToken)
    {
        if (callers.Current is not { Class: CallerClass.Service, Actor: SetupActor })
        {
            return null;
        }

        if (record.Slug != _helloSindri || !string.Equals(record.CreatedBy, SetupActor, StringComparison.Ordinal))
        {
            return SindriErrors.GraphSetupRunRefused.With($"'{record.Slug.Value}' is not the hello-sindri workflow the setup service made");
        }

        // why: the run store has no query by trigger actor, so page through every run of this workflow (a workflow made for one greeting has a handful)
        // The offset advances by the rows a page returned, not by Page: a store may clamp the page size below it. The last page is the empty one.
        var offset = 0;
        while (true)
        {
            var recent = await runs.Recent(record.Id, offset, Page, cancellationToken).ConfigureAwait(false);
            if (recent.IsError)
            {
                return recent.Error;
            }

            if (recent.Value.Any(static r => StartedBySetup(r.Trigger)))
            {
                return SindriErrors.GraphSetupRunRefused.With("the setup service already ran hello-sindri once (fix: sindri wf run hello-sindri)");
            }

            if (recent.Value.Count == 0)
            {
                return null;
            }

            offset += recent.Value.Count;
        }
    }

    private static bool StartedBySetup(string trigger)
    {
        try
        {
            return string.Equals(JsonNode.Parse(trigger)?["by"]?.GetValue<string>(), SetupActor, StringComparison.Ordinal);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)   // boundary: a stored trigger that is not the shape we write
        {
            return false;
        }
    }

    // The run whose agent session asks, or null when no graph run launched the caller (the owner, the Mate, a service, a click launch); a run of this same workflow is refused.
    private async ValueTask<Result<WorkflowRunId?>> Launching(WorkflowSlug slug, CancellationToken cancellationToken)
    {
        if (callers.Current is { IsMate: true } || callers.Current?.Launch is not { } launch)
        {
            return (WorkflowRunId?)null;
        }

        var parent = await launches.RunOf(launch, cancellationToken).ConfigureAwait(false);
        return parent.IsSuccess && WorkflowLoopRule.Decide(parent.Value, slug) is { } loop ? loop : parent;
    }

    private async ValueTask<Result<string>> Json(Trigger trigger, CancellationToken cancellationToken)
    {
        if (trigger.Launching is { } launching)
        {
            var parent = await runs.Get(launching, cancellationToken).ConfigureAwait(false);
            if (parent.IsError)
            {
                return parent.Error;   // why: without that run's row nobody knows whether a hands-off card holds the new run
            }

            if (CardBoundRun.CardOf(parent.Value.Trigger) is { } own && CardBoundRun.CardOf(trigger.Json.ToJsonString()) is { } asked && asked != own)
            {
                return SindriErrors.CardHandsOff.With($"This session belongs to the card {own.Value} and cannot start a run for another card ({asked.Value}).");
            }

            CardBoundRun.Inherit(trigger.Json, parent.Value);
            trigger.Json[CardBoundRun.LaunchRunField] = launching.Value;
        }

        return trigger.Json.ToJsonString();
    }

    private async ValueTask<Result<RunWorkflowResponse>> Start(Trigger trigger, CancellationToken cancellationToken)
    {
        var json = await Json(trigger, cancellationToken).ConfigureAwait(false);
        if (json.IsError)
        {
            return json.Error;
        }

        var next = await WorkflowRunNumbers.Next(runs, trigger.Record.Id, cancellationToken).ConfigureAwait(false);
        if (next.IsError)
        {
            return next.Error;
        }

        var occurrence = next.Value;
        // why: manual runs and re-runs share one count (WorkflowRunNumbers), so a re-run's number is never the next manual one; two manual runs at once read the same number, and the starter refuses the second with SND-GRAPH-100, which gets the next number once.
        for (var attempt = 0; ; attempt++)
        {
            var request = new GraphStartRequest(trigger.Record.Id, trigger.Record.Slug, trigger.Revision.Revision, occurrence, json.Value, Concurrency(trigger.Revision.Spec.Concurrency));
            var started = await starter.Start(request, cancellationToken).ConfigureAwait(false);
            if (started.IsSuccess)
            {
                return Answer(started.Value);
            }

            if (attempt > 0 || started.Error.Code != SindriErrors.GraphRunIdTaken.Code)
            {
                return started.Error;
            }

            occurrence++;
        }
    }

    private static RunWorkflowResponse Answer(GraphStart start) => start.Kind switch
    {
        GraphStartKind.Skipped => new RunWorkflowResponse(start.RunId, "skipped", "another run is in flight and the workflow runs one at a time"),
        GraphStartKind.Queued => new RunWorkflowResponse(start.RunId, "queued", "another run is in flight; this one waits its turn"),
        GraphStartKind.Started => new RunWorkflowResponse(start.RunId, "started", Reason: null),
        _ => throw new ArgumentOutOfRangeException(nameof(start)),
    };

    private static GraphConcurrency Concurrency(string? mode) => mode switch
    {
        "queue" => GraphConcurrency.Queue,
        "unlimited" => GraphConcurrency.Unlimited,
        _ => GraphConcurrency.OnePerWorkflow,
    };

    private sealed record Picked(WorkflowRecord Record, WorkflowRevision Revision, JsonObject? Payload, WorkflowRunId? Launching);

    private sealed record Trigger(WorkflowRecord Record, WorkflowRevision Revision, JsonObject Json, WorkflowRunId? Launching);
}
