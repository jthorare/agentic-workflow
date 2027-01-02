using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Launch;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Telemetry;

/// <summary>The launches at the daily cap and the owner's approvals (<see cref="TelemetryDatabase"/>, continued; issue 5696). An approval is used in the transaction of the reservation it lets through.</summary>
internal sealed partial class TelemetryDatabase : IExtraUsageStore
{
    private const string AskColumns = "SELECT launch_id, needed_micro_usd, asked_at, expires_at, state, max_micro_usd FROM quota_asks ";

    private const string ListAsksSql = AskColumns + "WHERE asked_at >= @day ORDER BY asked_at, launch_id;";

    private const string GetAskSql = AskColumns + "WHERE launch_id = @launch;";

    private const string SaveAskSql =
        "INSERT INTO quota_asks (launch_id, needed_micro_usd, asked_at, expires_at, state, max_micro_usd) " +
        "VALUES (@launch, @needed, @asked, @expires, @state, @max) " +
        "ON CONFLICT (launch_id) DO UPDATE SET needed_micro_usd = @needed, asked_at = @asked, expires_at = @expires, state = @state, max_micro_usd = @max;";

    private const string DropGrantsSql = "DELETE FROM quota_grants WHERE launch_id = @launch AND consumed_at IS NULL;";

    private const string AddGrantSql = "INSERT INTO quota_grants (id, launch_id, max_micro_usd, created_at) VALUES (@id, @launch, @max, @now);";

    private const string FindGrantSql =
        "SELECT id FROM quota_grants WHERE launch_id = @launch AND max_micro_usd >= @worst AND consumed_at IS NULL AND created_at >= @day LIMIT 1;";

    private const string UseGrantSql = "UPDATE quota_grants SET consumed_at = @now, reservation_id = @reservation WHERE id = @id AND consumed_at IS NULL;";

    private const string UsedSql = "DELETE FROM quota_asks WHERE launch_id = @launch AND state = @approved;";

    // why: an approval whose ask is gone could still let a request past the cap, and the owner would neither see it nor take it back
    private const string FitsAgainSql =
        "DELETE FROM quota_grants WHERE consumed_at IS NULL AND launch_id IN " +
        "(SELECT launch_id FROM quota_asks WHERE launch_id = @launch AND state = @approved AND needed_micro_usd <= @worst); " +
        "DELETE FROM quota_asks WHERE launch_id = @launch AND state IN (@asking, @approved) AND needed_micro_usd <= @worst;";

    private const string PausedSql = "SELECT 1 FROM quota_asks WHERE launch_id = @launch AND state = @paused AND asked_at >= @day;";

    private readonly record struct GrantNeed(string Launch, long WorstMicroUsd, DateTimeOffset Now);

    private readonly record struct GrantUse(GrantNeed Need, string Grant, string Reservation);

    /// <inheritdoc/>
    public Task<Result<ExtraUsageAsk>> RefusedAsync(LaunchId launch, long neededMicroUsd, DateTimeOffset now, CancellationToken cancellationToken) =>
        Guarded<ExtraUsageAsk>(async (conn, tx) =>
        {
            var held = await GetAskAsync(conn, tx, launch, cancellationToken).ConfigureAwait(false);
            var ask = held?.Refused(neededMicroUsd, now) ?? ExtraUsageAsk.New(launch, neededMicroUsd, now);
            await SaveAskAsync(conn, tx, ask, cancellationToken).ConfigureAwait(false);
            if (ask.State == ExtraUsageState.Asking)
            {
                await RunAsync(conn, tx, DropGrantsSql, [("@launch", launch.Value)],
                    cancellationToken).ConfigureAwait(false);   // why: an approval for a smaller request must not outlive the question about a bigger one
            }

            return ask.At(now);
        }, cancellationToken);

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<ExtraUsageAsk>>> ListAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        // why: no gate and no transaction, since every session list reads this and must not wait for a reservation
        try
        {
            var conn = OpenConnection();
            await using (conn.ConfigureAwait(false))
            {
                await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
                var asks = await ReadAsksAsync(conn, tx: null, ListAsksSql, ("@day", DayStart(now)), cancellationToken).ConfigureAwait(false);
                return Results.Success<IReadOnlyList<ExtraUsageAsk>>([.. asks.Select(a => a.At(now))]);
            }
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            return SindriErrors.QuotaUnknown.With($"telemetry.db failed: {ex.Message}");
        }
    }

    /// <inheritdoc/>
    public Task<Result<ExtraUsageAsk>> DecideAsync(ExtraUsageDecision decision, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        return Guarded(async (conn, tx) =>
        {
            if (await GetAskAsync(conn, tx, decision.Launch, cancellationToken).ConfigureAwait(false) is not { } held || !held.IsOf(now))
            {
                return SindriErrors.ExtraUsageUnknown.With("its requests fit the daily cap");
            }

            var decided = held.Decide(decision);
            if (decided.IsSuccess)
            {
                await SaveAskAsync(conn, tx, decided.Value, cancellationToken).ConfigureAwait(false);
                await RunAsync(conn, tx, DropGrantsSql, [("@launch", decision.Launch.Value)], cancellationToken).ConfigureAwait(false);
                if (decided.Value is { State: ExtraUsageState.Approved, MaxMicroUsd: { } max })
                {
                    await RunAsync(conn, tx, AddGrantSql,
                        [("@id", $"g_{Guid.NewGuid():N}"), ("@launch", decision.Launch.Value), ("@max", max), ("@now", now.ToUnixTimeMilliseconds())],
                            cancellationToken).ConfigureAwait(false);
                }
            }

            return decided;
        }, cancellationToken);
    }

    // The approval to use, an empty text when the request fits by itself, or null for no. The owner's pause comes before the room that is left.
    private static async Task<string?> AdmitAsync(SqliteConnection conn, SqliteTransaction tx, GrantNeed need, bool fits, CancellationToken cancellationToken)
    {
        var (launch, day) = (("@launch", (object)need.Launch), ("@day", (object)DayStart(need.Now)));
        if (await FirstAsync(conn, tx, PausedSql, [launch, day, ("@paused", (int)ExtraUsageState.Paused)], cancellationToken).ConfigureAwait(false) is not null)
        {
            return null;
        }

        return fits ? string.Empty : await FirstAsync(conn, tx, FindGrantSql, [launch, day, ("@worst", need.WorstMicroUsd)],
            cancellationToken).ConfigureAwait(false) as string;
    }

    // An ask ends when its approval is used, or when a request as big as the refused one fits. A smaller one that fits says nothing about it.
    private static async Task SettleAskAsync(SqliteConnection conn, SqliteTransaction tx, GrantUse use, CancellationToken cancellationToken)
    {
        var (launch, approved) = (("@launch", (object)use.Need.Launch), ("@approved", (object)(int)ExtraUsageState.Approved));
        if (use.Grant.Length == 0)
        {
            await RunAsync(conn, tx, FitsAgainSql, [launch, approved, ("@asking", (int)ExtraUsageState.Asking), ("@worst", use.Need.WorstMicroUsd)],
                cancellationToken).ConfigureAwait(false);
            return;
        }

        await RunAsync(conn, tx, UseGrantSql, [("@id", use.Grant), ("@reservation", use.Reservation), ("@now", use.Need.Now.ToUnixTimeMilliseconds())],
            cancellationToken).ConfigureAwait(false);
        await RunAsync(conn, tx, UsedSql, [launch, approved], cancellationToken).ConfigureAwait(false);
    }

    private static async Task<object?> FirstAsync(
        SqliteConnection conn, SqliteTransaction tx, string sql, (string Name, object Value)[] values, CancellationToken cancellationToken)
    {
        var cmd = Command(conn, tx, sql, values);
        await using (cmd.ConfigureAwait(false))
        {
            return await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<Result<T>> Guarded<T>(Func<SqliteConnection, SqliteTransaction, Task<Result<T>>> work, CancellationToken cancellationToken)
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
                    var result = await work(conn, tx).ConfigureAwait(false);
                    await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
                    return result;
                }
            }
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            return SindriErrors.QuotaUnknown.With($"telemetry.db failed: {ex.Message}");
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private static async Task<ExtraUsageAsk?> GetAskAsync(SqliteConnection conn, SqliteTransaction tx, LaunchId launch, CancellationToken cancellationToken) =>
        (await ReadAsksAsync(conn, tx, GetAskSql, ("@launch", launch.Value), cancellationToken).ConfigureAwait(false)).FirstOrDefault();

    private static Task SaveAskAsync(SqliteConnection conn, SqliteTransaction tx, ExtraUsageAsk ask, CancellationToken cancellationToken) =>
        RunAsync(conn, tx, SaveAskSql,
            [
                ("@launch", ask.Launch.Value), ("@needed", ask.NeededMicroUsd), ("@asked", ask.AskedAt.ToUnixTimeMilliseconds()),
                ("@expires", ask.ExpiresAt.ToUnixTimeMilliseconds()), ("@state", (int)ask.State), ("@max", ask.MaxMicroUsd is { } max ? max : DBNull.Value),
            ], cancellationToken);

    private static async Task<List<ExtraUsageAsk>> ReadAsksAsync(
        SqliteConnection conn, SqliteTransaction? tx, string sql, (string Name, object Value) key, CancellationToken cancellationToken)
    {
        var cmd = Command(conn, tx, sql, [key]);
        await using (cmd.ConfigureAwait(false))
        {
            var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                var asks = new List<ExtraUsageAsk>();
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    asks.Add(new ExtraUsageAsk(LaunchId.From(reader.GetString(0)), reader.GetInt64(1),
                        DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(2)),
                        DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(3)), (ExtraUsageState)reader.GetInt32(4),
                        await reader.IsDBNullAsync(5, cancellationToken).ConfigureAwait(false) ? null : reader.GetInt64(5)));
                }

                return asks;
            }
        }
    }

    private static async Task RunAsync(
        SqliteConnection conn, SqliteTransaction tx, string sql, (string Name, object Value)[] values, CancellationToken cancellationToken)
    {
        var cmd = Command(conn, tx, sql, values);
        await using (cmd.ConfigureAwait(false))
        {
            _ = await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static SqliteCommand Command(SqliteConnection conn, SqliteTransaction? tx, string sql, (string Name, object Value)[] values)
    {
        var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
#pragma warning disable CA2100 // every caller passes one of the constants above
        cmd.CommandText = sql;
#pragma warning restore CA2100
        foreach (var (name, value) in values)
        {
            _ = cmd.Parameters.AddWithValue(name, value);
        }

        return cmd;
    }

    private static long DayStart(DateTimeOffset now) => new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero).ToUnixTimeMilliseconds();
}
