using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Features.StopProcess;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Server;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.StopProcess;

/// <summary>Issue 7057: a stop does the same during a pause of the writes. The process holds no grant then, but it still owns what it started.</summary>
public sealed class StopInPauseTests
{
    private static readonly Error _busy = SindriErrors.LedgerUnavailable.With("database is locked");
    private readonly ViewsHarness _v = new();
    private readonly SliceHarness _h;
    private readonly FakeTemporalServer _temporal = new();
    private readonly InMemoryEndpointFile _record = new();
    private readonly Ended _launches = new();
    private readonly ScriptedLease _lease;

    public StopInPauseTests()
    {
        _h = _v.Slice;
        _lease = new ScriptedLease(_h.Store);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task StopProcess_in_a_pause_does_the_same_as_without_one()
    {
        var grant = await Paused();
        bool? runningAtRelease = null;
        _lease.BeforeRelease = () => runningAtRelease = _temporal.Running is not null;

        var stopped = await Stop();

        Assert.Equal((grant.Holder.Pid, grant.Epoch), (stopped.Value.Pid, stopped.Value.Epoch));
        Assert.Null(stopped.Value.Sequence);   // why: nothing can be saved in a pause, so the stop itself is not in the ledger
        Assert.Empty(_h.Store.Events);
        Assert.Null(_temporal.Running);
        Assert.False(runningAtRelease);
        Assert.True((await _h.Store.Read(Token)).Value!.Released);   // why: Paused took the lease, so the row exists
        Assert.Null((await _record.Read(Token)).Value);
        Assert.NotNull(_launches.Asked);
        Assert.True(_h.Shutdown.Requested);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task StopProcess_while_the_ledger_is_still_locked_ends_everything_and_answers_with_the_process()
    {
        var grant = await Paused();
        _lease.ReleaseError = _busy;

        var stopped = await Stop();

        Assert.Equal((grant.Holder.Pid, grant.Epoch), (stopped.Value.Pid, stopped.Value.Epoch));   // why: the lease ran out already, and the next start sees that this process is gone
        Assert.Null(_temporal.Running);
        Assert.Null((await _record.Read(Token)).Value);
        Assert.True(_h.Shutdown.Requested);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task StopProcess_releases_the_lease_that_the_renewer_took_back_at_the_same_moment()
    {
        var grant = await Paused();
        _ = (await _h.Store.Reclaim(grant, Token)).Value;   // in the ledger, but the stop comes before the writes open

        Assert.True((await Stop()).IsSuccess);

        Assert.True((await _h.Store.Read(Token)).Value!.Released);   // why: Paused took the lease, so the row exists
    }

    [Fact, Trait("Lane", "unit")]
    public async Task StopProcess_in_a_pause_leaves_the_lease_of_another_host_alone()
    {
        var mine = (await _h.Store.Acquire(FakeProcessProbe.Remote(400), Token)).Value;
        _h.Held.Hold(mine);
        _h.Clock.Advance(LeaseTiming.Ttl + TimeSpan.FromSeconds(1));
        Assert.True(_h.Held.PauseWrites(mine, _h.Clock.GetUtcNow()));
        var theirs = (await _h.Store.Acquire(_h.Probe.Self(), Token)).Value;

        var stopped = await Stop();

        Assert.Equal(mine.Holder.Pid, stopped.Value.Pid);
        var row = (await _h.Store.Read(Token)).Value;
        Assert.True(row is { Released: false } && row.Epoch == theirs.Epoch);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_second_stop_in_a_pause_finds_nothing_left_to_do()
    {
        _ = await Paused();
        _ = await Stop();

        Assert.Equal(new StopProcessResponse(0, 0, Sequence: null), (await Stop()).Value);
        Assert.Equal(1, _temporal.Stops);
    }

    /// <summary>A serve at work whose grant ran out.</summary>
    private async Task<LeaseGrant> Paused()
    {
        var grant = await _h.HoldLease();
        await _v.Start();
        _ = await _temporal.Ensure(Token);
        _ = await _record.Write(new ControlEndpoint(new Uri("http://127.0.0.1:7470"), grant.Holder.Pid, grant.Epoch), Token);
        _h.Clock.Advance(LeaseTiming.Ttl);
        Assert.True(_h.Held.PauseWrites(grant, _h.Clock.GetUtcNow()));
        return grant;
    }

    private async Task<Result<StopProcessResponse>> Stop()
    {
        var work = new ServeWork(new TemporalRuntime(_temporal, TimeProvider.System), new SessionsToEnd(_v.Views, _h.Profiles, new LaunchLiveness()), _launches);
        var records = new ServeRecords(_record, new HeldHumanToken(), new InMemoryHumanTokenStore());
        return await new StopProcessService(_h.Held, _lease, _h.Store, _h.Events, _h.Shutdown, records, work).Handle(new StopProcessRequest(StopReason.Stop, Agents: true), Token);
    }

    private sealed class Ended : ILaunchShutdown
    {
        public IReadOnlyCollection<LaunchId>? Asked { get; private set; }

        public ValueTask<int> StopAll(IReadOnlyCollection<LaunchId> launches, CancellationToken cancellationToken) => ValueTask.FromResult(launches.Count);

        public ValueTask<IReadOnlyList<(LaunchId Launch, bool Running)>> StopEvery(IReadOnlyCollection<LaunchId> known, CancellationToken cancellationToken)
        {
            Asked = known;
            return ValueTask.FromResult<IReadOnlyList<(LaunchId Launch, bool Running)>>([]);
        }
    }
}
