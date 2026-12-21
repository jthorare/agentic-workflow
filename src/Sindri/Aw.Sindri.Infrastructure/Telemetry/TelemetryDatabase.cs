using System.Globalization;
using System.Threading.Channels;
using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Ids;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Telemetry;

/// <summary>
/// Record of a single proxied LLM API call persisted to <c>telemetry.db</c>.
/// Prompt and response bodies are never stored.
/// </summary>
public sealed record ProxyCallRecord(
    string RequestId,
    string LaunchId,
    string Provider,
    string Model,
    long InputTokens,
    long OutputTokens,
    long CacheReadTokens,
    long CacheWriteTokens,
    long CostMicroUsd,
    string? ReservationId,
    string? ErrorSummary,
    DateTimeOffset CreatedAt);

/// <summary>
/// Manages <c>telemetry.db</c> (<c>proxy_calls</c>, <c>quota_reservations</c>, <c>quota_grants</c>)
/// and implements <see cref="IQuotaLedgerStore"/> with <see cref="SemaphoreSlim"/> async gating,
/// <c>BEGIN IMMEDIATE</c> settlement, UTC day-boundary reset, and single-writer <see cref="Channel{T}"/> batching.
/// </summary>
public sealed class TelemetryDatabase : IQuotaLedgerStore, IAsyncDisposable
{
    public const int CurrentVersion = 1;
    public const int DefaultLeaseTtlSeconds = 90;
    public const int DefaultRetentionDays = 30;
    public const int MaxErrorSummaryLength = 256;

    private readonly string _dbPath;
    private readonly long _dailyCapMicroUsd;
    private readonly TimeSpan _leaseTtl;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Channel<ProxyCallRecord> _callChannel = Channel.CreateUnbounded<ProxyCallRecord>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
    private readonly CancellationTokenSource _disposeCts = new();
    private readonly Task _writerTask;
    private bool _disposed;

    public TelemetryDatabase(string dbPath, decimal dailyCapUsd, TimeSpan? leaseTtl = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(dbPath);
        _dbPath = dbPath;
        _dailyCapMicroUsd = ToMicroUsd(dailyCapUsd);
        _leaseTtl = leaseTtl ?? TimeSpan.FromSeconds(DefaultLeaseTtlSeconds);
        _writerTask = Task.Run(() => RunWriterLoopAsync(_disposeCts.Token));
    }

    /// <summary>Initializes the database schema and runs startup crash reconciliation (<c>Held</c> -&gt; <c>Aborting</c>).</summary>
    public async Task<Result<Unit>> InitializeAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var dir = Path.GetDirectoryName(_dbPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }
            }

            await using var conn = OpenConnection();
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
            await ConfigurePragmasAsync(conn, cancellationToken).ConfigureAwait(false);
            await MigrateAsync(conn, cancellationToken).ConfigureAwait(false);
            ApplyOwnerOnlyPermissions(_dbPath);
            await ReconcileHeldToAbortingAsync(conn, now, cancellationToken).ConfigureAwait(false);
            return Unit.Value;
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            return SindriErrors.QuotaUnknown.With($"telemetry.db unavailable: {ex.Message}");
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Enqueues a proxy call record for single-writer batched persistence.</summary>
    public ValueTask EnqueueProxyCallAsync(ProxyCallRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        return _callChannel.Writer.WriteAsync(record, cancellationToken);
    }

    /// <summary>Flushes any queued proxy call records immediately.</summary>
    public async Task FlushProxyCallsAsync(CancellationToken cancellationToken = default)
    {
        var batch = new List<ProxyCallRecord>();
        while (_callChannel.Reader.TryRead(out var item))
        {
            batch.Add(item);
        }

        if (batch.Count > 0)
        {
            await WriteProxyCallBatchAsync(batch, cancellationToken).ConfigureAwait(false);
        }
    }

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
            await using var conn = OpenConnection();
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var tx = await BeginImmediateAsync(conn, cancellationToken).ConfigureAwait(false);

            var utcDay = now.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var (spent, held) = await GetDayTotalsAsync(conn, tx, utcDay, cancellationToken).ConfigureAwait(false);

            if (spent + held + worstMicroUsd > _dailyCapMicroUsd)
            {
                await tx.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return SindriErrors.QuotaCapReached.With(
                    string.Create(CultureInfo.InvariantCulture, $"Spent {spent} and held {held} of {_dailyCapMicroUsd} micro-USD; {worstMicroUsd} more does not fit."));
            }

            var id = $"q_{Guid.NewGuid():N}";
            var expiresAt = now + _leaseTtl;

            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText =
                "INSERT INTO quota_reservations (id, run_id, utc_day, worst_micro_usd, actual_micro_usd, state, expires_at, created_at, updated_at) " +
                "VALUES (@id, @run, @day, @worst, 0, @state, @expires, @now, @now);";
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@run", run);
            cmd.Parameters.AddWithValue("@day", utcDay);
            cmd.Parameters.AddWithValue("@worst", worstMicroUsd);
            cmd.Parameters.AddWithValue("@state", (int)QuotaReservationState.Held);
            cmd.Parameters.AddWithValue("@expires", expiresAt.ToUnixTimeMilliseconds());
            cmd.Parameters.AddWithValue("@now", now.ToUnixTimeMilliseconds());
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            return new QuotaReservation(
                QuotaReservationId.From(id),
                run,
                FromMicroUsd(worstMicroUsd),
                expiresAt,
                QuotaReservationState.Held);
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            return SindriErrors.QuotaUnknown.With($"telemetry.db reserve failed: {ex.Message}");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> HeartbeatAsync(
        QuotaReservationId id,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var conn = OpenConnection();
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var tx = await BeginImmediateAsync(conn, cancellationToken).ConfigureAwait(false);

            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText =
                "UPDATE quota_reservations SET expires_at = @newExpires, updated_at = @now " +
                "WHERE id = @id AND state = @held AND expires_at > @now;";
            cmd.Parameters.AddWithValue("@id", id.Value);
            cmd.Parameters.AddWithValue("@held", (int)QuotaReservationState.Held);
            cmd.Parameters.AddWithValue("@newExpires", (now + _leaseTtl).ToUnixTimeMilliseconds());
            cmd.Parameters.AddWithValue("@now", now.ToUnixTimeMilliseconds());
            var updated = await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            return updated > 0;
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<bool> SettleAsync(
        QuotaReservationId id,
        long actualMicroUsd,
        DateTimeOffset now,
        CancellationToken cancellationToken = default) =>
        ReleaseAsync(id, actualMicroUsd, QuotaReservationState.Held, 2, now, cancellationToken);

    public Task<bool> AbortedAsync(
        QuotaReservationId id,
        long actualMicroUsd,
        DateTimeOffset now,
        CancellationToken cancellationToken = default) =>
        ReleaseAsync(id, actualMicroUsd, QuotaReservationState.Aborting, 3, now, cancellationToken);

    public async Task<int> ReconcileOnStartupAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var conn = OpenConnection();
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
            return await ReconcileHeldToAbortingAsync(conn, now, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _callChannel.Writer.TryComplete();
        await _disposeCts.CancelAsync().ConfigureAwait(false);
        try
        {
            await _writerTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Expected on shutdown.
        }

        _disposeCts.Dispose();
        _gate.Dispose();
    }

    public static long ToMicroUsd(decimal usd) => decimal.ToInt64(decimal.Round(usd * 1_000_000m, 0, MidpointRounding.AwayFromZero));

    public static decimal FromMicroUsd(long microUsd) => microUsd / 1_000_000m;

    private async Task<bool> ReleaseAsync(
        QuotaReservationId id,
        long actualMicroUsd,
        QuotaReservationState expectedState,
        int targetState,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var conn = OpenConnection();
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var tx = await BeginImmediateAsync(conn, cancellationToken).ConfigureAwait(false);

            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText =
                "UPDATE quota_reservations SET state = @targetState, actual_micro_usd = @actual, updated_at = @now " +
                "WHERE id = @id AND state = @expectedState;";
            cmd.Parameters.AddWithValue("@id", id.Value);
            cmd.Parameters.AddWithValue("@expectedState", (int)expectedState);
            cmd.Parameters.AddWithValue("@targetState", targetState);
            cmd.Parameters.AddWithValue("@actual", Math.Max(0L, actualMicroUsd));
            cmd.Parameters.AddWithValue("@now", now.ToUnixTimeMilliseconds());
            var updated = await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            return updated > 0;
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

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
            await using var conn = OpenConnection();
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var tx = await BeginImmediateAsync(conn, cancellationToken).ConfigureAwait(false);

            foreach (var r in batch)
            {
                await using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText =
                    "INSERT OR IGNORE INTO proxy_calls " +
                    "(request_id, launch_id, provider, model, input_tokens, output_tokens, cache_read_tokens, cache_write_tokens, cost_micro_usd, reservation_id, error_summary, created_at) " +
                    "VALUES (@req, @launch, @prov, @model, @inTok, @outTok, @crTok, @cwTok, @cost, @resId, @err, @at);";
                cmd.Parameters.AddWithValue("@req", r.RequestId);
                cmd.Parameters.AddWithValue("@launch", r.LaunchId);
                cmd.Parameters.AddWithValue("@prov", r.Provider);
                cmd.Parameters.AddWithValue("@model", r.Model);
                cmd.Parameters.AddWithValue("@inTok", r.InputTokens);
                cmd.Parameters.AddWithValue("@outTok", r.OutputTokens);
                cmd.Parameters.AddWithValue("@crTok", r.CacheReadTokens);
                cmd.Parameters.AddWithValue("@cwTok", r.CacheWriteTokens);
                cmd.Parameters.AddWithValue("@cost", r.CostMicroUsd);
                cmd.Parameters.AddWithValue("@resId", (object?)r.ReservationId ?? DBNull.Value);
                var err = r.ErrorSummary is { Length: > MaxErrorSummaryLength }
                    ? r.ErrorSummary[..MaxErrorSummaryLength]
                    : r.ErrorSummary;
                cmd.Parameters.AddWithValue("@err", (object?)err ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@at", r.CreatedAt.ToUnixTimeMilliseconds());
                await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private SqliteConnection OpenConnection() =>
        new(new SqliteConnectionStringBuilder
        {
            DataSource = _dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false
        }.ToString());

    private static async Task ConfigurePragmasAsync(SqliteConnection conn, CancellationToken cancellationToken)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode = WAL; PRAGMA busy_timeout = 5000; PRAGMA foreign_keys = ON;";
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task MigrateAsync(SqliteConnection conn, CancellationToken cancellationToken)
    {
        await using var verCmd = conn.CreateCommand();
        verCmd.CommandText = "PRAGMA user_version;";
        var version = Convert.ToInt32(await verCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture);
        if (version >= CurrentVersion)
        {
            return;
        }

        await using var tx = await BeginImmediateAsync(conn, cancellationToken).ConfigureAwait(false);
        await using var ddl = conn.CreateCommand();
        ddl.Transaction = tx;
        ddl.CommandText =
            """
            CREATE TABLE IF NOT EXISTS quota_reservations (
                id TEXT NOT NULL PRIMARY KEY,
                run_id TEXT NOT NULL,
                utc_day TEXT NOT NULL,
                worst_micro_usd INTEGER NOT NULL,
                actual_micro_usd INTEGER NOT NULL DEFAULT 0,
                state INTEGER NOT NULL,
                expires_at INTEGER NOT NULL,
                created_at INTEGER NOT NULL,
                updated_at INTEGER NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_quota_reservations_day_state ON quota_reservations (utc_day, state);

            CREATE TABLE IF NOT EXISTS proxy_calls (
                request_id TEXT NOT NULL PRIMARY KEY,
                launch_id TEXT NOT NULL,
                provider TEXT NOT NULL,
                model TEXT NOT NULL,
                input_tokens INTEGER NOT NULL DEFAULT 0,
                output_tokens INTEGER NOT NULL DEFAULT 0,
                cache_read_tokens INTEGER NOT NULL DEFAULT 0,
                cache_write_tokens INTEGER NOT NULL DEFAULT 0,
                cost_micro_usd INTEGER NOT NULL DEFAULT 0,
                reservation_id TEXT REFERENCES quota_reservations(id),
                error_summary TEXT,
                created_at INTEGER NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_proxy_calls_created_at ON proxy_calls (created_at);

            CREATE TABLE IF NOT EXISTS quota_grants (
                id TEXT NOT NULL PRIMARY KEY,
                launch_id TEXT NOT NULL,
                reservation_id TEXT REFERENCES quota_reservations(id),
                max_micro_usd INTEGER NOT NULL,
                consumed_at INTEGER,
                created_at INTEGER NOT NULL
            );
            PRAGMA user_version = 1;
            """;
        await ddl.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> ReconcileHeldToAbortingAsync(SqliteConnection conn, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var tx = await BeginImmediateAsync(conn, cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "UPDATE quota_reservations SET state = @aborting, updated_at = @now WHERE state = @held;";
        cmd.Parameters.AddWithValue("@held", (int)QuotaReservationState.Held);
        cmd.Parameters.AddWithValue("@aborting", (int)QuotaReservationState.Aborting);
        cmd.Parameters.AddWithValue("@now", now.ToUnixTimeMilliseconds());
        var count = await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        return count;
    }

    private static async Task<(long Spent, long Held)> GetDayTotalsAsync(
        SqliteConnection conn,
        SqliteTransaction tx,
        string utcDay,
        CancellationToken cancellationToken)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText =
            "SELECT " +
            "COALESCE(SUM(CASE WHEN state IN (2, 3) THEN actual_micro_usd ELSE 0 END), 0), " +
            "COALESCE(SUM(CASE WHEN state IN (0, 1) THEN worst_micro_usd ELSE 0 END), 0) " +
            "FROM quota_reservations WHERE utc_day = @day;";
        cmd.Parameters.AddWithValue("@day", utcDay);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return (0L, 0L);
        }

        return (reader.GetInt64(0), reader.GetInt64(1));
    }

    private static async Task<SqliteTransaction> BeginImmediateAsync(SqliteConnection conn, CancellationToken cancellationToken)
    {
        var tx = (SqliteTransaction)await conn.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken).ConfigureAwait(false);
        return tx;
    }

    private static void ApplyOwnerOnlyPermissions(string dbPath)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var mode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            var target = dbPath + suffix;
            if (File.Exists(target))
            {
                File.SetUnixFileMode(target, mode);
            }
        }
    }
}
