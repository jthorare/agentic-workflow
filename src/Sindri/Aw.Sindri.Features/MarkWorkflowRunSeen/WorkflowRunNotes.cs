using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.MarkWorkflowRunSeen;

/// <summary>Clears a run's notes from Needs you (issue 5368) with a ledger event, so a views rebuild clears them again.</summary>
/// <param name="views">Reads the run's notes on Needs you.</param>
/// <param name="progress">How far the views are.</param>
/// <param name="ledger">Appends 'workflow.notes.cleared'.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="events">Builds the entry.</param>
internal sealed class WorkflowRunNotes(IViewReader views, IProjectorStatus progress, ILedgerStore ledger, HeldLease held, EventFactory events)
{
    /// <summary>Records that the owner saw the run's notes, up to the newest one on Needs you.</summary>
    /// <param name="run">The run.</param>
    /// <param name="by">Who saw them.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>True when there was a note. A run with no note records nothing.</returns>
    public async ValueTask<Result<bool>> Clear(WorkflowRunId run, string by, CancellationToken cancellationToken)
    {
        // why: this waits here and not through the catalog row's ReadsViews, so a stalled view does not hold back the service's failed mark, which needs no view
        var ready = await ViewsReady.Wait(progress, ledger, "the run's notes weren't cleared", cancellationToken).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready.Error;
        }

        var notes = await views.Where<NeedsYouRowRecord>(ViewNames.NeedsYou, ViewColumn.Kind, "workflow-notify", cancellationToken).ConfigureAwait(false);
        if (notes.IsError)
        {
            return notes.Error;
        }

        var route = NeedsYouRoutes.WorkflowRun(run);
        var newest = notes.Value.Where(r => string.Equals(r.Row.Open.Route, route, StringComparison.Ordinal)).Select(static r => r.Sequence).DefaultIfEmpty(0).Max();
        if (newest == 0)
        {
            return false;
        }

        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        // why: the key names the newest note, so a second press before the view catches up records nothing, and a note posted later can still be cleared
        var key = string.Create(CultureInfo.InvariantCulture, $"{EventTypes.WorkflowNotesCleared}:{run.Value}:{newest}");
        var appended = await ledger.Append(events.Entry(EventTypes.WorkflowNotesCleared, new WorkflowNotesClearedPayload(run, newest, by), key), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : true;
    }
}
