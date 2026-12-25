using System.Collections.Concurrent;
using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Records;
using Aw.Context.Core.Results;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Context.Core.Trust;
using Aw.Kernel;

namespace Aw.Context.Features.SyncSources;

/// <summary>
/// The record-feed side of <see cref="SyncSourcesService"/>: the profile's feeds, one <see cref="RecordSyncRun"/> tick per feed into the record store, and the
/// per-source lock both the feed tick and the intent walk take (a second sync of a source that is running is SND-CONTEXT-056).
/// </summary>
/// <param name="feeds">The feeds, built per call.</param>
/// <param name="store">The record store the pages commit into.</param>
/// <param name="clock">The clock the ticks read.</param>
internal sealed class RecordFeedSync(IRecordFeedCatalog feeds, IRecordStore store, TimeProvider clock) : ISourcePurges
{
    private readonly SyncLocks _locks = new();
    private readonly ConcurrentDictionary<string, int> _purges = new(StringComparer.Ordinal);

    /// <summary>The longest one feed's tick, steps included, runs before its own cap stops it. Only a test sets another value.</summary>
    internal TimeSpan TickCap { get; init; } = IndexSync.FeedCap;

    /// <summary>The record store the feeds commit into, for the decision pass that reads the stored records.</summary>
    public IRecordStore OwnedRecords() => store;

    /// <summary>The feeds for the repos in scope, in source order.</summary>
    public IReadOnlyList<RecordFeed> For(ContextSettings settings, IReadOnlyList<ContextRepo> repos, Scrubbers scrubbers) =>
        [.. feeds.For(settings, repos, scrubbers).OrderBy(f => f.Source.Value, StringComparer.Ordinal)];

    /// <summary>
    /// One tick of a feed; the row carries a feed failure as its code. The source's lock covers only the pull (<see cref="RecordSyncRun"/>); its end and code are written to the record store (<see cref="Note(SourceId, string?, string?, CancellationToken)"/>)
    /// right after it. <paramref name="afterTick"/>, when given, runs on the tick's row once the lock is released (the decision pass reads the store only) and returns the row to report.
    /// </summary>
    public async ValueTask<Result<SourceSync>> Run(RecordFeed feed, (Scrubbers Scrubbers, ContextSettings Settings) context, Func<SourceSync, ValueTask<SourceSync>>? afterTick, CancellationToken cancellationToken)
    {
        var run = new RecordSyncRun(feed, store, (context.Scrubbers, context.Settings.Index), clock);
        var ticked = await Locked(feed.Source, () => run.Execute(cancellationToken)).ConfigureAwait(false);
        if (ticked.IsError)
        {
            return ticked;
        }

        await Note(feed.Source, ticked.Value.Code, ErrorLine(run.ErrorMessage, context.Scrubbers), cancellationToken).ConfigureAwait(false);
        return afterTick is null ? ticked : await afterTick(ticked.Value).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes the end and code of a tick of the source's feed to the record store, so a process that did not run the tick (`sindri doctor`) reads the same. A write that fails is dropped: the tick's own row
    /// already says how it went, and the next tick writes again.
    /// </summary>
    public ValueTask Note(SourceId source, string? code, CancellationToken cancellationToken) => Note(source, code, errorText: null, cancellationToken);

    /// <summary>
    /// As <see cref="Note(SourceId, string?, CancellationToken)"/>, and the tick's backoff goes with it (<see cref="IRecordStore.RecordAttempt"/>): a code other than the time cap's is a failure, and
    /// <paramref name="errorText"/> is the scrubbed line saying what failed. A capped tick committed its pages, so it counts as a success.
    /// </summary>
    public async ValueTask Note(SourceId source, string? code, string? errorText, CancellationToken cancellationToken)
    {
        var at = clock.GetUtcNow();
        _ = await store.RecordOutcome(source, new SyncOutcome(at, code), cancellationToken).ConfigureAwait(false);
        var failed = code is not null && code != ContextErrors.SyncCapped.Code;
        _ = await store.RecordAttempt(source, new SyncAttempt(at, failed, failed ? errorText ?? code : null), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The persisted backoff of the source's feed, in any process; none when the store can't be read.</summary>
    public async ValueTask<SourceBackoffState> Backoff(SourceId source, CancellationToken cancellationToken)
    {
        var read = await store.Backoff(source, cancellationToken).ConfigureAwait(false);
        return read.IsError ? SourceBackoffState.None : read.Value;
    }

    /// <summary>The time now, on the clock the ticks read.</summary>
    public DateTimeOffset Now() => clock.GetUtcNow();

    /// <summary>True while the source's lock is held, by a tick or a purge.</summary>
    public bool IsRunning(SourceId source) => _locks.IsHeld(source.Value);

    /// <inheritdoc />
    public bool IsPurging(SourceId source) => _locks.IsExclusive(source.Value);

    /// <summary>The first line of an error message through the egress scrubber, cut to <see cref="ErrorLineLimit"/> characters; null for no message.</summary>
    internal static string? ErrorLine(string? message, Scrubbers scrubbers)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return null;
        }

        var scrubbed = scrubbers.Egress.Scrub(message.Trim());
        // why: a blocked field must not leave the process in any form, so the stored line only says it was withheld
        var line = scrubbed.Blocked ? "(withheld: it matched a blocking rule)" : scrubbed.Text.Split('\n', 2)[0].Trim();
        return line.Length <= ErrorLineLimit ? line : line[..ErrorLineLimit];
    }

    private const int ErrorLineLimit = 300;

    /// <summary>When the source's feed last finished a tick, in any process, and the code it ended with; null when it has not (or the store can't be read).</summary>
    public async ValueTask<SyncOutcome?> LastOutcome(SourceId source, CancellationToken cancellationToken)
    {
        var read = await store.LastOutcome(source, cancellationToken).ConfigureAwait(false);
        return read.IsError ? null : read.Value;
    }

    /// <summary>Runs a store change (a purge) while holding the source's lock, so it cannot race a tick; a tick running now is SND-CONTEXT-056 at once, never a wait.</summary>
    public async ValueTask<Result<T>> Exclusive<T>(SourceId id, Func<ValueTask<Result<T>>> run)
    {
        if (!_locks.TryEnter(id.Value))
        {
            return ContextErrors.SyncRunning.With($"a sync of {id.Value} is running, so it can't be changed now (fix: try again when it ends; sindri index status)");
        }

        _locks.MarkExclusive(id.Value);
        try
        {
            return await run().ConfigureAwait(false);
        }
        finally
        {
            // why: counted before the lock is left, so whoever takes the lock next sees it
            _ = _purges.AddOrUpdate(id.Value, 1, static (_, n) => n + 1);
            _locks.Leave(id.Value);
        }
    }

    /// <summary>How many purges of the source have ended in this process. A step reads it before it asks the source, and hands it to <see cref="UnlessPurged"/>.</summary>
    public int Purges(SourceId id) => _purges.GetValueOrDefault(id.Value);

    /// <summary>
    /// Runs a tick step's writes under the source's lock, and only when no purge ended since <paramref name="purges"/> was read: what was asked for before a purge is not written back after it.
    /// Skipped, too, while a tick or a purge holds the source; the next tick asks again. Skipped writes return <paramref name="row"/>.
    /// </summary>
    public async ValueTask<SourceSync> UnlessPurged(SourceId id, int purges, SourceSync row, Func<ValueTask<SourceSync>> write)
    {
        var done = await Locked(id, async () => Purges(id) == purges ? await write().ConfigureAwait(false) : row).ConfigureAwait(false);
        return done.IsError ? row : done.Value;
    }

    /// <summary>Runs <paramref name="run"/> while holding the source's lock.</summary>
    public async ValueTask<Result<SourceSync>> Locked(SourceId id, Func<ValueTask<SourceSync>> run)
    {
        if (!_locks.TryEnter(id.Value))
        {
            return ContextErrors.SyncRunning.With($"{id.Value} is being synced already (fix: wait for it; sindri context sources status)");
        }

        try
        {
            return await run().ConfigureAwait(false);
        }
        finally
        {
            _locks.Leave(id.Value);
        }
    }
}
