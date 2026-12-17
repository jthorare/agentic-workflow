using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Who may settle a card (boards spec REQ-10, PR 5): a live run of the workflow's active revision, whose newest 'workflow.activated' event names that revision and the owner, started for this very card
/// (<see cref="BoardSettleTrigger"/>). It reads the run row, the workflow row and the ledger, which no graph, trigger payload or session writes directly. Anything missing is a refusal.
/// </summary>
/// <param name="runs">The run rows.</param>
/// <param name="workflows">The workflows and their active revision.</param>
/// <param name="ledger">The recorded activations.</param>
/// <param name="events">Reads their payloads.</param>
internal sealed class BoardSettleAuthority(IWorkflowRunStore runs, IWorkflowStore workflows, ILedgerReader ledger, EventFactory events)
{
    private const int Page = 200;

    private static readonly LedgerFilter _activations = new(TypeFilter.Parse(EventTypes.WorkflowActivated).Value, Item: null);

    /// <summary>Checks a run against a card.</summary>
    /// <param name="run">The run.</param>
    /// <param name="card">The card as the views hold it.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Null when the run may settle the card; else SND-AUTH-002, or why a record could not be read.</returns>
    internal async ValueTask<Error?> Refusal(WorkflowRunId run, BoardCardRow card, CancellationToken cancellationToken)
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

        if (activated.Value is not { } newest || newest.Revision != found.Value.Revision || !newest.By.StartsWith("human:", StringComparison.Ordinal))
        {
            return Refused(string.Create(CultureInfo.InvariantCulture, $"no record says the owner activated revision {found.Value.Revision} of '{record.Value.Slug.Value}'"));
        }

        return BoardSettleTrigger.Ties(found.Value.Trigger, card)
            ? null
            : Refused($"nothing ties the run {run.Value} to the card {card.Id.Value}: it needs the merge of the card's own PR, or a start by the owner that names the card");
    }

    private static string? RunProblem(WorkflowRun run, WorkflowRecord record)
    {
        if (!string.Equals(run.Mode, WorkflowRunMode.Live, StringComparison.Ordinal))
        {
            return "a test run settles nothing";
        }

        return record.ArchivedAt is null && record.ActiveRevision == run.Revision
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"revision {run.Revision} of '{record.Slug.Value}' is not the active one");
    }

    private static Error Refused(string why) => SindriErrors.AuthRefused.With("board_settle: " + why);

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
