using Aw.Context.Infrastructure.Store;
using Aw.Kernel;
using Aw.Kernel.Data;

namespace Aw.Context.Infrastructure.Graph;

/// <content>
/// The deletion of old versions (#7277). One version of a large map is hundreds of thousands of rows: in one transaction that
/// holds the write lock for tens of seconds and writes a log as large as the version. So a version is first taken out of
/// every read in a transaction of its own, then emptied in batches with a pause after each.
/// </content>
internal sealed partial class GraphWrites
{
    /// <summary>
    /// Deletes retained versions (never a current, draft or building one) with their graphs, and finishes what an earlier call
    /// was stopped in. A reader sees each version whole or not at all. It stops early, without an error, when the log is full:
    /// the next call goes on.
    /// </summary>
    public async ValueTask<Result<int>> Delete(IReadOnlyList<int> versions, DeletionPace pace, CancellationToken cancellationToken)
    {
        var left = await Doomed(cancellationToken).ConfigureAwait(false);
        if (left.IsError)
        {
            return left.Error;
        }

        var total = 0;
        foreach (var version in left.Value.Concat(versions))
        {
            var deleted = await Delete(version, pace, cancellationToken).ConfigureAwait(false);
            if (deleted.IsError)
            {
                return deleted.Error;
            }

            total += deleted.Value;
            if (pace.LogFull())
            {
                break;
            }
        }

        return total;
    }

    // 1 when this call took the version's row, 0 when the version was never one to delete.
    private async ValueTask<Result<int>> Delete(int version, DeletionPace pace, CancellationToken cancellationToken)
    {
        var doomed = await Run([One(GraphSql.Doom, version)], returnsId: false, cancellationToken).ConfigureAwait(false);
        if (doomed.IsError)
        {
            return doomed.Error;
        }

        foreach (var sql in new[] { GraphSql.DeleteDoomedEdges, GraphSql.DeleteDoomedNodes })
        {
            var emptied = await Empty(sql, version, pace, cancellationToken).ConfigureAwait(false);
            if (emptied.IsError || !emptied.Value)
            {
                return emptied.IsError ? emptied.Error : 0;
            }
        }

        var dropped = await Run([One(GraphSql.DeleteDoomed, version)], returnsId: false, cancellationToken).ConfigureAwait(false);
        return dropped.IsError ? dropped.Error : (int)dropped.Value;
    }

    // True when no row of the kind is left; false when the log got full first. At least one batch always runs, so a later
    // call gets on, and its write lets SQLite start the log afresh.
    private async ValueTask<Result<bool>> Empty(string sql, int version, DeletionPace pace, CancellationToken cancellationToken)
    {
        // a version that isn't doomed has no rows to take: the batch statements name only the version, so ask first
        var doomed = await Doomed(cancellationToken).ConfigureAwait(false);
        if (doomed.IsError || !doomed.Value.Contains(version))
        {
            return doomed.IsError ? doomed.Error : true;
        }

        while (true)
        {
            var batch = await Run(
                [new SqlStatement(sql, c => c.Bind("$v", (long)version).Bind("$n", (long)pace.Batch))],
                returnsId: false,
                cancellationToken).ConfigureAwait(false);
            if (batch.IsError || batch.Value < pace.Batch)
            {
                return batch.IsError ? batch.Error : true;
            }

            if (pace.LogFull())
            {
                return false;
            }

            await Task.Delay(pace.Pause, cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask<Result<IReadOnlyList<int>>> Doomed(CancellationToken cancellationToken)
    {
        var begun = await sessions.BeginSession(cancellationToken).ConfigureAwait(false);
        if (begun.IsError)
        {
            return ContextDatabase.Translate(begun.Error);
        }

        await using (begun.Value.ConfigureAwait(false))
        {
            var ids = await SqliteQueries.List(begun.Value, new SqlStatement(GraphSql.SelectDoomed), GraphRows.Id, cancellationToken).ConfigureAwait(false);
            return ids.IsError ? ContextDatabase.Translate(ids.Error) : Results.Success<IReadOnlyList<int>>([.. ids.Value.Select(static id => (int)id)]);
        }
    }

    private static SqlStatement One(string sql, int version) => new(sql, c => c.Bind("$v", (long)version));
}
