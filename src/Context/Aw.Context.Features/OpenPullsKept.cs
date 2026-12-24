using Aw.Context.Core.Records;
using Aw.Kernel;

namespace Aw.Context.Features;

/// <summary>
/// The open pull request records, kept in memory while the record store's stamps stay the same (Sindri issue 6000). A board read and the Reviews list each ask for all of them,
/// and finding them means walking every stored record. Each read asks the store for its stamps, a one-row query: a committed page that writes or removes a record moves them,
/// and the next read lists the records again. A record read again unchanged moves only its sync time, which is not kept fresh here.
/// </summary>
internal sealed class OpenPullsKept
{
    private Kept? _kept;

    /// <summary>The open pull request records of every audience.</summary>
    /// <param name="records">The record store, for its stamps.</param>
    /// <param name="list">Lists the records from the store.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The records, or the error of a read.</returns>
    public async ValueTask<Result<IReadOnlyList<StoredRecord>>> Read(IRecordStore records, Func<CancellationToken, ValueTask<Result<IReadOnlyList<StoredRecord>>>> list, CancellationToken cancellationToken)
    {
        var stamps = await records.Stamps(cancellationToken).ConfigureAwait(false);
        if (stamps.IsError)
        {
            return stamps.Error;
        }

        if (Volatile.Read(ref _kept) is { } kept && kept.Stamps == stamps.Value)
        {
            return Results.Success(kept.Pulls);
        }

        var listed = await list(cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed;
        }

        // why: the records were listed after the stamps were read, so a commit in between makes them newer than the stamps; they are kept only when the stamps did not move
        var after = await records.Stamps(cancellationToken).ConfigureAwait(false);
        if (after.IsSuccess && after.Value == stamps.Value)
        {
            Volatile.Write(ref _kept, new Kept(stamps.Value, listed.Value));
        }

        return listed;
    }

    private sealed record Kept(StoreStamps Stamps, IReadOnlyList<StoredRecord> Pulls);
}
