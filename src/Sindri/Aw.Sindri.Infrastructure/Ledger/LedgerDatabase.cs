using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Infrastructure.Ledger;

/// <summary>
/// The ledger file: its connections, its migrations (events, lease, outbox_commands, recipes, workflow_claims) and its permissions. Writers call
/// <see cref="BeginWrite"/>, which migrates once per process and refuses while the lease is paused; readers never migrate or create the file.
/// </summary>
internal sealed class LedgerDatabase : IDisposable
{
    private readonly SindriSettings _settings;
    private readonly MigrationRunner _runner;
    private readonly SemaphoreSlim _migrate = new(1, 1);
    private readonly HeldLease? _held;
    private bool _migrated;

    public LedgerDatabase(SindriSettings settings, TimeProvider clock, HeldLease? held = null)
    {
        _settings = settings;
        _held = held;
        Clock = clock;
        var connections = new SqliteConnectionFactory(new SqliteOptions(settings.LedgerPath));
        Sessions = new SqliteUnitOfWorkFactory(connections);
        _runner = new MigrationRunner(connections, clock);
    }

    /// <inheritdoc/>
    public void Dispose() => _migrate.Dispose();

    /// <summary>The time a row is stamped with.</summary>
    public TimeProvider Clock { get; }

    /// <summary>Opens write and read sessions on the file.</summary>
    public SqliteUnitOfWorkFactory Sessions { get; }

    /// <summary>Every migration this build ships, in order.</summary>
    public static IReadOnlyList<Migration> Migrations { get; } = LoadMigrations();

    /// <summary>Migrates the file once per process (creating it, 0600 in a 0700 home), then returns the session factory.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The factory, or SND-LEDGER-001/002 when the file can't be brought up to date.</returns>
    public async ValueTask<Result<SqliteUnitOfWorkFactory>> Writable(CancellationToken cancellationToken)
    {
        if (_migrated)
        {
            return Sessions;
        }

        await _migrate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_migrated)
            {
                OwnerOnly.EnsureDirectory(_settings.Home);
                var report = await _runner.Migrate(Migrations, cancellationToken).ConfigureAwait(false);
                if (report.IsError)
                {
                    return Translate(report.Error);
                }

                OwnerOnly.RestrictFiles(_settings.LedgerPath, $"{_settings.LedgerPath}-wal", $"{_settings.LedgerPath}-shm");
                _migrated = true;
            }

            return Sessions;
        }
        finally
        {
            _ = _migrate.Release();
        }
    }

    /// <summary>
    /// Begins a write transaction for anything but the lease itself. While the lease is paused it refuses (issue 7057), and it asks once more after
    /// SQLite gave the write lock: a write that waited for the lock while the grant ran out must not go in under the old epoch.
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The transaction, SND-LEASE-004 while the lease is paused, or SND-LEDGER-001/002.</returns>
    public async ValueTask<Result<SqliteUnitOfWork>> BeginWrite(CancellationToken cancellationToken)
    {
        if (_held is { IsPaused: true })
        {
            return Paused;
        }

        var begun = await BeginLeaseWrite(cancellationToken).ConfigureAwait(false);
        if (begun.IsSuccess && _held is { IsPaused: true })
        {
            await begun.Value.DisposeAsync().ConfigureAwait(false);   // nothing was written: the transaction rolls back
            return Paused;
        }

        return begun;
    }

    private static Error Paused => SindriErrors.LeasePaused.With("This computer is very busy, so Sindri saves nothing right now. It goes on by itself (fix: wait a moment and try again)");

    /// <summary>Begins a write transaction for the lease row, which is also taken again while the other writes are paused.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The transaction, or SND-LEDGER-001/002.</returns>
    public async ValueTask<Result<SqliteUnitOfWork>> BeginLeaseWrite(CancellationToken cancellationToken)
    {
        var writable = await Writable(cancellationToken).ConfigureAwait(false);
        if (writable.IsError)
        {
            return writable.Error;
        }

        var begun = await writable.Value.BeginSession(cancellationToken).ConfigureAwait(false);
        return begun.IsError ? Translate(begun.Error) : begun;
    }

    /// <summary>The applied migration count against this build's, read-only (a missing file has none applied).</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The status.</returns>
    public async ValueTask<Result<SchemaStatus>> Schema(CancellationToken cancellationToken)
    {
        if (!File.Exists(_settings.LedgerPath))
        {
            return new SchemaStatus(0, Migrations.Count);
        }

        var read = await Sessions.BeginRead(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return Translate(read.Error);
        }

        await using (read.Value.ConfigureAwait(false))
        {
            var applied = await SqliteQueries.One(read.Value, new SqlStatement(LedgerSql.CountApplied), (IRowMapper<int>)CountMapper.Instance, cancellationToken)
                .ConfigureAwait(false);
            return applied.IsError ? Translate(applied.Error) : new SchemaStatus(applied.Value, Migrations.Count);
        }
    }

    /// <summary>Maps a store failure to Sindri's catalogue: schema skew is SND-LEDGER-001, anything else SND-LEDGER-002.</summary>
    /// <param name="error">The Kernel.Data error.</param>
    /// <returns>The Sindri error, keeping the original code in the message.</returns>
    public static Error Translate(Error error) => error.Code switch
    {
        "AW-DATA-005" or "AW-DATA-006" or "AW-DATA-007" or "AW-DATA-009" => SindriErrors.LedgerSchema.With($"{error.Code}: {error.Message}"),
        _ => SindriErrors.LedgerUnavailable.With($"{error.Code}: {error.Message}"),
    };

    /// <summary>
    /// The outbox table's version (engine spec §7.2, S1-D9): pinned after S1's two files, so a new file never renumbers
    /// it and Sindri's own files are 4 and up. A file numbered 3 collides with it and the runner refuses the set.
    /// </summary>
    internal const int OutboxVersion = 3;

    /// <summary>The first migration with the recipe registry (engine spec §4.1); reads of an older file find no recipes.</summary>
    internal const int RecipesVersion = 4;

    /// <summary>The first migration with 'workflow_claims' (engine spec §5.9; engine P6 unit (d)); reads of an older file find no claim.</summary>
    internal const int ClaimsVersion = 6;

    /// <summary>The first migration with 'pr_comment_marks' (PR babysitter spec §5.4, W26); reads of an older file find no mark.</summary>
    internal const int PrCommentMarksVersion = 7;

    /// <summary>The first migration with 'workflow' and 'workflow_revision' (issue 2258, PR 5); reads of an older file find no workflow.</summary>
    internal const int WorkflowsVersion = 8;

    /// <summary>The first migration with 'workflow_run' and 'workflow_node_run' (issue 2258, PR 6); reads of an older file find no run. The number is renumbered at the final main merge.</summary>
    internal const int WorkflowRunsVersion = 9;

    /// <summary>The first migration with 'connection' (connections PR 10a); reads of an older file find no connection.</summary>
    internal const int ConnectionsVersion = 10;
    /// <summary>The migration that dropped the recipe-era tables (issue 2258, PR 3).</summary>
    internal const int RetireRecipesVersion = 12;

    /// <summary>The first migration with 'memory' and 'memory_fact' (agent-first PR 13); reads of an older file find no memory.</summary>
    internal const int MemoryVersion = 11;

    /// <summary>The first migration with 'poll_cursor' (connections PR 11); reads of an older file find no cursor.</summary>
    internal const int PollCursorsVersion = 13;

    /// <summary>The first migration with 'workflow_seen' (agent-first PR 9); reads of an older file find nothing seen. The number is renumbered at the final main merge.</summary>
    internal const int WorkflowSeenVersion = 14;

    /// <summary>The first migration with 'resource' (agent-first PR 14); reads of an older file find no rows.</summary>
    internal const int ResourcesVersion = 15;

    /// <summary>The first migration with 'memory_fact.written_by' (#2460); reads of an older file find no writer.</summary>
    internal const int MemoryFactWrittenByVersion = 16;

    /// <summary>The first migration with 'memory_fact.refreshed_by' (#2505); reads of an older file find no refresher.</summary>
    internal const int MemoryFactRefreshedByVersion = 17;

    /// <summary>The first migration with 'toolkit' and 'toolkit_call' (agent-first PR 16); reads of an older file find no toolkit.</summary>
    internal const int ToolkitsVersion = 18;

    /// <summary>The first migration with the 'events_item_seq' index (#2773); an older file still answers an item-filtered scan, by walking the rowid range.</summary>
    internal const int EventsItemSeqVersion = 19;

    /// <summary>The first migration with 'workflow_node_run.raw' (#3196); the column is read by every node-run query, so it is always on a file Sindri opens.</summary>
    internal const int NodeRunRawVersion = 20;

    /// <summary>The first migration with 'workflow_run.mode' and 'test_options' and the 'workflow_pin' table (Workflows page spec §3.1, §3.2); the run store reads and writes the columns, so they are always on a file Sindri opens.</summary>
    internal const int TestRunsVersion = 21;

    /// <summary>The first migration with 'workflow_run.seen_at' (Home spec §3.2, E1); the run store reads the column in every run query.</summary>
    internal const int RunSeenVersion = 22;

    /// <summary>The first migration with 'workflow_node_run.started_at' and 'ended_at' and 'workflow.was_activated' (#3683); every workflow and node-run query reads them, so they are always on a file Sindri opens.</summary>
    internal const int NodeTimesAndWasActivatedVersion = 23;

    /// <summary>The first migration with 'proposal', 'proposal_source' and 'proposal_public' (issue 3787, piece 3); reads of an older file find no proposal. The number is renumbered at the final main merge.</summary>
    internal const int ProposalsVersion = 24;

    /// <summary>The first migration with 'workflow_run.token_budget' (#4550); the frozen-budget store reads and writes it, and a file from before it answers "not recorded".</summary>
    internal const int RunTokenBudgetVersion = 25;

    /// <summary>The first migration with 'proposal.released_by' and 'released_at' (the owner's release of a held proposal); a file from before it reads them as null.</summary>
    internal const int ProposalReleaseVersion = 26;

    /// <summary>The first migration with the 'workflow_run_in_flight' partial index (boards REQ-9); an older file still answers cross-workflow in-flight reads via table scan.</summary>
    internal const int WorkflowRunInFlightVersion = 27;

    /// <summary>The first migration with the memory_fact provenance columns (scope, trust_level, provider, source_path, content_hash); a fact read of an older file answers empty until serve migrates it (the same rule as the earlier memory migrations).</summary>
    internal const int MemoryProvenanceVersion = 28;

    /// <summary>The first migration with 'command_gate_receipts' and 'scheduled_timers' (issue 5555); reads of an older file find none. 29 and 30 are the reply and card stage tables.</summary>
    internal const int ReceiptsAndTimersVersion = 31;

    /// <summary>The first migration with 'pair_codes', 'paired_devices' and 'remote_state' (boards PR 13); reads of an older file find remote access on and no device. The number is rechecked at the final main merge.</summary>
    internal const int PairedDevicesVersion = 33;

    /// <summary>The migration that added a paired device's Apple address.</summary>
    internal const int PushAddressVersion = 38;

    private static IReadOnlyList<Migration> LoadMigrations()
    {
        var own = EmbeddedMigrations.Load(typeof(LedgerDatabase).Assembly, "Aw.Sindri.Infrastructure.Ledger.Migrations.").Value;
        return [.. own.Where(static m => m.Version < OutboxVersion), SqliteOutboxSchema.CreateMigration(OutboxVersion), .. own.Where(static m => m.Version >= OutboxVersion)];
    }
}
