using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Features.SyncSources;

/// <summary>
/// Keeps the <see cref="FinishedRun"/> in the record store, as the cursor of a `source_cursor` row of its own (beside <see cref="IndexSync.DecisionsRun"/>'s): it is no feed, so no tick or status row reads it as one.
/// </summary>
/// <param name="records">The record store.</param>
/// <param name="clock">The clock.</param>
internal sealed class FinishedRuns(IRecordStore records, TimeProvider clock)
{
    private static readonly SourceId _row = SourceId.From("concept-synthesis");

    /// <summary>The last finished run, when this one would see the same: the same digest and no vector above its watermark. Reads at most one vector.</summary>
    /// <param name="seen">This run's <see cref="FinishedRun.Digest"/>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The run, or null when something changed or no run finished since the last <see cref="Clear"/>.</returns>
    public async ValueTask<Result<FinishedRun?>> Same(string seen, CancellationToken cancellationToken)
    {
        var kept = await records.Position(_row, cancellationToken).ConfigureAwait(false);
        if (kept.IsError)
        {
            return kept.Error;
        }

        if (FinishedRun.Read(kept.Value.Cursor) is not { } last || !string.Equals(last.Seen, seen, StringComparison.Ordinal))
        {
            return Results.Success<FinishedRun?>(value: null);
        }

        var newer = await records.Vectors(VectorSpace.Chunk, last.Watermark, limit: 1, cancellationToken).ConfigureAwait(false);
        return newer.IsError ? newer.Error : Results.Success(newer.Value.Count == 0 ? last : null);
    }

    /// <summary>Forgets the last finished run. A run does it before it changes a concept, so one that is cut off or leaves work never passes for the finished run before it.</summary>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The error, or null.</returns>
    public ValueTask<Error?> Clear(CancellationToken cancellationToken) => Write(SyncPosition.Start, cancellationToken);

    /// <summary>Keeps a run that finished.</summary>
    /// <param name="run">The run.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The error, or null.</returns>
    public ValueTask<Error?> Save(FinishedRun run, CancellationToken cancellationToken) => Write(SyncPosition.Start with { Cursor = run.ToCursor() }, cancellationToken);

    private async ValueTask<Error?> Write(SyncPosition position, CancellationToken cancellationToken)
    {
        var written = await records.Commit(new RecordBatch(_row, [], [], position, clock.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        return written.IsError ? written.Error : null;
    }
}
