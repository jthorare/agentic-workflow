using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Telemetry;

/// <summary>
/// Manages telemetry.db (proxy_calls, quota_reservations, quota_grants, quota_asks)
/// and implements <see cref="IQuotaLedgerStore"/> with <see cref="SemaphoreSlim"/> async gating,
/// BEGIN IMMEDIATE settlement and UTC day-boundary reset.
/// </summary>
[SuppressMessage("Meziantou.Analyzer", "MA0182:Internal type is apparently never used", Justification = "Composition.RegisterProxy in Host constructs it.")]
internal sealed partial class TelemetryDatabase : IQuotaLedgerStore, IAsyncDisposable
{
    /// <summary>The file name under the Sindri home.</summary>
    public const string FileName = "telemetry.db";

    /// <summary>Current schema version for telemetry.db.</summary>
    public const int CurrentVersion = 3;

    /// <summary>Default reservation lease duration in seconds.</summary>
    public const int DefaultLeaseTtlSeconds = 90;

    /// <summary>Default retention window in days.</summary>
    public const int DefaultRetentionDays = 30;

    /// <summary>Maximum length of stored error summaries.</summary>
    public const int MaxErrorSummaryLength = 256;

    private const int BusyTimeoutSeconds = 5;

    private const string SchemaSql =
        "CREATE TABLE IF NOT EXISTS quota_reservations (" +
        "    id TEXT NOT NULL PRIMARY KEY," +
        "    run_id TEXT NOT NULL," +
        "    utc_day TEXT NOT NULL," +
        "    worst_micro_usd INTEGER NOT NULL," +
        "    actual_micro_usd INTEGER NOT NULL DEFAULT 0," +
        "    state INTEGER NOT NULL," +
        "    expires_at INTEGER NOT NULL," +
        "    created_at INTEGER NOT NULL," +
        "    updated_at INTEGER NOT NULL" +
        ");" +
        "CREATE INDEX IF NOT EXISTS idx_quota_reservations_day_state ON quota_reservations (utc_day, state);" +
        "CREATE TABLE IF NOT EXISTS proxy_calls (" +
        "    request_id TEXT NOT NULL PRIMARY KEY," +
        "    launch_id TEXT NOT NULL," +
        "    provider TEXT NOT NULL," +
        "    model TEXT NOT NULL," +
        "    input_tokens INTEGER NOT NULL DEFAULT 0," +
        "    output_tokens INTEGER NOT NULL DEFAULT 0," +
        "    cache_read_tokens INTEGER NOT NULL DEFAULT 0," +
        "    cache_write_tokens INTEGER NOT NULL DEFAULT 0," +
        "    cost_micro_usd INTEGER NOT NULL DEFAULT 0," +
        "    reservation_id TEXT REFERENCES quota_reservations(id)," +
        "    error_summary TEXT," +
        "    created_at INTEGER NOT NULL" +
        ");" +
        "CREATE INDEX IF NOT EXISTS idx_proxy_calls_created_at ON proxy_calls (created_at);" +
        "CREATE INDEX IF NOT EXISTS idx_proxy_calls_reservation ON proxy_calls (reservation_id);" +   // deleting a reservation looks for its calls
        "CREATE TABLE IF NOT EXISTS quota_grants (" +
        "    id TEXT NOT NULL PRIMARY KEY," +
        "    launch_id TEXT NOT NULL," +
        "    reservation_id TEXT REFERENCES quota_reservations(id)," +
        "    max_micro_usd INTEGER NOT NULL," +
        "    consumed_at INTEGER," +
        "    created_at INTEGER NOT NULL" +
        ");" +
        "CREATE TABLE IF NOT EXISTS quota_asks (" +
        "    launch_id TEXT NOT NULL PRIMARY KEY," +
        "    needed_micro_usd INTEGER NOT NULL," +
        "    asked_at INTEGER NOT NULL," +
        "    expires_at INTEGER NOT NULL," +
        "    state INTEGER NOT NULL," +
        "    max_micro_usd INTEGER" +
        ");" +
        "PRAGMA user_version = 3;";

    private readonly string _dbPath;
    private readonly long _dailyCapMicroUsd;
    private readonly TimeSpan _leaseTtl;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime? _prunedDay;

    /// <summary>Creates a new <see cref="TelemetryDatabase"/> backed by <paramref name="dbPath"/>.</summary>
    public TelemetryDatabase(string dbPath, decimal dailyCapUsd, TimeSpan? leaseTtl = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(dbPath);
        _dbPath = dbPath;
        _dailyCapMicroUsd = ProxyCallRecord.ToMicroUsd(dailyCapUsd);
        _leaseTtl = leaseTtl ?? TimeSpan.FromSeconds(DefaultLeaseTtlSeconds);
    }

    /// <summary>Initializes the database schema and runs startup crash reconciliation (Held to Aborting).</summary>
    public async Task<Result<Unit>> InitializeAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureParentDirectory(_dbPath);

            var conn = OpenConnection();
            await using (conn.ConfigureAwait(false))
            {
                await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
                await ConfigurePragmasAsync(conn, cancellationToken).ConfigureAwait(false);
                await MigrateAsync(conn, cancellationToken).ConfigureAwait(false);
                ApplyOwnerOnlyPermissions(_dbPath);
                _ = await ReconcileHeldToAbortingAsync(conn, now, cancellationToken).ConfigureAwait(false);
                return Unit.Value;
            }
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return SindriErrors.QuotaUnknown.With($"telemetry.db unavailable: {ex.Message}");
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <summary>Disposes the gate.</summary>
    public ValueTask DisposeAsync()
    {
        _gate.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>Converts micro-USD (1e-6 USD) to USD.</summary>
    public static decimal FromMicroUsd(long microUsd) => microUsd / 1_000_000m;

    private SqliteConnection OpenConnection() =>
        new(new SqliteConnectionStringBuilder
        {
            DataSource = _dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
            DefaultTimeout = BusyTimeoutSeconds,   // per connection, unlike the pragma: how long a statement waits for another process's lock
        }.ToString());

    private static async Task ConfigurePragmasAsync(SqliteConnection conn, CancellationToken cancellationToken)
    {
        var cmd = conn.CreateCommand();
        await using (cmd.ConfigureAwait(false))
        {
            cmd.CommandText = "PRAGMA journal_mode = WAL; PRAGMA busy_timeout = 5000; PRAGMA foreign_keys = ON;";
            _ = await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task MigrateAsync(SqliteConnection conn, CancellationToken cancellationToken)
    {
        var verCmd = conn.CreateCommand();
        await using (verCmd.ConfigureAwait(false))
        {
            verCmd.CommandText = "PRAGMA user_version;";
            var version = Convert.ToInt32(await verCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture);
            if (version >= CurrentVersion)
            {
                return;
            }
        }

        var tx = await BeginImmediateAsync(conn, cancellationToken).ConfigureAwait(false);
        await using (tx.ConfigureAwait(false))
        {
            var ddl = conn.CreateCommand();
            await using (ddl.ConfigureAwait(false))
            {
                ddl.Transaction = tx;
                ddl.CommandText = SchemaSql;
                _ = await ddl.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static void EnsureParentDirectory(string dbPath)
    {
        var dir = Path.GetDirectoryName(dbPath);
        if (string.IsNullOrEmpty(dir))
        {
            return;
        }

        var created = !Directory.Exists(dir);
        _ = Directory.CreateDirectory(dir);
        if (created && !OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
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
