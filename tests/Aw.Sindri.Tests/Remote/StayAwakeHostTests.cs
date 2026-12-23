using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Host.Remote;
using Aw.Sindri.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.Remote;

/// <summary>When Sindri keeps the computer awake: the remote port open, on power, and not turned off in the profile.</summary>
[Lane(TestLane.Unit)]
public sealed class StayAwakeHostTests : IDisposable
{
    private readonly FakeRemoteListener _listener = new();
    private readonly Guard _guard = new();
    private readonly Profiles _profiles = new();
    private readonly SleepHoldState _state = new();
    private readonly SleepPlanner _planner;
    private readonly ServiceProvider _services;
    private readonly StayAwakeHost _host;

    public StayAwakeHostTests()
    {
        _services = new ServiceCollection().AddSingleton<IApprovedProfile>(_profiles).BuildServiceProvider();
        _planner = new SleepPlanner(_services.GetRequiredService<IServiceScopeFactory>(), _guard, _state);
        _host = new StayAwakeHost(_planner, _listener, _guard, _state, TimeProvider.System, NullLogger<StayAwakeHost>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _host.Dispose();
        _services.Dispose();
    }

    [Fact]
    public async Task It_holds_once_while_the_port_is_open_on_power_and_lets_go_when_it_closes()
    {
        await _host.Look(Ct);
        Assert.Empty(_guard.Holds);   // the port is closed

        _ = await _listener.Open(Ct);
        await _host.Look(Ct);
        await _host.Look(Ct);
        Assert.True(Assert.Single(_guard.Holds).Held);

        _ = await _listener.Close(Ct);
        await _host.Look(Ct);
        Assert.False(Assert.Single(_guard.Holds).Held);
    }

    [Fact]
    public async Task The_planner_says_holding_only_while_the_hold_stands()
    {
        _ = await _listener.Open(Ct);
        Assert.False(_planner.Holding);

        await _host.Look(Ct);
        Assert.True(_planner.Holding);

        _guard.Holds[^1].Dispose();   // the tool ended: the system refused it
        Assert.False(_planner.Holding);
    }

    [Fact]
    public async Task A_look_that_fails_holds_nothing_and_the_next_one_holds_again()
    {
        _ = await _listener.Open(Ct);
        await _host.Tick(Ct);
        _guard.Fails = true;

        await _host.Tick(Ct);

        Assert.False(_planner.Holding);
        _guard.Fails = false;
        await _host.Tick(Ct);
        Assert.True(_planner.Holding);
    }

    [Fact]
    public async Task It_lets_go_on_battery()
    {
        _ = await _listener.Open(Ct);
        await _host.Look(Ct);
        _guard.Power = false;

        await _host.Look(Ct);

        Assert.False(Assert.Single(_guard.Holds).Held);
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task The_profile_can_turn_it_off(bool? stayAwake, int holds)
    {
        _profiles.Live = new LoadedProfile(new SindriProfile(1, "owner") { Remote = stayAwake is null ? null : new RemoteSettings(stayAwake) }, ProfileHash.From(new string('a', 64)), "/home/profile.yaml");
        _ = await _listener.Open(Ct);

        await _host.Look(Ct);

        Assert.Equal(holds, _guard.Holds.Count);
    }

    [Fact]
    public async Task A_tool_that_ended_by_itself_is_started_again()
    {
        _ = await _listener.Open(Ct);
        await _host.Look(Ct);
        _guard.Holds[0].Dispose();

        await _host.Look(Ct);

        Assert.Equal([false, true], _guard.Holds.Select(static h => h.Held));
    }

    [Fact]
    public async Task Stopping_serve_lets_the_computer_sleep()
    {
        _ = await _listener.Open(Ct);
        await _host.Look(Ct);

        _host.Dispose();

        Assert.False(Assert.Single(_guard.Holds).Held);
    }

    private sealed class Guard : ISleepGuard
    {
        public bool Power { get; set; } = true;

        public bool Fails { get; set; }

        public bool CanHold => true;

        public List<SleepHold> Holds { get; } = [];

        public ValueTask<bool> OnPower(CancellationToken cancellationToken) => Fails ? throw new IOException("the power supply is gone") : ValueTask.FromResult(Power);

        public ISleepHold Hold()
        {
            Holds.Add(new SleepHold());
            return Holds[^1];
        }
    }

    private sealed class SleepHold : ISleepHold
    {
        public bool Held { get; private set; } = true;

        public void Dispose() => Held = false;
    }

    private sealed class Profiles : IApprovedProfile
    {
        public LoadedProfile? Live { get; set; }

        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) => ValueTask.FromResult<Result<LoadedProfile?>>(Live);
    }
}
