using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Toolkits;
using Aw.Sindri.Host.Server;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Evolve;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Remote;
using Aw.Sindri.Infrastructure.Toolkits;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Proposals;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Tests.Server;

/// <summary>Issue 7057 on a real ledger file: another connection holds the write lock for longer than the grant lasts, then lets go.</summary>
[Lane(TestLane.Integration)]
public sealed class LeasePauseLedgerTests : IDisposable
{
    private const int Deadline = 45_000;
    private readonly TempHome _home = new();
    private readonly SliceHarness _h = new();
    private readonly FakeShutdown _shutdown = new();
    private readonly FakeExitCode _exit = new();
    private readonly LedgerDatabase _database;
    private readonly SqliteLease _lease;
    private readonly SqliteLedger _ledger;

    public LeasePauseLedgerTests()
    {
        _database = new LedgerDatabase(new SindriSettings(_home.Path, Path.Combine(_home.Path, "profile.yaml")), _h.Clock, _h.Held);
        _lease = new SqliteLease(_database, _h.Probe, _h.Clock);
        _ledger = new SqliteLedger(_database, new LedgerSignal(_h.Clock));
    }

    public void Dispose()
    {
        _database.Dispose();
        _shutdown.Dispose();
        _home.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact(Timeout = Deadline)]
    public async Task A_ledger_locked_for_longer_than_the_grant_works_again_and_holds_nothing_new_of_the_old_epoch()
    {
        var ct = TestContext.Current.CancellationToken;   // the test's own deadline trips it
        var old = (await _lease.Acquire(_h.Probe.Self(), ct)).Value;
        _h.Held.Hold(old);
        Assert.True((await _ledger.Append(Entry("before"), old, Token)).IsSuccess);
        var clock = new SteppedClock(_h.Clock);
        using var renewer = new LeaseRenewer(
            _lease, _h.Held, _shutdown, _exit, new EndpointRecord(new InMemoryEndpointFile()), clock, new ListLogger<LeaseRenewer>());

        Task<Result<LedgerAppend>> waiting;
        await using (var busy = await Lock())
        {
            await renewer.StartAsync(Token);
            await clock.Armed(static () => false);   // the host starts the loop on another thread: move the clock only once it waits
            _h.Clock.Advance(LeaseTiming.Ttl + TimeSpan.FromSeconds(1));   // the renewal comes late and meets the lock
            await Until(() => _h.Held.IsPaused || _shutdown.Requested);
            Assert.False(_shutdown.Requested);
            waiting = Waiting(old);
        }

        var late = await waiting;
        var toolkit = await new SqliteToolkitStore(_database).Save(new Toolkit("notes", "/tk/notes", ToolkitState.Built, "h", KnownInstants.Epoch, Manifest: null, "human"), Token);
        await Until(() => { _h.Clock.Advance(LeaseTiming.ReclaimEvery); return _h.Held.Current is not null; });

        Assert.Equal(SindriErrors.LeasePaused.Code, late.Error.Code);
        Assert.Equal(SindriErrors.LeasePaused.Code, toolkit.Error.Code);   // why: this store never looked at the lease
        Assert.Equal(old.Epoch + 1, _h.Held.Current!.Epoch);   // why: Until waited for it
        Assert.Equal(SindriErrors.LeaseStale.Code, (await _ledger.Append(Entry("stale"), old, Token)).Error.Code);
        Assert.True((await _ledger.Append(Entry("after"), _h.Held.Current, Token)).IsSuccess);
        Assert.Equal([("before", old.Epoch), ("after", old.Epoch + 1)], (await _ledger.ReadAfter(0, 10, Token)).Value.Select(static e => (e.IdempotencyKey, e.Epoch)));
        Assert.Equal(0, _exit.Code);
        await renewer.StopAsync(Token);
    }

    [Fact(Timeout = Deadline)]
    public async Task A_write_that_waited_for_the_lock_while_the_grant_ran_out_is_refused()
    {
        var ct = TestContext.Current.CancellationToken;   // the test's own deadline trips it
        var old = (await _lease.Acquire(_h.Probe.Self(), ct)).Value;
        _h.Held.Hold(old);
        Task<Result<LedgerAppend>> waiting;
        await using (var busy = await Lock())
        {
            waiting = Waiting(old);
            await Task.Delay(TimeSpan.FromMilliseconds(300), TimeProvider.System, ct);   // the write waits for SQLite's lock by now
            Assert.False(waiting.IsCompleted);
            Assert.True(_h.Held.PauseWrites(old, _h.Clock.GetUtcNow()));
        }

        Assert.Equal(SindriErrors.LeasePaused.Code, (await waiting).Error.Code);
        Assert.Empty((await _ledger.ReadAfter(0, 10, Token)).Value);
    }

    [Fact]
    public async Task No_store_of_the_ledger_file_writes_in_a_pause()
    {
        var old = (await _lease.Acquire(_h.Probe.Self(), Token)).Value;
        _h.Held.Hold(old);
        Assert.True(_h.Held.PauseWrites(old, _h.Clock.GetUtcNow()));
        var proposals = new SqliteProposalStore(_database, _h.Ids, _h.Clock);
        var devices = new SqlitePairedDeviceStore(_database, _h.Ids, _h.Clock);
        var ran = false;

        var proposal = await proposals.Save(ProposalSeeds.Saving("Run the tests first"), Token);
        var device = await devices.SetEnabled(enabled: false, "human:cli", Token);
        var run = await RecipeSessions.Write(_database, (_, _) =>
        {
            ran = true;
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }, Token);

        Assert.Multiple(
            () => Assert.Equal(SindriErrors.LeasePaused.Code, proposal.Error.Code),
            () => Assert.Equal(SindriErrors.LeasePaused.Code, device.Error.Code),
            () => Assert.Equal(SindriErrors.LeasePaused.Code, run.Error.Code),
            () => Assert.False(ran));
    }

    private Task<Result<LedgerAppend>> Waiting(LeaseGrant grant) => Task.Run(async () => await _ledger.Append(Entry("waited"), grant, Token), Token);

    private LedgerEntry Entry(string key) => _h.Events.Entry(EventTypes.ProcessStopped, new ProcessStopped(1, 1, StopReason.Signal), key);

    /// <summary>Another connection's write transaction on the ledger; disposing it lets go.</summary>
    private async Task<SqliteConnection> Lock()
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(_home.Path, "ledger.db"), Pooling = false }.ToString());
        await connection.OpenAsync(Token);
        await using var begin = connection.CreateCommand();
        begin.CommandText = "BEGIN IMMEDIATE";
        _ = await begin.ExecuteNonQueryAsync(Token);
        return connection;
    }

    private static async Task Until(Func<bool> holds)
    {
        while (!holds())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, Token);   // the test's own deadline ends a wait that never comes true
        }
    }
}
