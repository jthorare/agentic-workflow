using System.Collections.Frozen;
using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// The one classifier of the Mate watch (issue 5730), for live delivery and replay alike: it reads the ledger in sequence from the start up to the cutoff, so card
/// links stand as they did when each change arrived, and keeps what the events after the cursor open. The same cursor and cutoff always yield the same events.
/// </summary>
/// <param name="ledger">The ledger.</param>
/// <param name="events">Reads the payloads.</param>
/// <param name="indexes">The scratch store of one scan.</param>
internal sealed class MateEventClassifier(ILedgerReader ledger, EventFactory events, IMateScanIndexFactory indexes)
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

    /// <summary>Scans up to <paramref name="cutoff"/> and keeps what the events after <paramref name="after"/> open.</summary>
    /// <param name="after">The cursor.</param>
    /// <param name="cutoff">The last sequence that counts.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>The found events, to read in pages and dispose; or why nothing may be offered.</returns>
    internal async ValueTask<Result<IMateScanIndex>> Classify(long after, long cutoff, CancellationToken cancellationToken)
    {
        var opened = indexes.Open();
        if (opened.IsError)
        {
            return opened.Error;
        }

        var index = opened.Value;
        var scanned = false;
        try
        {
            var failed = await Scan(index, after, cutoff, cancellationToken).ConfigureAwait(false);
            scanned = failed is null;
            return failed is null ? Results.Success(index) : failed;
        }
        finally
        {
            if (!scanned)
            {
                index.Dispose();
            }
        }
    }

    private async ValueTask<Error?> Scan(IMateScanIndex index, long after, long cutoff, CancellationToken cancellationToken)
    {
        var position = 0L;
        while (position < cutoff)
        {
            var page = await ledger.ReadAfter(position, PageSize, cancellationToken).ConfigureAwait(false);
            if (page.IsError)
            {
                return page.Error;
            }

            if (page.Value.Count == 0)
            {
                break;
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

            position = page.Value[^1].Sequence;
        }

        return null;
    }
}
