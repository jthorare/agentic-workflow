using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.NeedsYou;

/// <summary>When a workflow run's rows leave the list (issue 5368): its questions when it ends, its notes when it is cancelled or the owner clears them.</summary>
internal sealed partial class NeedsYouProjection
{
    private const string NoteKind = "workflow-notify";
    private const string QuestionKind = "question";

    /// <summary>A finished run can't take an answer, so its questions and waiting lines go. Its notes are what it has to say, so they stay until the owner clears them.</summary>
    private async ValueTask<Result<Unit>> RunFinished(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken)
    {
        var finished = events.Payload<WorkflowRunFinishedPayload>(recorded);
        if (finished.IsError)
        {
            return finished.Error;
        }

        var waiting = await DeleteWaiting(rows, finished.Value.RunId, cancellationToken).ConfigureAwait(false);
        return waiting.IsError
            ? waiting
            : await DeleteOfRun(rows, QuestionKind, finished.Value.RunId, clear: null, cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask<Result<Unit>> DeleteWaiting(IViewRows rows, WorkflowRunId run, CancellationToken cancellationToken)
    {
        var prefix = "workflow-waiting:" + run.Value + ":";
        var held = await rows.Where<NeedsYouRowRecord>(ViewNames.NeedsYou, ViewColumn.Kind, NoteKind, cancellationToken).ConfigureAwait(false);
        return held.IsError
            ? held.Error
            : await DeleteAll(rows, held.Value.Where(r => r.Row.Id.Value.StartsWith(prefix, StringComparison.Ordinal)), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A cancelled run takes its notes and its questions with it.</summary>
    private async ValueTask<Result<Unit>> RunCancelled(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken)
    {
        var cancelled = events.Payload<WorkflowRunCancelledPayload>(recorded);
        if (cancelled.IsError)
        {
            return cancelled.Error;
        }

        var notes = await DeleteOfRun(rows, NoteKind, cancelled.Value.RunId, clear: null, cancellationToken).ConfigureAwait(false);
        return notes.IsError
            ? notes
            : await DeleteOfRun(rows, QuestionKind, cancelled.Value.RunId, clear: null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The owner opened the run or dismissed its notes: the notes they could see go, one posted after that stays.</summary>
    private async ValueTask<Result<Unit>> NotesCleared(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken)
    {
        var cleared = events.Payload<WorkflowNotesClearedPayload>(recorded);
        return cleared.IsError
            ? cleared.Error
            : await DeleteOfRun(rows, NoteKind, cleared.Value.Run, cleared.Value, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Deletes one run's rows of a kind, restricted to the notes the owner selected when clearing.</summary>
    private static async ValueTask<Result<Unit>> DeleteOfRun(IViewRows rows, string kind, WorkflowRunId run, WorkflowNotesClearedPayload? clear, CancellationToken cancellationToken)
    {
        var through = clear?.Through ?? long.MaxValue;
        var sequences = clear?.Sequences?.ToHashSet();
        var subject = NeedsYouRows.RunSubject(run);
        var held = await rows.Where<NeedsYouRowRecord>(ViewNames.NeedsYou, ViewColumn.Kind, kind, cancellationToken).ConfigureAwait(false);
        return held.IsError
            ? held.Error
            : await DeleteAll(rows, held.Value.Where(r => r.Row.Subject.Id == subject && r.Sequence <= through && (sequences is null || sequences.Contains(r.Sequence))), cancellationToken).ConfigureAwait(false);
    }
}
