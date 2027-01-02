using System.Globalization;
using Aw.Sindri.Core.Billing;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Telemetry;

internal sealed partial class TelemetryDatabase
{
    // why: a call and an approval name their reservation, so the reservations go last and one day later
    private const string PruneSql =
        "DELETE FROM proxy_calls WHERE created_at < @before; DELETE FROM quota_grants WHERE created_at < @before; " +
        "DELETE FROM quota_asks WHERE asked_at < @before; DELETE FROM quota_reservations WHERE utc_day < @day;";

    // Every reservation calls it under the gate; it deletes with the first one after a start and of each UTC day.
    private async Task PruneAsync(SqliteConnection conn, SqliteTransaction tx, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (_prunedDay == now.UtcDateTime.Date)
        {
            return;
        }

        var before = now.AddDays(-DefaultRetentionDays);
        await RunAsync(conn, tx, PruneSql,
            [("@before", before.ToUnixTimeMilliseconds()), ("@day", before.AddDays(-1).UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))],
            cancellationToken).ConfigureAwait(false);
        _prunedDay = now.UtcDateTime.Date;
    }

    private static async Task InsertProxyCallAsync(
        SqliteConnection conn,
        SqliteTransaction tx,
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
