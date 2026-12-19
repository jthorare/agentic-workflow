using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Triage;

namespace Aw.Sindri.Features.InboxTriage;

/// <summary>
/// Who may answer for the owner (Boards PR 7, REQ-11): a live run of the 'inbox-triage' workflow's active revision whose newest 'workflow.activated' event names that revision and a human. It reads the run
/// row, the workflow row and the ledger, which no graph, trigger payload or session writes directly. A workflow a session wrote and activated by itself, or one with another slug, is refused (SND-AUTH-002).
/// </summary>
/// <param name="runs">The run rows.</param>
/// <param name="workflows">The workflows and their active revision.</param>
/// <param name="ledger">The recorded activations.</param>
/// <param name="events">Reads their payloads.</param>
internal sealed class TriageAuthority(IWorkflowRunStore runs, IWorkflowStore workflows, ILedgerReader ledger, EventFactory events)
{
    /// <summary>The slug of the workflow the owner activates to let triage answer.</summary>
    internal const string WorkflowSlug = TriageRules.TriageWorkflowSlug;

    private const int Page = 200;

    private static readonly LedgerFilter _activations = new(TypeFilter.Parse(EventTypes.WorkflowActivated).Value, Item: null);

    /// <summary>Checks a run.</summary>
    /// <param name="run">The run the 'triage_answer' node belongs to.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Null when the run may answer; else SND-AUTH-002, or why a record could not be read.</returns>
    internal async ValueTask<Error?> Refusal(WorkflowRunId run, CancellationToken cancellationToken)
    {
        var found = await runs.Get(run, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var record = await workflows.Get(found.Value.WorkflowId, cancellationToken).ConfigureAwait(false);
        if (record.IsError)
        {
            return record.Error;
        }

        if (RunProblem(found.Value, record.Value) is { } problem)
        {
            return Refused(problem);
        }

        var activated = await Newest(found.Value.WorkflowId, cancellationToken).ConfigureAwait(false);
        if (activated.IsError)
        {
            return activated.Error;
        }

        return activated.Value is { } newest && newest.Revision == found.Value.Revision && newest.By.StartsWith("human:", StringComparison.Ordinal)
            ? null
            : Refused(string.Create(CultureInfo.InvariantCulture, $"no record says the owner activated revision {found.Value.Revision} of '{WorkflowSlug}'"));
    }

    private static string? RunProblem(WorkflowRun run, WorkflowRecord record)
    {
        if (!string.Equals(record.Slug.Value, WorkflowSlug, StringComparison.Ordinal))
        {
            return $"only the '{WorkflowSlug}' workflow answers for the owner, not '{record.Slug.Value}'";
        }

        if (!string.Equals(run.Mode, WorkflowRunMode.Live, StringComparison.Ordinal))
        {
            return "a test run answers nothing";
        }

        return record.ArchivedAt is null && record.ActiveRevision == run.Revision
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"revision {run.Revision} of '{WorkflowSlug}' is not the active one");
    }

    private static Error Refused(string why) => SindriErrors.AuthRefused.With("triage_answer: " + why);

    // why: the activation events are keyed by command, not by workflow, so the newest one of a workflow is found by reading them all; there are a few per workflow
    private async ValueTask<Result<WorkflowChangedPayload?>> Newest(WorkflowId workflow, CancellationToken cancellationToken)
    {
        var head = await ledger.Head(cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return head.Error;
        }

        WorkflowChangedPayload? newest = null;
        for (var cursor = 0L; cursor < head.Value;)
        {
            var scan = await ledger.Scan(cursor, Page, _activations, cancellationToken).ConfigureAwait(false);
            if (scan.IsError)
            {
                return scan.Error;
            }

            foreach (var recorded in scan.Value.Events)
            {
                var payload = events.Payload<WorkflowChangedPayload>(recorded);
                if (payload.IsError)
                {
                    return payload.Error;   // why: an activation nobody can read may be the newest one, so it is a refusal and not a skip
                }

                newest = payload.Value.WorkflowId == workflow ? payload.Value : newest;
            }

            if (scan.Value.ScannedTo <= cursor)
            {
                break;
            }

            cursor = scan.Value.ScannedTo;
        }

        return Results.Success(newest);
    }
}
