using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Core.Graph;

/// <summary>
/// Finds the newest 'workflow.activated' event of one workflow. The owner-only checks of 'board_settle' and 'triage_answer' both read it: the activation events are keyed by command, not by workflow, so the
/// scan reads them all, a few per workflow. An event nobody can read may be the newest one, so it ends the scan with its error and never counts as a skip.
/// </summary>
public static class WorkflowActivationScan
{
    private const int Page = 200;

    private static readonly LedgerFilter _activations = new(TypeFilter.Parse(EventTypes.WorkflowActivated).Value, Item: null);

    /// <summary>Reads the activations and keeps the newest one of <paramref name="workflow"/>.</summary>
    /// <param name="ledger">The ledger.</param>
    /// <param name="events">Reads the payloads.</param>
    /// <param name="workflow">The workflow.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The newest activation, or null when the workflow has none; an error when a read or a payload failed.</returns>
    public static async ValueTask<Result<WorkflowChangedPayload?>> Newest(ILedgerReader ledger, EventFactory events, WorkflowId workflow, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(events);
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
                    return payload.Error;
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
