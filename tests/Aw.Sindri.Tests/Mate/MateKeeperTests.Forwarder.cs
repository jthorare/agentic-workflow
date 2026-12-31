using Aw.Sindri.Core;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Features.Mate;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Testing.Mate;

namespace Aw.Sindri.Tests.Mate;

public sealed partial class MateKeeperTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData(4243, false)]
    [InlineData(4243, true)]
    [InlineData(4242, true)]
    public async Task A_surviving_rex_mate_is_stale_until_recovery_replaces_it_even_when_the_port_is_reused(int port, bool newLaunch)
    {
        var rex = new FakeMateRexHost();
        var home = new FakeSindriHome(_home);
        var starter = new MateStarter(new MateFolder(home), _launch, new FixedAgentCatalog(_claude), new FakeEnvironment(), _host, rex);
        var seat = new MateSeat(_host, _host, rex);
        _records.Record = Ran();
        var before = MateServices.Restart(seat, new FakeMateForwarder(4242, _launch), starter, _records);
        var started = await before.Handle(new RestartMateRequest(), Token);
        Assert.Equal("running", started.Value.State);

        // A listener and even a launch in the new serve process don't belong to the surviving Rex block.
        if (newLaunch)
        {
            _ = _launch.Mint();
        }

        var previous = _launch.Current?.Launch;
        var forwarder = new FakeMateForwarder(port, _launch);
        var read = new GetMateService(seat, forwarder, new FixedCallerContextAccessor(A.Caller().Human().Build()), _records);
        var stale = await read.Handle(new GetMateRequest(), Token);
        Assert.Equal("stale", stale.Value.State);
        Assert.Equal(started.Value.RexBlock, stale.Value.RexBlock);
        Assert.NotNull(stale.Value.Attach);
        Assert.Equal(previous, _launch.Current?.Launch);

        var keeper = Keeper(port, rex);
        var back = await keeper.Recover(Token);
        Assert.Equal("running", back.Value?.State);
        Assert.Equal(port, back.Value?.ForwarderPort);
        Assert.NotEqual(previous, _launch.Current?.Launch);
        Assert.Equal(Ran().Conversation, _records.Record?.Conversation);
        Assert.Equal("running", (await read.Handle(new GetMateRequest(), Token)).Value.State);
        Assert.Null((await keeper.Recover(Token)).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_previous_rex_block_found_after_startup_is_replaced_on_the_next_look()
    {
        var rex = new FakeMateRexHost();
        var keeper = Keeper(rex: rex);
        _records.Record = Ran();
        var started = await keeper.Recover(Token);
        Assert.Equal("running", started.Value?.State);
        var expected = rex.Current;
        var previous = _launch.Current?.Launch;

        rex.Current = new MateRexBlock("session:old", "block:old");
        var seat = new MateSeat(_host, _host, rex);
        var forwarder = new FakeMateForwarder(4242, _launch);
        var read = new GetMateService(seat, forwarder, new FixedCallerContextAccessor(A.Caller().Human().Build()), _records);
        Assert.Equal("stale", (await read.Handle(new GetMateRequest(), Token)).Value.State);

        Assert.False((await keeper.Observe(Token)).IsError);
        Assert.NotEqual(previous, _launch.Current?.Launch);
        Assert.Equal(expected, rex.Current);
        Assert.Equal("running", (await read.Handle(new GetMateRequest(), Token)).Value.State);
        var recovered = _launch.Current?.Launch;
        Assert.False((await keeper.Observe(Token)).IsError);
        Assert.Equal(recovered, _launch.Current?.Launch);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_failed_record_write_retries_the_write_without_restarting_the_new_rex_mate()
    {
        var rex = new FakeMateRexHost();
        var keeper = Keeper(rex: rex);
        _records.Record = Ran();
        _records.SaveFails = SindriErrors.MateStartFailed.With("disk full");

        Assert.Equal(_records.SaveFails, (await keeper.Recover(Token)).Error);
        var started = _launch.Current?.Launch;
        _ = Assert.NotNull(started);
        Assert.Equal(_records.SaveFails, (await keeper.Observe(Token)).Error);
        Assert.Equal(started, _launch.Current?.Launch);

        _records.SaveFails = null;
        Assert.False((await Keeper(rex: rex).Observe(Token)).IsError);
        Assert.Equal(started, _launch.Current?.Launch);
        Assert.Equal(started, _records.Record?.Launch);
    }
}
