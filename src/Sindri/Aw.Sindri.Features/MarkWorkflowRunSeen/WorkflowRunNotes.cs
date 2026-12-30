using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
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

        var subject = SubjectId.From(run.Value.Replace('@', '.'));   // NeedsYouRows.RunSubject
        var newest = notes.Value.Where(r => r.Row.Subject.Id == subject).Select(static r => r.Sequence).DefaultIfEmpty(0).Max();
        if (newest == 0)
        {
            return false;
        }

        var recorded = await Record(new WorkflowNotesClearedPayload(run, newest, by), cancellationToken).ConfigureAwait(false);
        return recorded.IsError ? recorded.Error : true;
    }

    /// <summary>Records that the owner cleared the notes they were shown, one event for each run. A note posted after the list was read stays.</summary>
    /// <param name="shown">The notes as they were shown.</param>
    /// <param name="by">Who cleared them.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>How many notes are cleared.</returns>
    public async ValueTask<Result<int>> ClearShown(IReadOnlyList<ShownNotice> shown, string by, CancellationToken cancellationToken)
    {
        var ready = await ViewsReady.Wait(progress, ledger, "the notes weren't cleared", cancellationToken).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready.Error;
        }

        var notes = await views.Where<NeedsYouRowRecord>(ViewNames.NeedsYou, ViewColumn.Kind, "workflow-notify", cancellationToken).ConfigureAwait(false);
        if (notes.IsError)
        {
            return notes.Error;
        }

        var seen = shown.DistinctBy(static n => n.Id, StringComparer.Ordinal).ToDictionary(static n => n.Id, static n => n.Since, StringComparer.Ordinal);
        var cleared = 0;
        foreach (var run in notes.Value.GroupBy(static r => r.Row.Subject.Id))
        {
            bool WasShown(NeedsYouRowRecord r) => seen.TryGetValue(r.Row.Id.Value, out var since) && r.Row.Since <= since;

            var selected = run.Where(WasShown).Select(static r => r.Sequence).Order().ToArray();
            if (selected.Length == 0)
            {
                continue;
            }

            var id = WorkflowRunId.From(run.Key.Value.Replace('.', '@'));   // NeedsYouRows.RunSubject, reversed
            var payload = new WorkflowNotesClearedPayload(id, selected[^1], by) { Sequences = selected };
            var recorded = await Record(payload, cancellationToken).ConfigureAwait(false);
            if (recorded.IsError)
            {
                return recorded.Error;
            }

            cleared += selected.Length;
        }

        return cleared;
    }

    private async ValueTask<Result<Unit>> Record(WorkflowNotesClearedPayload payload, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var key = string.Create(CultureInfo.InvariantCulture, $"{EventTypes.WorkflowNotesCleared}:{payload.Run.Value}:{payload.Through}");
        if (payload.Sequences is { } selected)
        {
            // why: two selections and a run-wide clear can all have the same newest note before the view catches up
            var list = string.Join(',', selected.Select(static s => s.ToString(CultureInfo.InvariantCulture)));
            key += ":" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(list)));
        }

        var appended = await ledger.Append(events.Entry(EventTypes.WorkflowNotesCleared, payload, key), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }
}
