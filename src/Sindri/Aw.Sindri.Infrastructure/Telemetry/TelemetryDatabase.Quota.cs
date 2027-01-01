using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Ids;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Telemetry;

internal sealed partial class TelemetryDatabase
{
    /// <inheritdoc/>
    public async Task<Result<QuotaReservation>> ReserveAsync(
        string run,
        long worstMicroUsd,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(run);
        if (worstMicroUsd <= 0)
        {
            return SindriErrors.QuotaReservationInvalid.With("A reservation holds an amount above zero.");
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await TryReserveAsync(run, worstMicroUsd, now, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            return SindriErrors.QuotaUnknown.With($"telemetry.db reserve failed: {ex.Message}");
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private async Task<Result<QuotaReservation>> TryReserveAsync(
        string run,
        long worstMicroUsd,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var conn = OpenConnection();
        await using (conn.ConfigureAwait(false))
        {
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
            var tx = await BeginImmediateAsync(conn, cancellationToken).ConfigureAwait(false);
            await using (tx.ConfigureAwait(false))
            {
                var utcDay = now.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var (spent, held) = await GetDayTotalsAsync(conn, tx, utcDay, cancellationToken).ConfigureAwait(false);

                if (spent + held + worstMicroUsd > _dailyCapMicroUsd)
                {
                    await tx.RollbackAsync(cancellationToken).ConfigureAwait(false);
                    return SindriErrors.QuotaCapReached.With(
                        string.Create(CultureInfo.InvariantCulture, $"Spent {spent} and held {held} of {_dailyCapMicroUsd} micro-USD; {worstMicroUsd} more does not fit."));
                }

                var reservation = new QuotaReservation(
                    QuotaReservationId.From($"q_{Guid.NewGuid():N}"),
                    run,
                    FromMicroUsd(worstMicroUsd),
                    now + _leaseTtl,
                    QuotaReservationState.Held);
                await InsertReservationAsync(conn, tx, new ReservationInsert(reservation, utcDay, worstMicroUsd, now), cancellationToken).ConfigureAwait(false);
                await PruneProxyCallsAsync(conn, tx, now, cancellationToken).ConfigureAwait(false);
                await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
                return reservation;
            }
        }
    }

    private readonly record struct ReservationInsert(
        QuotaReservation Reservation,
        string UtcDay,
        long WorstMicroUsd,
        DateTimeOffset Now);

    private static async Task InsertReservationAsync(
        SqliteConnection conn,
        SqliteTransaction tx,
        ReservationInsert insert,
        CancellationToken cancellationToken)
    {
        var cmd = conn.CreateCommand();
        await using (cmd.ConfigureAwait(false))
        {
            cmd.Transaction = tx;
            cmd.CommandText =
                "INSERT INTO quota_reservations (id, run_id, utc_day, worst_micro_usd, actual_micro_usd, state, expires_at, created_at, updated_at) " +
                "VALUES (@id, @run, @day, @worst, 0, @state, @expires, @now, @now);";
            _ = cmd.Parameters.AddWithValue("@id", insert.Reservation.Id.Value);
            _ = cmd.Parameters.AddWithValue("@run", insert.Reservation.Run);
            _ = cmd.Parameters.AddWithValue("@day", insert.UtcDay);
            _ = cmd.Parameters.AddWithValue("@worst", insert.WorstMicroUsd);
            _ = cmd.Parameters.AddWithValue("@state", (int)QuotaReservationState.Held);
            _ = cmd.Parameters.AddWithValue("@expires", insert.Reservation.ExpiresAt.ToUnixTimeMilliseconds());
            _ = cmd.Parameters.AddWithValue("@now", insert.Now.ToUnixTimeMilliseconds());
            _ = await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    public async Task<bool> HeartbeatAsync(
        QuotaReservationId id,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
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
                    var cmd = conn.CreateCommand();
                    await using (cmd.ConfigureAwait(false))
                    {
                        cmd.Transaction = tx;
                        cmd.CommandText =
                            "UPDATE quota_reservations SET expires_at = @newExpires, updated_at = @now " +
                            "WHERE id = @id AND state = @held AND expires_at > @now;";
                        _ = cmd.Parameters.AddWithValue("@id", id.Value);
                        _ = cmd.Parameters.AddWithValue("@held", (int)QuotaReservationState.Held);
                        _ = cmd.Parameters.AddWithValue("@newExpires", (now + _leaseTtl).ToUnixTimeMilliseconds());
                        _ = cmd.Parameters.AddWithValue("@now", now.ToUnixTimeMilliseconds());
                        var updated = await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
                        return updated > 0;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    // Database states 0 and 1 hold capacity. State 2 is already used by settled rows.
    private const int AbortingState = 0;

    public Task<bool> SettleCallAsync(QuotaReservationId id, ProxyCallRecord call, CancellationToken cancellationToken) =>
        ReleaseAsync(id, call.CostMicroUsd, ((int)QuotaReservationState.Held, 2, call), call.CreatedAt, cancellationToken);

    /// <inheritdoc/>
    public Task<bool> SettleAsync(
        QuotaReservationId id,
        long actualMicroUsd,
        DateTimeOffset now,
        CancellationToken cancellationToken = default) =>
        ReleaseAsync(id, actualMicroUsd, ((int)QuotaReservationState.Held, 2, null), now, cancellationToken);

    /// <inheritdoc/>
    public Task<bool> AbortedAsync(
        QuotaReservationId id,
        long actualMicroUsd,
        DateTimeOffset now,
        CancellationToken cancellationToken = default) =>
        ReleaseAsync(id, actualMicroUsd, (AbortingState, 3, null), now, cancellationToken);

    /// <inheritdoc/>
    public async Task<int> ReconcileOnStartupAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var conn = OpenConnection();
            await using (conn.ConfigureAwait(false))
            {
                await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
                return await ReconcileHeldToAbortingAsync(conn, now, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private async Task<bool> ReleaseAsync(
        QuotaReservationId id,
        long actualMicroUsd, (int Expected, int Target, ProxyCallRecord? Call) transition,
        DateTimeOffset now, CancellationToken cancellationToken)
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
                    var updated = await UpdateReservationAsync(conn, tx, id, (transition.Expected, transition.Target, actualMicroUsd, now), cancellationToken).ConfigureAwait(false);
                    if (updated > 0 && transition.Call is { } call)
                    {
                        await InsertProxyCallAsync(conn, tx, call, cancellationToken).ConfigureAwait(false);
                    }
                    await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
                    return updated > 0;
                }
            }
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private static async Task<int> UpdateReservationAsync(SqliteConnection conn, SqliteTransaction tx, QuotaReservationId id,
        (int Expected, int Target, long Actual, DateTimeOffset Now) transition, CancellationToken cancellationToken)
    {
        var cmd = conn.CreateCommand();
        await using (cmd.ConfigureAwait(false))
        {
            cmd.Transaction = tx;
            cmd.CommandText =
                "UPDATE quota_reservations SET state = @targetState, actual_micro_usd = @actual, updated_at = @now " +
                "WHERE id = @id AND state = @expectedState;";
            _ = cmd.Parameters.AddWithValue("@id", id.Value);
            _ = cmd.Parameters.AddWithValue("@expectedState", transition.Expected);
            _ = cmd.Parameters.AddWithValue("@targetState", transition.Target);
            _ = cmd.Parameters.AddWithValue("@actual", Math.Max(0L, transition.Actual));
            _ = cmd.Parameters.AddWithValue("@now", transition.Now.ToUnixTimeMilliseconds());
            return await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<int> ReconcileHeldToAbortingAsync(SqliteConnection conn, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var tx = await BeginImmediateAsync(conn, cancellationToken).ConfigureAwait(false);
        await using (tx.ConfigureAwait(false))
        {
            var cmd = conn.CreateCommand();
            await using (cmd.ConfigureAwait(false))
            {
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE quota_reservations SET state = @aborting, updated_at = @now WHERE state = @held;";
                _ = cmd.Parameters.AddWithValue("@held", (int)QuotaReservationState.Held);
                _ = cmd.Parameters.AddWithValue("@aborting", AbortingState);
                _ = cmd.Parameters.AddWithValue("@now", now.ToUnixTimeMilliseconds());
                var count = await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
                return count;
            }
        }
    }

    private static async Task<(long Spent, long Held)> GetDayTotalsAsync(
        SqliteConnection conn,
        SqliteTransaction tx,
        string utcDay,
        CancellationToken cancellationToken)
    {
        var cmd = conn.CreateCommand();
        await using (cmd.ConfigureAwait(false))
        {
            cmd.Transaction = tx;
            cmd.CommandText =
                "SELECT " +
                "COALESCE(SUM(CASE WHEN state IN (2, 3) THEN actual_micro_usd ELSE 0 END), 0), " +
                "COALESCE(SUM(CASE WHEN state IN (0, 1) THEN worst_micro_usd ELSE 0 END), 0) " +
                "FROM quota_reservations WHERE utc_day = @day;";
            _ = cmd.Parameters.AddWithValue("@day", utcDay);
            var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    return (0L, 0L);
                }

                return (reader.GetInt64(0), reader.GetInt64(1));
            }
        }
    }

    private static async Task<SqliteTransaction> BeginImmediateAsync(SqliteConnection conn, CancellationToken cancellationToken)
    {
        var tx = (SqliteTransaction)await conn.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken).ConfigureAwait(false);
        return tx;
    }
}
