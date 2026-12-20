using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Features.DisconnectRemoteHost;
using Aw.Sindri.Testing.Tunnel;
using Aw.Sindri.Tests.Server;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.DisconnectRemoteHost;

/// <summary>'sindri remote disconnect': ask the keeper to end, wait for its lock, stop an orphaned ssh by its mark, and forget only when told to (tunnel design 6).</summary>
public sealed class DisconnectRemoteHostTests
{
    private static readonly SshHost _box = SshHost.Parse("box").Value;
    private static readonly ProcessMark _keeper = new(200, KnownMark.Started);
    private static readonly ProcessMark _ssh = new(300, KnownMark.Started);

    private readonly InMemoryRemoteHostStore _store = new();
    private readonly FakeTunnelProcesses _processes = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task An_unknown_host_is_refused_with_host_unknown()
    {
        var done = await Service().Handle(new DisconnectRemoteHostRequest("nope", Forget: false), Token);

        Assert.Equal(SindriErrors.HostUnknown.Code, done.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_host_name_ssh_could_read_as_an_option_is_refused_before_anything_is_looked_up()
    {
        var done = await Service().Handle(new DisconnectRemoteHostRequest("-oProxyCommand=x", Forget: false), Token);

        Assert.Equal(SindriErrors.InvalidInput.Code, done.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_live_keeper_is_asked_to_stop_and_the_entry_ends_disconnected_once_its_lock_is_free()
    {
        _ = _store.Save(Connected() with { Code = "SND-REMOTE-013", Reason = "old" });
        _ = _store.Publish(_box, new ControlEndpoint(new Uri("http://127.0.0.1:50001"), 900, 3));
        _ = _store.SaveToken(_box, new DeviceToken("tok"));
        _processes.Running.Add(_keeper);
        var hold = _store.Hold(_box).Value;
        _processes.OnStop = _ => hold?.Dispose();

        var done = (await Service().Handle(new DisconnectRemoteHostRequest("box", Forget: false), Token)).Value;

        Assert.Equal(new DisconnectRemoteHostResponse("box", Stopped: true, Forgotten: false), done);
        Assert.Equal(_keeper, Assert.Single(_processes.Stopped));
        var entry = _store.Find(_box).Value!;
        Assert.Equal(TunnelPhase.Disconnected, entry.Phase);
        Assert.Null(entry.Keeper);
        Assert.Null(entry.Ssh);
        Assert.Null(entry.Code);
        Assert.Null(entry.Reason);
        Assert.Equal(KnownInstants.Epoch, entry.ChangedAt);
        Assert.Null(_store.Published("box"));
        Assert.NotNull(_store.Token(_box).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_keeper_that_never_lets_go_of_the_lock_ends_in_host_busy_and_leaves_the_entry_alone()
    {
        var before = Connected();
        _ = _store.Save(before);
        _processes.Running.Add(_keeper);
        using var hold = _store.Hold(_box).Value;
        var stepped = new SteppedClock(_clock);

        var run = Task.Run(async () => await Service(stepped).Handle(new DisconnectRemoteHostRequest("box", Forget: false), Token), Token);
        for (var steps = 0; !run.IsCompleted; steps++)
        {
            Assert.True(steps < 100, "the wait didn't end in 100 steps");
            await stepped.Armed(() => run.IsCompleted);
            if (!run.IsCompleted)
            {
                await stepped.Step(TimeSpan.FromSeconds(1));
            }
        }

        var done = await run;
        Assert.Equal(SindriErrors.HostBusy.Code, done.Error.Code);
        Assert.Equal(before, _store.Find(_box).Value);
        _ = Assert.Single(_store.Saves);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_orphan_ssh_with_no_keeper_and_a_free_lock_is_stopped_by_its_mark()
    {
        _ = _store.Save(Connected() with { Keeper = null, Ssh = _ssh });
        _processes.Running.Add(_ssh);

        var done = (await Service().Handle(new DisconnectRemoteHostRequest("box", Forget: false), Token)).Value;

        Assert.True(done.Stopped);
        Assert.Equal(_ssh, Assert.Single(_processes.Stopped));
        Assert.Null(_store.Find(_box).Value!.Ssh);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_pid_that_now_carries_another_start_time_is_not_stopped()
    {
        _ = _store.Save(Connected() with { Keeper = null, Ssh = _ssh });
        _processes.Running.Add(_ssh with { StartedAt = KnownMark.Started.AddHours(5) });

        var done = (await Service().Handle(new DisconnectRemoteHostRequest("box", Forget: false), Token)).Value;

        Assert.False(done.Stopped);
        Assert.Empty(_processes.Stopped);
        Assert.Null(_store.Find(_box).Value!.Ssh);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Forget_removes_the_entry_the_token_and_the_published_record()
    {
        _ = _store.Save(Connected() with { Keeper = null, Ssh = null });
        _ = _store.SaveToken(_box, new DeviceToken("tok"));
        _ = _store.Publish(_box, new ControlEndpoint(new Uri("http://127.0.0.1:50001"), 900, 3));

        var done = (await Service().Handle(new DisconnectRemoteHostRequest("box", Forget: true), Token)).Value;

        Assert.True(done.Forgotten);
        Assert.False(done.Stopped);
        Assert.Null(_store.Find(_box).Value);
        Assert.Null(_store.Token(_box).Value);
        Assert.Null(_store.Published("box"));
    }

    private static RemoteHostEntry Connected() => new("box", TunnelPhase.Connected, default) { Keeper = _keeper, Ssh = null, LocalPort = 50001 };

    private DisconnectRemoteHostService Service(TimeProvider? clock = null) => new(_store, _processes, clock ?? _clock);
}
