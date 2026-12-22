using System.Collections.Frozen;
using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>One scan of the ledger that can go on: a waiting watch reads only what was appended since its last step, over the same lookups.</summary>
/// <param name="index">The scan's lookups and found events; disposed with the scan.</param>
/// <param name="ledger">The ledger.</param>
/// <param name="events">Reads the payloads.</param>
/// <param name="after">The cursor: only what later records open is found.</param>
internal sealed class MateScan(IMateScanIndex index, ILedgerReader ledger, EventFactory events, long after) : IDisposable
{
    private const int PageSize = 128;

    private static readonly FrozenDictionary<string, Func<MateScanFold, Error?>> _folds = new Dictionary<string, Func<MateScanFold, Error?>>(StringComparer.Ordinal)
    {
        [EventTypes.WorkflowRunStarted] = MateWorkFolds.RunStarted,
        [EventTypes.WorkflowRunFinished] = MateWorkFolds.RunFinished,
        [EventTypes.WorkflowRunCancelled] = MateWorkFolds.RunCancelled,
        [EventTypes.LaunchStarted] = MateWorkFolds.LaunchStarted,
        [EventTypes.LaunchOwnerWaiting] = MateWorkFolds.OwnerWaiting,
        [EventTypes.BoardCardAdded] = MateCardFolds.Added,
        [EventTypes.BoardCardPrBound] = MateCardFolds.PrBound,
        [EventTypes.BoardCardLinked] = MateCardFolds.Linked,
        [EventTypes.BoardCardRemoved] = MateCardFolds.Removed,
        [EventTypes.BoardCardLinkConflicted] = MateCardFolds.Conflicted,
        [EventTypes.BoardCardMoved] = MateCardFolds.Moved,
        [EventTypes.BoardBindingSettled] = MateCardFolds.Settled,
        [EventTypes.BoardPrObserved] = MateCardFolds.Observed,
        [EventTypes.RequestFiled] = MatePendingFolds.Filed,
        [EventTypes.DecisionRecorded] = MatePendingFolds.Decided,
        [EventTypes.ItemStateChanged] = MatePendingFolds.ItemChanged,
        [EventTypes.WorkflowQuestion] = MatePendingFolds.Asked,
        [EventTypes.WorkflowAnswered] = MatePendingFolds.Answered,
        [EventTypes.WorkflowNodeFinished] = MatePendingFolds.NodeFinished,
        [EventTypes.WorkflowNodeFailed] = MatePendingFolds.NodeFailed,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private long _position;

    /// <summary>Scans on up to <paramref name="cutoff"/>.</summary>
    /// <param name="cutoff">The last sequence that counts.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>Why nothing may be offered, or null.</returns>
    internal async ValueTask<Error?> Advance(long cutoff, CancellationToken cancellationToken)
    {
        while (_position < cutoff)
        {
            var page = await ledger.ReadAfter(_position, PageSize, cancellationToken).ConfigureAwait(false);
            if (page.IsError)
            {
                return page.Error;
            }

            foreach (var recorded in page.Value.TakeWhile(e => e.Sequence <= cutoff))
            {
                if (_folds.TryGetValue(recorded.Envelope.Type, out var fold) && fold(new MateScanFold(recorded, index, events, recorded.Sequence > after)) is { } unreadable)
                {
                    return unreadable;
                }
            }

            if (index.Failure is { } full)
            {
                return full;
            }

            if (page.Value.Count == 0 || page.Value[^1].Sequence >= cutoff)
            {
                break;
            }

            _position = page.Value[^1].Sequence;
        }

        _position = Math.Max(_position, cutoff);
        return null;
    }

    /// <summary>The oldest events found after the cursor and not taken back.</summary>
    /// <param name="max">The most to return.</param>
    /// <returns>The events, or the failure.</returns>
    internal Result<IReadOnlyList<MateEvent>> Read(int max) => index.Read(after, max);

    public void Dispose() => index.Dispose();
}
