using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.RunWorkflow;

/// <summary>
/// The request id of a workflow_call (issue 6774): one run per caller and id. The caller's earlier run of the id is answered again, whatever the workflow became since, and another workflow
/// or other inputs under that id are SND-GRAPH-147. The id is kept in the run's trigger ('call.requestId', with the caller's repo beside it and the caller in 'by'), so it holds after a restart.
/// The caller is the actor and its repo. A launch that resumes a conversation is the same caller. Sessions whose calls carry no launch (ones Sindri did not start, and Cursor and unsandboxed Antigravity sessions) share one actor, so it can't tell them apart.
/// </summary>
internal readonly record struct WorkflowCalls(IWorkflowStore Workflows, IWorkflowRunStore Runs, IGraphLaunchRuns Launches, RepoName? Repo)
{
    private const string LaunchActor = "session:launch:";

    // why: the lookup of a request id and the start of its run are one step, so two calls at once start one run; Sindri is one process (the lease).
    // One of 32 locks by the id, so a slow start holds up few other calls
    private static readonly SemaphoreSlim[] _locks = [.. Enumerable.Range(0, 32).Select(static _ => new SemaphoreSlim(1, 1))];

    internal async ValueTask<Result<RunWorkflowResponse>> Once(CallRequestId id, RunWorkflowRequest request, Func<ValueTask<Result<RunWorkflowResponse>>> start, CancellationToken cancellationToken)
    {
        var one = _locks[(uint)StringComparer.Ordinal.GetHashCode(id.Value) % (uint)_locks.Length];
        await one.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var earlier = await Runs.ByRequest(id, cancellationToken).ConfigureAwait(false);
            if (earlier.IsError)
            {
                return earlier.Error;
            }

            foreach (var run in earlier.Value)
            {
                var mine = await Mine(request.By, run, cancellationToken).ConfigureAwait(false);
                if (mine.IsError)
                {
                    return mine.Error;
                }

                if (mine.Value)
                {
                    return await Again(request, run, cancellationToken).ConfigureAwait(false);
                }
            }

            return await start().ConfigureAwait(false);
        }
        finally
        {
            _ = one.Release();
        }
    }

    /// <summary>Why this call's inputs don't fit the revision, or null (also null for a request with no id).</summary>
    internal static Error? Refusal(RunWorkflowRequest request, GraphSpec spec, JsonObject? inputs) =>
        request.RequestId is not null && WorkflowInputs.Refusal(spec, inputs ?? []) is { } wrong
            ? SindriErrors.GraphInputsRefused.With($"'{request.Slug.Value}': {wrong}")
            : null;

    /// <summary>Keeps the call's id in the trigger of the run it starts.</summary>
    internal static void Mark(RunWorkflowRequest request, JsonObject trigger, RepoName? repo)
    {
        if (request.RequestId is { } id)
        {
            trigger["call"] = new JsonObject { ["requestId"] = id.Value, ["repo"] = repo?.Value };
        }
    }

    // Whether the run is this caller's own.
    private async ValueTask<Result<bool>> Mine(string by, WorkflowRun run, CancellationToken cancellationToken)
    {
        var trigger = JsonNode.Parse(run.Trigger);
        var starter = trigger?["by"]?.GetValue<string>();
        if (!string.Equals(trigger?["call"]?["repo"]?.GetValue<string>(), Repo?.Value, StringComparison.Ordinal))
        {
            return false;
        }

        return string.Equals(starter, by, StringComparison.Ordinal)
            ? true
            : await SameConversation(Launch(starter), Launch(by), cancellationToken).ConfigureAwait(false);
    }

    // why: a resume is a new launch of the same agent conversation, so its actor differs and its session id does not
    private async ValueTask<Result<bool>> SameConversation(LaunchId? before, LaunchId? now, CancellationToken cancellationToken)
    {
        if (before is not { } earlier || now is not { } later)
        {
            return false;
        }

        var first = await Launches.ConversationOf(earlier, cancellationToken).ConfigureAwait(false);
        var second = first.IsError ? first : await Launches.ConversationOf(later, cancellationToken).ConfigureAwait(false);
        return second.IsError ? second.Error : first.Value is { } one && string.Equals(one, second.Value, StringComparison.Ordinal);
    }

    private static LaunchId? Launch(string? actor) =>
        actor is not null && actor.StartsWith(LaunchActor, StringComparison.Ordinal) && LaunchId.TryFrom(actor[LaunchActor.Length..], out var launch) ? launch : null;

    // The run this request id already started: the same call asks again, so nothing starts.
    private async ValueTask<Result<RunWorkflowResponse>> Again(RunWorkflowRequest request, WorkflowRun run, CancellationToken cancellationToken)
    {
        var payload = Core.Graph.Triggers.ManualTrigger.Payload(request.Payload);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var sent = JsonNode.Parse(run.Trigger)?["payload"] as JsonObject;
        if (!run.Id.Value.StartsWith(request.Slug.Value + "@", StringComparison.Ordinal) || !JsonNode.DeepEquals(sent ?? [], payload.Value ?? []))
        {
            return SindriErrors.GraphRequestIdReused.With($"that requestId started the run {run.Id.Value} with another workflow or other inputs; nothing was started (fix: use a new requestId for a new call)");
        }

        var revision = await Workflows.GetRevision(run.WorkflowId, run.Revision, cancellationToken).ConfigureAwait(false);
        return revision.IsError
            ? revision.Error
            : new RunWorkflowResponse(run.Id, run.Status == WorkflowRunStatus.Queued ? "queued" : "started", Reason: null) { ResultNode = revision.Value.Spec.SingleResult(), Again = true };
    }
}
