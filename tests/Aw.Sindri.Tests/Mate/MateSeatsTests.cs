using Aw.Kernel.Testing;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Tests.Mate;

/// <summary>Which observed session is the Mate (issue 5668).</summary>
[Lane(TestLane.Unit)]
public sealed class MateSeatsTests
{
    private static readonly MateRexBlock _block = new("sess-1", "blk_1");
    private readonly MateChatWorld _world = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_mate_is_the_session_in_its_tmux_session()
    {
        _world.Observe(MateChatWorld.InTmux("child", startTicks: 99), MateChatWorld.InTmux());   // why: an agent the Mate starts runs in the same tmux session, later

        var seat = await _world.Seats().Now(Token);

        Assert.Equal((MateChatWorld.Session, null), (seat?.Session.Ref.Id.Value, seat?.Rex));
        Assert.Equal(MateChatWorld.Conversation(), seat?.Conversation);
        Assert.DoesNotContain(MateChatWorld.Session, seat?.Conversation, StringComparison.Ordinal);
        Assert.Equal(0, _world.Rex.Asked);   // why: a question to Rex starts processes, and no session runs in Rex
    }

    [Fact]
    public async Task A_session_elsewhere_or_without_a_known_id_is_not_the_mate()
    {
        var mate = MateChatWorld.InTmux();
        _world.Observe(
            mate with { Host = mate.Host with { Tmux = mate.Host.Tmux! with { SocketKind = "default" } } },   // why: InTmux sets it
            mate with { Host = mate.Host with { Tmux = mate.Host.Tmux! with { Session = "other" } } },   // why: InTmux sets it
            mate with { IdKnown = false },
            MateChatWorld.InTmux(provider: "antigravity"));

        Assert.Null(await _world.Seats().Now(Token));
        Assert.Null(await _world.Seats().Fresh(Token));
    }

    [Fact]
    public async Task Before_the_first_look_there_is_no_mate() => Assert.Null(await new Features.Mate.MateSeats(new Testing.InMemorySessionSnapshot(), _world.Clock).Now(Token));

    [Fact]
    public async Task The_mate_in_rex_is_the_session_in_its_block_and_rex_is_asked_once()
    {
        _world.Rex.Block = _block;
        _world.Observe(MateChatWorld.InRex("blk_9", "other"), MateChatWorld.InRex("blk_1"));
        var seats = _world.Seats();

        for (var i = 0; i < 5; i++)
        {
            var seat = await seats.Now(Token);
            Assert.Equal((MateChatWorld.Session, _block), (seat?.Session.Ref.Id.Value, seat?.Rex));
            _world.Clock.Advance(TimeSpan.FromSeconds(10));
        }

        Assert.Equal(1, _world.Rex.Asked);
    }

    [Fact]
    public async Task A_restarted_mate_in_rex_is_found_again()
    {
        _world.Rex.Block = _block;
        _world.Observe(MateChatWorld.InRex("blk_1"));
        var seats = _world.Seats();
        _ = await seats.Now(Token);

        _world.Rex.Block = new MateRexBlock("sess-2", "blk_2");
        _world.Observe(MateChatWorld.InRex("blk_2", "next"));
        Assert.Null(await seats.Now(Token));   // Rex was asked a moment ago
        _world.Clock.Advance(TimeSpan.FromSeconds(6));

        Assert.Equal("next", (await seats.Now(Token))?.Session.Ref.Id.Value);
    }

    [Fact]
    public async Task A_send_always_asks_rex()
    {
        _world.Rex.Block = _block;
        _world.Observe(MateChatWorld.InRex("blk_1"));
        var seats = _world.Seats();
        _ = await seats.Now(Token);
        _world.Rex.Block = null;

        Assert.Null(await seats.Fresh(Token));
    }
}
