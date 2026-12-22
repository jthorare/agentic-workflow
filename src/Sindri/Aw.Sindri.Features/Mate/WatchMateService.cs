using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// One watch (issue 5730): replays the batch that was never acknowledged, or waits for the next one. The offered cursor is saved before a batch is sent, and it is
/// acknowledged only when the next watch passes it, so a lost answer is delivered again.
/// </summary>
/// <param name="ledger">The ledger.</param>
/// <param name="classifier">What the ledger's records wake for.</param>
/// <param name="cursors">The saved progress.</param>
/// <param name="gate">One watch at a time.</param>
/// <param name="live">The wait.</param>
internal sealed class WatchMateService(ILedgerReader ledger, MateEventClassifier classifier, IMateCursorStore cursors, MateWatchGate gate, MateLiveWait live)
    : IService<WatchMateRequest, MateBatch>
{
    // why: identifiers and codes only, so this many events stay well under a provider's tool result; the provider trial may lower it
    internal const int MaxEvents = 50;

    public async ValueTask<Result<MateBatch>> Handle(WatchMateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.After < 0 || request.For <= TimeSpan.Zero)
        {
            return SindriErrors.InvalidInput.With("'after' is a ledger sequence, 0 or more, and 'for' is a positive duration");
        }

        using var held = gate.TryEnter();
        if (held is null)
        {
            return SindriErrors.MateWatchBusy.With("a watch is already running; keep it (sindri mate status)");
        }

        var loaded = await Load(cancellationToken).ConfigureAwait(false);
        if (loaded.IsError)
        {
            return loaded.Error;
        }

        var progress = loaded.Value;
        if (request.After is { } older && older < progress.Ack)
        {
            return await History(older, progress.Ack, cancellationToken).ConfigureAwait(false);
        }

        var acknowledged = Acknowledge(progress, request.After);
        return acknowledged.IsError ? acknowledged.Error : await Deliver(acknowledged.Value, request.For, cancellationToken).ConfigureAwait(false);
    }

    private Result<MateProgress> Acknowledge(MateProgress progress, long? after)
    {
        if (after is null || after == progress.Ack)
        {
            return progress;
        }

        if (after != progress.Offered)
        {
            return SindriErrors.MateCursorRefused.With("'after' is neither an older cursor nor the one offered; resume without it");
        }

        var next = progress.Acknowledge();
        var saved = cursors.Save(next);
        return saved.IsError ? saved.Error : next;
    }

    // the first watch of a home starts at the head: what happened before it is not news
    private async ValueTask<Result<MateProgress>> Load(CancellationToken cancellationToken)
    {
        var head = await ledger.Head(cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return head.Error;
        }

        var saved = cursors.Load();
        if (saved.IsError)
        {
            return saved.Error;
        }

        if (saved.Value is { } progress)
        {
            return progress.Holds(head.Value) ? progress : SindriErrors.MateProgressInvalid.With("the saved progress doesn't fit this ledger; it is left as it is");
        }

        var first = new MateProgress(head.Value);
        var stored = cursors.Save(first);
        return stored.IsError ? stored.Error : first;
    }

    private async ValueTask<Result<MateBatch>> Deliver(MateProgress progress, TimeSpan? limit, CancellationToken cancellationToken)
    {
        if (progress.Cutoff is { } pending)
        {
            var replayed = await Replay(progress, pending, cancellationToken).ConfigureAwait(false);
            if (replayed.IsError || replayed.Value.Events.Count > 0)
            {
                return replayed;
            }

            progress = new MateProgress(pending);
            if (cursors.Save(progress) is { IsError: true } unsaved)
            {
                return unsaved.Error;
            }
        }

        var opened = classifier.Open(progress.Ack);
        if (opened.IsError)
        {
            return opened.Error;
        }

        using var scan = opened.Value;
        var cutoff = await live.Next(scan, limit, cancellationToken).ConfigureAwait(false);
        if (cutoff.IsError)
        {
            return cutoff.Error;
        }

        return cutoff.Value is { } found ? Offer(progress, found, scan.Read(MaxEvents + 1)) : new MateBatch([], TimedOut: true);
    }

    private async ValueTask<Result<MateBatch>> Replay(MateProgress progress, long cutoff, CancellationToken cancellationToken)
    {
        var scanned = await classifier.Classify(progress.Ack, cutoff, cancellationToken).ConfigureAwait(false);
        if (scanned.IsError)
        {
            return scanned.Error;
        }

        using var index = scanned.Value;
        return Offer(progress, cutoff, index.Read(progress.Ack, MaxEvents + 1));
    }

    // one row of lookahead: with more left the cursor is the last event sent, else it is the cutoff, past the records that wake nothing
    private Result<MateBatch> Offer(MateProgress progress, long cutoff, Result<IReadOnlyList<MateEvent>> read)
    {
        if (read.IsError)
        {
            return read.Error;
        }

        MateEvent[] sent = progress.Offered is { } again
            ? [.. read.Value.Where(e => e.Sequence <= again)]
            : [.. read.Value.Take(MaxEvents)];
        if (sent.Length == 0)
        {
            return new MateBatch([]);
        }

        var cursor = progress.Offered ?? (read.Value.Count > MaxEvents ? sent[^1].Sequence : cutoff);
        var saved = cursors.Save(new MateProgress(progress.Ack, cursor, cutoff));
        return saved.IsError ? saved.Error : new MateBatch(sent, cursor);
    }

    // acknowledged records: read them again, move nothing
    private async ValueTask<Result<MateBatch>> History(long after, long ack, CancellationToken cancellationToken)
    {
        var scanned = await classifier.Classify(after, ack, cancellationToken).ConfigureAwait(false);
        if (scanned.IsError)
        {
            return scanned.Error;
        }

        using var index = scanned.Value;
        var read = index.Read(after, MaxEvents + 1);
        if (read.IsError)
        {
            return read.Error;
        }

        MateEvent[] sent = [.. read.Value.Take(MaxEvents)];
        return new MateBatch(sent, HistoryAfter: read.Value.Count > MaxEvents ? sent[^1].Sequence : null, History: true);
    }
}
