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
/// Who may answer for the owner (Boards PR 7, REQ-11): a live run of the 'inbox-triage' workflow's active revision whose newest 'workflow.activated' event names that revision and a person or an agent session. It reads the run
/// row, the workflow row and the ledger, which no graph or trigger payload writes directly. A workflow with another slug, or a revision that only a service activated, is refused (SND-AUTH-002).
/// </summary>
/// <param name="runs">The run rows.</param>
/// <param name="workflows">The workflows and their active revision.</param>
/// <param name="ledger">The recorded activations.</param>
/// <param name="events">Reads their payloads.</param>
internal sealed class TriageAuthority(IWorkflowRunStore runs, IWorkflowStore workflows, ILedgerReader ledger, EventFactory events)
{
    /// <summary>The slug of the workflow the owner activates to let triage answer.</summary>
    internal const string WorkflowSlug = TriageRules.TriageWorkflowSlug;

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

        return activated.Value is { } newest && newest.Revision == found.Value.Revision && (newest.By.StartsWith("human:", StringComparison.Ordinal) || newest.By.StartsWith("session:", StringComparison.Ordinal))
            ? null
            : Refused(string.Create(CultureInfo.InvariantCulture, $"no record says a person or an agent session activated revision {found.Value.Revision} of '{WorkflowSlug}'"));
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

    private ValueTask<Result<WorkflowChangedPayload?>> Newest(WorkflowId workflow, CancellationToken cancellationToken) => WorkflowActivationScan.Newest(ledger, events, workflow, cancellationToken);
}
