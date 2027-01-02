using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Ids;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Telemetry;

/// <summary>A reservation in one transaction (<see cref="TelemetryDatabase"/>, continued): it fits the cap, or uses the owner's approval for its launch.</summary>
internal sealed partial class TelemetryDatabase
{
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

                var grant = await AdmitAsync(conn, tx, new GrantNeed(run, worstMicroUsd, now),
                    spent + held + worstMicroUsd <= _dailyCapMicroUsd, cancellationToken).ConfigureAwait(false);
                if (grant is null)
                {
                    await tx.RollbackAsync(cancellationToken).ConfigureAwait(false);
                    return SindriErrors.QuotaCapReached.With(
                        string.Create(CultureInfo.InvariantCulture,
                            $"Spent {spent} and held {held} of {_dailyCapMicroUsd} micro-USD; {worstMicroUsd} more does not fit, or the owner paused it."));
                }

                var reservation = new QuotaReservation(
                    QuotaReservationId.From($"q_{Guid.NewGuid():N}"),
                    run,
                    FromMicroUsd(worstMicroUsd),
                    now + _leaseTtl,
                    QuotaReservationState.Held);
                await InsertReservationAsync(conn, tx, new ReservationInsert(reservation, utcDay, worstMicroUsd, now), cancellationToken).ConfigureAwait(false);
                await SettleAskAsync(conn, tx, new GrantUse(new GrantNeed(run, worstMicroUsd, now), grant, reservation.Id.Value),
                    cancellationToken).ConfigureAwait(false);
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
}
