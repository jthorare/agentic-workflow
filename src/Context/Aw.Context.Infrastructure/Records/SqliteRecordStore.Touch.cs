using Aw.Context.Core.Records;
using Aw.Kernel;
using Aw.Kernel.Data;

namespace Aw.Context.Infrastructure.Records;

/// <summary>The commit's writes that move a record's sync time and nothing else (#4520).</summary>
internal sealed partial class SqliteRecordStore
{
    // An unchanged record still gets its changed side rows, and its sync time moves: the sync time says when a sync last read it, so the pull request re-read goes round the open ones (#4520).
    private async ValueTask<Error?> KeepUnchanged(SqliteUnitOfWork session, RecordWrite write, CancellationToken cancellationToken)
    {
        var side = await WriteChangedSide(session, write, cancellationToken).ConfigureAwait(false);
        return side.IsError
            ? side.Error
            : await Exec(session, RecordSql.TouchSynced, c => c.Bind("@key", write.Record.Key.Value).Bind("@synced", write.Record.SyncedAt), cancellationToken).ConfigureAwait(false);
    }

    // A key the sync asked its feed for and got no record back: only its sync time moves, so the re-read asks for others next.
    private static async ValueTask<Error?> TouchAsked(SqliteUnitOfWork session, RecordBatch batch, CancellationToken cancellationToken)
    {
        foreach (var asked in batch.Touched)
        {
            if (await Exec(session, RecordSql.TouchAsked, c => c.Bind("@key", asked.Value).Bind("@source", batch.Source.Value).Bind("@synced", batch.At), cancellationToken).ConfigureAwait(false) is { } failure)
            {
                return failure;
            }
        }

        return null;
    }
}
