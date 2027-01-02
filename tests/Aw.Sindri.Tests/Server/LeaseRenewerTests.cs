using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Host.Server;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Server;

/// <summary>The renewer on the fake clock: each step advances one renewal interval and waits for that renewal.</summary>
public sealed class LeaseRenewerTests : IDisposable
{
    private static readonly Error _busy = SindriErrors.LedgerUnavailable.With("database is locked");
    private readonly SliceHarness _h = new();
    private readonly FakeShutdown _shutdown = new();
    private readonly FakeExitCode _exit = new();
    private readonly ListLogger<LeaseRenewer> _log = new();
    private readonly InMemoryEndpointFile _endpoints = new();
    private readonly ScriptedLease _lease;
    private readonly SteppedClock _clock;
    private LeaseRenewer? _running;

    public LeaseRenewerTests()
    {
        _lease = new ScriptedLease(_h.Store);
        _clock = new SteppedClock(_h.Clock);
    }

    public void Dispose()
    {
        _running?.Dispose();
        _shutdown.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task A_renewal_extends_the_held_grant()
    {
        var grant = await _h.HoldLease();

        await Run(steps: 1);

        Assert.Equal(_h.Clock.GetUtcNow() + LeaseTiming.Ttl, _h.Held.Current!.ExpiresAt);   // why: a successful renewal holds the extended grant
        Assert.Equal(grant.Epoch, _h.Held.Current.Epoch);
        Assert.False(_shutdown.Requested);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_lost_lease_clears_the_grant_and_stops_the_process_with_exit_1()
    {
        var grant = await _h.HoldLease();
        _ = await _h.Store.Release(grant, Token);   // the row no longer names this holder: renewing is SND-LEASE-002

        await Run(steps: 1);

        Assert.True(_shutdown.Requested);
        Assert.Null(_h.Held.Current);
        Assert.Equal(1, _exit.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_busy_ledger_is_retried_until_the_grant_expires_and_then_pauses_the_writes()
    {
        var grant = await _h.HoldLease();
        _lease.RenewError = _busy;

        await Run(steps: 2);   // 20 s and 40 s: the 60 s grant still stands
        var heldWhileRetrying = _h.Held.Current;
        var pausedEarly = _h.Held.IsPaused;
        await Step();          // 60 s: expired

        Assert.Equal(grant, heldWhileRetrying);
        Assert.False(pausedEarly);
        Assert.True(_h.Held.IsPaused);
        Assert.Null(_h.Held.Current);
        Assert.False(_shutdown.Requested);   // why (issue 7057): nobody else took the lease, the only writer was slow
        Assert.Equal(0, _exit.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task After_a_pause_it_goes_on_under_a_new_epoch_and_the_old_one_writes_nothing()
    {
        var old = await _h.HoldLease();
        _ = await _endpoints.Write(new ControlEndpoint(new Uri("http://127.0.0.1:7499"), old.Holder.Pid, old.Epoch), Token);
        _lease.RenewError = _busy;
        await Run(steps: 3);
        await Step(LeaseTiming.ReclaimEvery);   // still busy
        var stillPaused = _h.Held.IsPaused;

        _lease.RenewError = null;
        await Step(LeaseTiming.ReclaimEvery);

        Assert.True(stillPaused);
        Assert.False(_h.Held.IsPaused);
        Assert.Equal(old.Epoch + 1, _h.Held.Current!.Epoch);   // why: the pause ended, so a grant is held
        Assert.Equal(old.Epoch + 1, (await _endpoints.Read(Token)).Value!.Epoch);   // why: the test wrote the record
        Assert.False(_shutdown.Requested);
        Assert.Equal(SindriErrors.LeaseStale.Code, (await _h.Store.Append(Entry("old"), old, Token)).Error.Code);
        Assert.True((await _h.Store.Append(Entry("new"), _h.Held.Current, Token)).IsSuccess);
        Assert.Equal([old.Epoch + 1], _h.Store.Events.Select(static e => e.Epoch));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false)]
    [InlineData(true)]   // it let go again before this process looked
    public async Task Another_host_that_took_the_lease_in_the_pause_stops_the_process(bool released)
    {
        var mine = (await _h.Store.Acquire(FakeProcessProbe.Remote(400), Token)).Value;   // another machine, as the other host sees it
        _h.Held.Hold(mine);
        _lease.RenewError = _busy;
        await Run(steps: 3);
        var theirs = (await _h.Store.Acquire(_h.Probe.Self(), Token)).Value;
        if (released)
        {
            _ = await _h.Store.Release(theirs, Token);
        }

        _lease.RenewError = null;
        await Step(LeaseTiming.ReclaimEvery);

        Assert.True(_shutdown.Requested);
        Assert.Equal(1, _exit.Code);
        Assert.Null(_h.Held.Current);
        Assert.True(_h.Held.IsPaused);   // why: nothing is written on the way out either
        var row = (await _h.Store.Read(Token)).Value;
        Assert.Equal((theirs.Holder, theirs.Epoch), (row!.Holder, row.Epoch));   // why: the other host's row is there, untouched
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stop_by_a_person_in_the_pause_stays_a_stop()
    {
        var grant = await _h.HoldLease();
        _lease.RenewError = _busy;
        await Run(steps: 3);

        _lease.RenewError = null;
        _shutdown.Request();
        await _running!.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Token);   // why: Run started the renewer, so both are set
        _h.Clock.Advance(LeaseTiming.ReclaimEvery * 2);

        Assert.Null(_h.Held.Current);
        Assert.Equal(0, _exit.Code);
        Assert.Equal(grant.Epoch, (await _h.Store.Read(Token)).Value!.Epoch);   // why: HoldLease wrote the row
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stop_while_the_lease_is_taken_back_does_not_open_the_writes()
    {
        var old = await _h.HoldLease();
        _ = await _endpoints.Write(new ControlEndpoint(new Uri("http://127.0.0.1:7499"), old.Holder.Pid, old.Epoch), Token);
        _lease.RenewError = _busy;
        await Run(steps: 3);

        _lease.RenewError = null;
        _lease.BeforeReclaim = _shutdown.Request;   // the ledger answers all the same
        await Step(LeaseTiming.ReclaimEvery);
        await _running!.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Token);   // why: Run started the renewer, so both are set

        Assert.Null(_h.Held.Current);
        Assert.True(_h.Held.IsPaused);
        Assert.Equal(old.Epoch, (await _endpoints.Read(Token)).Value!.Epoch);   // why: the test wrote the record
        Assert.Equal(0, _exit.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_ledger_this_build_does_not_know_still_stops_the_process()
    {
        _ = await _h.HoldLease();
        _lease.RenewError = SindriErrors.LedgerSchema.With("a newer build migrated it");

        await Run(steps: 3);

        Assert.True(_shutdown.Requested);
        Assert.Equal(1, _exit.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Nothing_is_renewed_once_a_stop_is_requested()
    {
        _ = await _h.HoldLease();
        using var renewer = Renewer();
        await renewer.StartAsync(Token);

        await _clock.Armed();
        _shutdown.Request();
        _h.Clock.Advance(LeaseTiming.RenewEvery * 2);
        await renewer.StopAsync(Token);

        Assert.Equal(0, _lease.Renewals);
        Assert.Equal(0, _exit.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stop_during_a_renewal_keeps_the_grant_cleared_and_exits_0()
    {
        _ = await _h.HoldLease();
        _lease.BeforeRenew = _ =>
        {
            _h.Held.Clear();          // the stop, while the renewal is in flight: it succeeds anyway
            _shutdown.Request();
            return Task.CompletedTask;
        };

        await Run(steps: 1);

        Assert.Null(_h.Held.Current);   // why: the renewed grant isn't held again after the stop cleared it
        Assert.Equal(0, _exit.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_renewal_right_after_a_stop_released_the_lease_exits_0_and_logs_no_loss()
    {
        _ = await _h.HoldLease();
        _lease.BeforeRenew = async grant =>
        {
            _h.Held.Clear();          // the stop cleared and released the grant first: renewing it now is SND-LEASE-002
            _ = await _h.Store.Release(grant, Token);
        };

        await Run(steps: 1);

        Assert.Equal(0, _exit.Code);
        Assert.DoesNotContain(_log.Lines, l => l.Contains(SindriErrors.LeaseLost.Code, StringComparison.Ordinal));
        Assert.Null(_h.Held.Current);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stop_that_cancels_a_renewal_in_flight_ends_the_renewer_cleanly()
    {
        _ = await _h.HoldLease();
        _lease.BeforeRenew = _ =>
        {
            _shutdown.Request();      // the stop, while the renewal waits on the ledger: the read observes its token
            throw new OperationCanceledException(_shutdown.Stopping);
        };

        await Run(steps: 1);
        var executed = _running!.ExecuteTask!;   // why: Run started the renewer, so both are set
        _ = await Task.WhenAny(executed);        // waits without rethrowing

        Assert.True(executed.IsCompletedSuccessfully, executed.Status.ToString());
        Assert.Equal(0, _exit.Code);
    }

    private LeaseRenewer Renewer() => new(_lease, _h.Held, _shutdown, _exit, new EndpointRecord(_endpoints), _clock, _log);

    private LedgerEntry Entry(string key) => _h.Events.Entry(EventTypes.ProcessStopped, new ProcessStopped(1, 1, StopReason.Signal), key);

    private async Task Run(int steps)
    {
        _running = Renewer();
        await _running.StartAsync(Token);
        for (var i = 0; i < steps; i++)
        {
            await Step();
        }
    }

    /// <summary>One renewal interval, then waits until the renewer finished that tick (armed the next, stopped, or returned).</summary>
    private Task Step() => Step(LeaseTiming.RenewEvery);

    private async Task Step(TimeSpan by)
    {
        await _clock.Step(by);
        await _clock.Armed(() => _shutdown.Requested || _running?.ExecuteTask?.IsCompleted == true);
    }
}
