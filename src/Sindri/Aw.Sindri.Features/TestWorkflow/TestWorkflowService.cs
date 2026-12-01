using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Features.RunWorkflow;

namespace Aw.Sindri.Features.TestWorkflow;

/// <summary>
/// Starts a test run (Workflows page spec §3.2, §5, §8): the newest saved revision, or the one named, after it passes the activation checks (their findings, SND-GRAPH-002, as activate refuses them).
/// The workflow may be paused or never activated. The run is a test: its number counts from the test band and its row keeps the options, so it never takes a live run's number or slot.
/// A session may not turn on the model or agents (owner usage; SND-AUTH-002). Picking a real event and pinning outputs are not built yet (SND-GRAPH-119).
/// </summary>
/// <param name="workflows">The workflows and their revisions.</param>
/// <param name="runs">The runs; the next test number comes from their test rows.</param>
/// <param name="starter">Starts the run.</param>
/// <param name="checker">The activation checks the revision must pass.</param>
/// <param name="callers">The caller.</param>
/// <param name="clock">The start time a schedule trigger's fields are read from.</param>
internal sealed class TestWorkflowService(IWorkflowStore workflows, IWorkflowRunStore runs, IGraphRunStarter starter, IWorkflowChecker checker, ICallerContextAccessor callers, TimeProvider clock) : IService<TestWorkflowRequest, TestWorkflowResponse>
{
    private const int Probes = 3;

    public async ValueTask<Result<TestWorkflowResponse>> Handle(TestWorkflowRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Refusal(request) is { } refused)
        {
            return refused;
        }

        var payload = ManualTrigger.Payload(request.Trigger);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var found = await Find(request.Slug, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var revision = await Revision(found.Value, request.Revision, cancellationToken).ConfigureAwait(false);
        if (revision.IsError)
        {
            return revision.Error;
        }

        var trigger = ManualTrigger.Build(revision.Value, payload.Value, request.By, clock.GetUtcNow()).ToJsonString();
        var options = new JsonObject { ["withModel"] = request.WithModel, ["withAgents"] = request.WithAgents }.ToJsonString();
        return await Start(found.Value, revision.Value, trigger, options, cancellationToken).ConfigureAwait(false);
    }

    private Error? Refusal(TestWorkflowRequest request)
    {
        if (callers.Current?.Class is CallerClass.Session && (request.WithModel || request.WithAgents))
        {
            return SindriErrors.AuthRefused.With("A test with the model or agents spends the owner's usage; a session can run the fenced test only (fix: drop --with-model and --with-agents)");
        }

        if (request.TriggerEvent is not null)
        {
            return SindriErrors.GraphNotBuilt.With("Picking a real event for a test is not built yet (fix: pass the trigger payload instead)");
        }

        return request.Pins is { Count: > 0 } ? SindriErrors.GraphNotBuilt.With("Pinning step outputs for a test is not built yet") : null;
    }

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

    // The newest saved revision unless the request names one; it must pass the activation checks, so a test cannot pass what Activate would refuse.
    private async ValueTask<Result<WorkflowRevision>> Revision(WorkflowRecord record, int? asked, CancellationToken cancellationToken)
    {
        if (asked is { } number && (number < 1 || number > record.LatestRevision))
        {
            return SindriErrors.GraphNotFound.With(string.Create(CultureInfo.InvariantCulture, $"workflow '{record.Slug.Value}' has no revision {number} (its newest is {record.LatestRevision})"));
        }

        var revision = await workflows.GetRevision(record.Id, asked ?? record.LatestRevision, cancellationToken).ConfigureAwait(false);
        if (revision.IsError)
        {
            return revision;
        }

        var validator = await checker.Validator(cancellationToken).ConfigureAwait(false);
        var result = validator.Validate(revision.Value.Spec, GraphMode.Activate);
        return result.Passed ? revision : SindriErrors.GraphFindings.With(string.Join("; ", result.Blocking.Select(static f => f.ToString())));
    }

    // why: two tests at once read the same next number, and the starter refuses the second with SND-GRAPH-100; the next read gives the following number.
    private async ValueTask<Result<TestWorkflowResponse>> Start(WorkflowRecord record, WorkflowRevision revision, string trigger, string options, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var next = await runs.NextTestOccurrence(record.Id, revision.Revision, cancellationToken).ConfigureAwait(false);
            if (next.IsError)
            {
                return next.Error;
            }

            // Unlimited: a test never takes a one-per-workflow slot, whatever the workflow's own mode is.
            var request = new GraphStartRequest(record.Id, record.Slug, revision.Revision, next.Value, trigger, GraphConcurrency.Unlimited, WorkflowRunMode.Test, TestOptions: options);
            var started = await starter.Start(request, cancellationToken).ConfigureAwait(false);
            if (started.IsSuccess)
            {
                return new TestWorkflowResponse(started.Value.RunId, record.Slug, revision.Revision, WorkflowRunMode.Test);
            }

            if (attempt >= Probes || started.Error.Code != SindriErrors.GraphRunIdTaken.Code)
            {
                return started.Error;
            }
        }
    }
}
