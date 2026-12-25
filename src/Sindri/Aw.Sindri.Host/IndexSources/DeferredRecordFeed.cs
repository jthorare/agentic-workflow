using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Kernel;

namespace Aw.Sindri.Host.IndexSources;

/// <summary>
/// A record feed that is opened on its first read, not when the feeds are listed. Every status read lists them, and opening one may run 'gh' for a token (#6287).
/// A feed that can't be opened ends each read with that error, so its source keeps a status row that says why.
/// </summary>
/// <param name="source">The source this feed reads.</param>
/// <param name="open">Opens the feed; run once, at the first read.</param>
internal sealed class DeferredRecordFeed(SourceId source, Func<Result<RecordFeed>> open) : RecordFeed(source)
{
    private readonly Lazy<Result<RecordFeed>> _feed = new(open);

    /// <inheritdoc />
    public override ValueTask<Result<RecordPage>> Pull(RecordPull pull, CancellationToken cancellationToken) =>
        _feed.Value is { IsError: true } failed ? ValueTask.FromResult<Result<RecordPage>>(failed.Error) : _feed.Value.Value.Pull(pull, cancellationToken);

    /// <inheritdoc />
    public override ValueTask<RecordReread> Reread(IReadOnlyList<RecordKey> keys, CancellationToken cancellationToken) =>
        _feed.Value is { IsError: true } failed ? ValueTask.FromResult(new RecordReread([], 0, failed.Error)) : _feed.Value.Value.Reread(keys, cancellationToken);

    /// <inheritdoc />
    public override ValueTask<RecordReread> Reread(IReadOnlyList<RecordKey> keys, IReadOnlyDictionary<RecordKey, string> knownHeads, CancellationToken cancellationToken) =>
        _feed.Value is { IsError: true } failed ? ValueTask.FromResult(new RecordReread([], 0, failed.Error)) : _feed.Value.Value.Reread(keys, knownHeads, cancellationToken);
}
