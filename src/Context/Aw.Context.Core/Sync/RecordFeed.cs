using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Core.Sync;

/// <summary>
/// A source's record feed, the one shape the sync driver pulls (spec §5.2): Linear and repo docs implement it inside Context,
/// the Host adapter implements it over each connector. It replaces <see cref="IChangeFeed"/>. Replaying a pull answers the
/// same page; a source that is down is an error with its code.
/// </summary>
/// <param name="source">The source this feed reads.</param>
public abstract class RecordFeed(SourceId source)
{
    /// <summary>The source this feed reads; the keys it returns belong to it.</summary>
    public SourceId Source { get; } = source;

    /// <summary>Whether the driver commits this feed's pages with <see cref="RecordBatch.Guard"/>: true for a feed whose records are also rewritten by a write-through, so a page fetched before a save cannot revert it.</summary>
    public virtual bool Guard => false;

    /// <summary>Pulls one page.</summary>
    /// <param name="pull">Where to continue, how much and how far back.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The page; an empty page ends the feed.</returns>
    public abstract ValueTask<Result<RecordPage>> Pull(RecordPull pull, CancellationToken cancellationToken);

    /// <summary>Reads the named records again whatever their change time (#4520). The driver names the open pull requests it holds whose 'mergeable' or head branch is still unknown, or whose facts are over an hour old; a feed that can't re-read answers <see cref="RecordReread.None"/>.</summary>
    /// <param name="keys">The records to read again.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The records read, how many of the keys the feed went through, and the error a read ended with.</returns>
    public virtual ValueTask<RecordReread> Reread(IReadOnlyList<RecordKey> keys, CancellationToken cancellationToken) => ValueTask.FromResult(RecordReread.None);

    /// <summary>Reads the named records again, told which head commit the store holds for each key (#4645): a feed may skip what only a new head changes (a pull request's changed paths) for a key whose head is still the stored one. The driver restores what was skipped from the stored record.</summary>
    /// <param name="keys">The records to read again.</param>
    /// <param name="knownHeads">The stored head commit of each key that has one.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The records read, how many of the keys the feed went through, and the error a read ended with.</returns>
    public virtual ValueTask<RecordReread> Reread(IReadOnlyList<RecordKey> keys, IReadOnlyDictionary<RecordKey, string> knownHeads, CancellationToken cancellationToken) => Reread(keys, cancellationToken);
}
