using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>Runs and their agents: only a card's work wakes the Mate. A run's lookups go when it ends.</summary>
internal static class MateWorkFolds
{
    private static readonly string[] _waitReasons = ["question", "noResult", "unreadable", "skillUpdated"];

    internal static Error? RunStarted(MateScanFold fold) => fold.With<WorkflowRunStartedPayload>(static (p, f) =>
    {
        if (BoardRunOrigin.Card(p.Trigger) is { } card)
        {
            f.Index.Set(MateScanSlot.Run, p.RunId.Value, card.Value);
        }
    });

    internal static Error? RunFinished(MateScanFold fold) => fold.With<WorkflowRunFinishedPayload>(static (p, f) =>
    {
        var succeeded = string.Equals(p.Status, RunWords.Of(WorkflowRunStatus.Succeeded), StringComparison.Ordinal);
        Ended(f, p.RunId, succeeded ? MateEventKind.RunSucceeded : MateEventKind.RunFailed, p.Mode);
    });

    internal static Error? RunCancelled(MateScanFold fold) =>
        fold.With<WorkflowRunCancelledPayload>(static (p, f) => Ended(f, p.RunId, MateEventKind.RunCancelled, p.Mode));

    internal static Error? LaunchStarted(MateScanFold fold) => fold.With<LaunchStarted>(static (p, f) =>
    {
        if (p.Run is { } run)   // why: a card may link the run after its agent started; the run's end removes the entry
        {
            f.Index.Set(MateScanSlot.Launch, p.Launch.Value, run);
        }
    });

    internal static Error? OwnerWaiting(MateScanFold fold) => fold.With<LaunchOwnerWaiting>(static (p, f) =>
    {
        if (f.Index.Get(MateScanSlot.Launch, p.Launch.Value) is { } run && f.Index.Get(MateScanSlot.Run, run) is { } card)
        {
            var code = _waitReasons.Contains(p.Reason, StringComparer.Ordinal) ? p.Reason : "other";
            f.Offer(MateEventKind.OwnerWaiting, BoardCardId.From(card), p.Launch.Value, code);
        }
    });

    private static void Ended(MateScanFold fold, WorkflowRunId run, MateEventKind kind, string? mode)
    {
        fold.Index.Withdraw(MatePendingFolds.RunKey(run));
        if (fold.Index.Get(MateScanSlot.Run, run.Value) is { } card && !string.Equals(mode, WorkflowRunMode.Test, StringComparison.Ordinal))
        {
            fold.Offer(kind, BoardCardId.From(card), run.Value);
        }

        fold.Index.Remove(MateScanSlot.Run, run.Value);
        fold.Index.RemoveValue(MateScanSlot.Launch, run.Value);
    }
}
