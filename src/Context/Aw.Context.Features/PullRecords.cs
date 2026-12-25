using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Features;

/// <summary>The stored GitHub pull request records behind <see cref="ContextReads"/>: every open or draft one, and one by its key.</summary>
/// <param name="records">The record store.</param>
/// <param name="kept">Keeps the open ones between reads; null lists them from the store on every read.</param>
internal sealed class PullRecords(IRecordStore records, OpenPullsKept? kept = null)
{
    /// <summary>Every open and draft pull request the store holds, whoever may read it: the caller applies its audience.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The records in key order, or the error of a read.</returns>
    public async ValueTask<Result<IReadOnlyList<StoredRecord>>> Open(CancellationToken cancellationToken) =>
        kept is null ? await ListOpen(cancellationToken).ConfigureAwait(false) : await kept.Read(records, ListOpen, cancellationToken).ConfigureAwait(false);

    /// <summary>One record by its key.</summary>
    /// <param name="key">The record's key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The record, null when the store holds none, or the read's error.</returns>
    public ValueTask<Result<StoredRecord?>> Get(RecordKey key, CancellationToken cancellationToken) => records.Get(key, cancellationToken);

    /// <summary>The records of many keys, in one read.</summary>
    /// <param name="keys">The keys.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The records the store has, or the read's error.</returns>
    public ValueTask<Result<IReadOnlyList<StoredRecord>>> GetMany(IReadOnlyList<RecordKey> keys, CancellationToken cancellationToken) => records.GetMany(keys, cancellationToken);

    private async ValueTask<Result<IReadOnlyList<StoredRecord>>> ListOpen(CancellationToken cancellationToken)
    {
        const int pageSize = 500;
        var pulls = new List<StoredRecord>();
        RecordKey? after = null;
        while (true)
        {
            var page = await records.List(new RecordFilter(SourceId.From("github"), Repo: null, RecordKind.Pr, States: [RecordState.Open, RecordState.Draft]), after, pageSize, cancellationToken).ConfigureAwait(false);
            if (page.IsError)
            {
                return page.Error;
            }

            pulls.AddRange(page.Value);
            if (page.Value.Count < pageSize)
            {
                return pulls;
            }

            after = page.Value[^1].Key;
        }
    }
}
