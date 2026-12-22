using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Triggers;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.PollConnections;

internal sealed partial class OnCallTriageIntake
{
    private async ValueTask<Result<bool>> Launch(OnCallIntakeCandidate candidate, OnCallIntakeDecision decision, CancellationToken cancellationToken)
    {
        var slugText = decision.WorkflowSlug ?? BoardTriageSettings.DefaultWorkflowSlug;
        if (!WorkflowSlug.TryFrom(slugText, out var slug))
        {
            return SindriErrors.InvalidInput.With($"'{slugText}' is not a workflow slug");
        }

        var listed = await runtime.Workflows.List(includeArchived: false, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        if (listed.Value.FirstOrDefault(r => r.Slug == slug) is not { ActiveRevision: { } active } record)
        {
            return false;
        }

        return await StartAndRecord(record, active, candidate, decision.TriggerPayloadJson, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<bool>> StartAndRecord(
        WorkflowRecord record,
        int active,
        OnCallIntakeCandidate candidate,
        string? payloadJson,
        CancellationToken cancellationToken)
    {
        var revision = await runtime.Workflows.GetRevision(record.Id, active, cancellationToken).ConfigureAwait(false);
        var payload = ManualTrigger.Payload(payloadJson);
        if (revision.IsError || payload.IsError)
        {
            return revision.IsError ? revision.Error : payload.Error;
        }

        var triggerJson = ManualTrigger.Build(revision.Value, payload.Value, ServiceActor, runtime.Clock.GetUtcNow()).ToJsonString();
        var started = await runtime.Starter.Start(
            new GraphStartRequest(record.Id, record.Slug, revision.Value.Revision, DeliveryOccurrence.Of(OccurrenceKey(candidate)), triggerJson, Concurrency(revision.Value.Spec.Concurrency)),
            cancellationToken).ConfigureAwait(false);
        if (started.IsError && !string.Equals(started.Error.Code, SindriErrors.GraphRunIdTaken.Code, StringComparison.Ordinal))
        {
            return started.Error;
        }

        var recorded = await RecordSeen(candidate, cancellationToken).ConfigureAwait(false);
        return recorded.IsError ? recorded.Error : started.IsSuccess && started.Value.Kind != GraphStartKind.Skipped;
    }

    private async ValueTask<Result<Unit>> RecordSeen(OnCallIntakeCandidate candidate, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(candidate.IssueRef))
        {
            var issueRecorded = await runtime.Store.RecordOnCallDelivery(OnCallIntakeRules.IssueDeliveryKey(candidate.IssueRef), cancellationToken).ConfigureAwait(false);
            if (issueRecorded.IsError)
            {
                return issueRecorded.Error;
            }
        }

        return await runtime.Store.RecordOnCallDelivery(candidate.DeliveryKey, cancellationToken).ConfigureAwait(false);
    }

    private static void MarkSeen(HashSet<string> seen, OnCallIntakeCandidate candidate)
    {
        _ = seen.Add(candidate.DeliveryKey);
        if (!string.IsNullOrWhiteSpace(candidate.IssueRef))
        {
            _ = seen.Add(OnCallIntakeRules.IssueDeliveryKey(candidate.IssueRef));
        }
    }

    private static string OccurrenceKey(OnCallIntakeCandidate candidate) =>
        string.IsNullOrWhiteSpace(candidate.IssueRef)
            ? candidate.DeliveryKey
            : OnCallIntakeRules.IssueDeliveryKey(candidate.IssueRef);

    private static GraphConcurrency Concurrency(string? mode) => mode switch
    {
        "queue" => GraphConcurrency.Queue,
        "unlimited" => GraphConcurrency.Unlimited,
        _ => GraphConcurrency.OnePerWorkflow,
    };
}
