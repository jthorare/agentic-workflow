using Aw.Sindri.Core.Billing;

namespace Aw.Sindri.Infrastructure.Telemetry;

internal sealed partial class TelemetryDatabase
{
    private async Task RunWriterLoopAsync(CancellationToken cancellationToken)
    {
        var batch = new List<ProxyCallRecord>(32);
        while (await _callChannel.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
        {
            while (batch.Count < 32 && _callChannel.Reader.TryRead(out var item))
            {
                batch.Add(item);
            }

            if (batch.Count > 0)
            {
                await WriteProxyCallBatchAsync(batch, cancellationToken).ConfigureAwait(false);
                batch.Clear();
            }
        }
    }

    private async Task WriteProxyCallBatchAsync(IReadOnlyList<ProxyCallRecord> batch, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var conn = OpenConnection();
            await using (conn.ConfigureAwait(false))
            {
                await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
                var tx = await BeginImmediateAsync(conn, cancellationToken).ConfigureAwait(false);
                await using (tx.ConfigureAwait(false))
                {
                    foreach (var r in batch)
                    {
                        await InsertProxyCallAsync(conn, tx, r, cancellationToken).ConfigureAwait(false);
                    }

                    await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    // Every reservation calls it under the gate; it deletes with the first one after a start and of each UTC day.
    private async Task PruneProxyCallsAsync(
        Microsoft.Data.Sqlite.SqliteConnection conn,
        Microsoft.Data.Sqlite.SqliteTransaction tx,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (_prunedDay == now.UtcDateTime.Date)
        {
            return;
        }

        var cmd = conn.CreateCommand();
        await using (cmd.ConfigureAwait(false))
        {
            cmd.Transaction = tx;
            cmd.CommandText = "DELETE FROM proxy_calls WHERE created_at < @before;";
            _ = cmd.Parameters.AddWithValue("@before", now.AddDays(-DefaultRetentionDays).ToUnixTimeMilliseconds());
            _ = await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        _prunedDay = now.UtcDateTime.Date;
    }

    private static async Task InsertProxyCallAsync(
        Microsoft.Data.Sqlite.SqliteConnection conn,
        Microsoft.Data.Sqlite.SqliteTransaction tx,
        ProxyCallRecord r,
        CancellationToken cancellationToken)
    {
        var cmd = conn.CreateCommand();
        await using (cmd.ConfigureAwait(false))
        {
            cmd.Transaction = tx;
            cmd.CommandText =
                "INSERT OR IGNORE INTO proxy_calls " +
                "(request_id, launch_id, provider, model, input_tokens, output_tokens, cache_read_tokens, cache_write_tokens, cost_micro_usd, reservation_id, error_summary, created_at) " +
                "VALUES (@req, @launch, @prov, @model, @inTok, @outTok, @crTok, @cwTok, @cost, @resId, @err, @at);";
            _ = cmd.Parameters.AddWithValue("@req", r.RequestId);
            _ = cmd.Parameters.AddWithValue("@launch", r.LaunchId);
            _ = cmd.Parameters.AddWithValue("@prov", r.Provider);
            _ = cmd.Parameters.AddWithValue("@model", r.Model);
            _ = cmd.Parameters.AddWithValue("@inTok", r.InputTokens);
            _ = cmd.Parameters.AddWithValue("@outTok", r.OutputTokens);
            _ = cmd.Parameters.AddWithValue("@crTok", r.CacheReadTokens);
            _ = cmd.Parameters.AddWithValue("@cwTok", r.CacheWriteTokens);
            _ = cmd.Parameters.AddWithValue("@cost", r.CostMicroUsd);
            _ = cmd.Parameters.AddWithValue("@resId", (object?)r.ReservationId ?? DBNull.Value);
            var err = r.ErrorSummary is { Length: > MaxErrorSummaryLength }
                ? r.ErrorSummary[..MaxErrorSummaryLength]
                : r.ErrorSummary;
            _ = cmd.Parameters.AddWithValue("@err", (object?)err ?? DBNull.Value);
            _ = cmd.Parameters.AddWithValue("@at", r.CreatedAt.ToUnixTimeMilliseconds());
            _ = await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
