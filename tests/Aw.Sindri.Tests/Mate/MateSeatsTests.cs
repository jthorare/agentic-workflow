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
            MateChatWorld.InTmux(provider: "cursor"));

        Assert.Null(await _world.Seats().Now(Token));
        Assert.Null(await _world.Seats().Fresh(Token));
    }

    [Fact]
    public async Task Before_the_first_look_there_is_no_mate() => Assert.Null(await new Features.Mate.MateSeats(new Testing.InMemorySessionSnapshot(), _world.Terminal, _world.Processes, _world.Clock).Now(Token));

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

    // why: a second Sindri with its own tmux folder has the same socket name and the same session name
    [Fact]
    public async Task An_older_mate_of_another_sindri_is_not_the_mate()
    {
        _world.Observe(MateChatWorld.InTmux("foreign", startTicks: 5, pid: 50), MateChatWorld.InTmux(startTicks: 10, pid: 60));
        _world.Terminal.Holds = static t => t.Pid == 60;

        Assert.Equal(MateChatWorld.Session, (await _world.Seats().Now(Token))?.Session.Ref.Id.Value);
        Assert.Equal(MateChatWorld.Session, (await _world.Seats().Fresh(Token))?.Session.Ref.Id.Value);
    }

    [Fact]
    public async Task A_mate_that_left_its_terminal_is_no_mate()
    {
        _world.Terminal.Holds = static _ => false;

        Assert.Null(await _world.Seats().Now(Token));
        Assert.Null(await _world.Seats().Fresh(Token));
    }

    // why: a session's state file can name any session id, and the file a Codex process writes to can't be claimed that way
    [Theory]
    [InlineData("/h/.codex/sessions/2026/01/01/rollout-2026-01-01T00-00-00-" + MateChatWorld.Session + ".jsonl", true)]
    [InlineData("/h/.codex/sessions/2026/01/01/rollout-2026-01-01T00-00-00-00000000-0000-4000-8000-000000000009.jsonl", false)]
    [InlineData("/h/other.jsonl", true)]
    public async Task A_codex_mate_whose_open_transcript_is_another_one_has_no_chat(string open, bool expected)
    {
        _world.Observe(MateChatWorld.InTmux(provider: "codex"));
        _ = _world.Processes.With(new ProcessEntry(1, 0, "codex", 0, 10), files: [open]);

        Assert.Equal(expected, await _world.Seats().Now(Token) is not null);
    }

    [Fact]
    public async Task An_antigravity_mate_has_a_chat()
    {
        _world.Observe(MateChatWorld.InTmux(provider: "antigravity"));

        Assert.Equal("antigravity", (await _world.Seats().Now(Token))?.Session.Ref.Provider.Value);
    }

    // why: a helper that the Mate started would show its own conversation, while the text goes to the Mate
    [Theory]
    [InlineData("cursor", true, "codex", false)]
    [InlineData("cursor", true, "codex", true)]
    [InlineData("codex", false, "claude-code", false)]
    [InlineData("codex", false, "claude-code", true)]
    public async Task A_helper_is_never_shown_as_a_mate_that_has_no_chat(string mate, bool idKnown, string helper, bool inRex)
    {
        _world.Rex.Block = inRex ? _block : null;
        _world.Observe(
            inRex ? MateChatWorld.InRex("blk_1", "helper", pid: 2, helper, startTicks: 20) : MateChatWorld.InTmux("helper", helper, startTicks: 20, pid: 2),
            (inRex ? MateChatWorld.InRex("blk_1", provider: mate) : MateChatWorld.InTmux(provider: mate)) with { IdKnown = idKnown });
        _ = _world.Processes.With(new ProcessEntry(1, 0, "mate", 0, 10)).With(new ProcessEntry(2, 1, "helper", 0, 20));

        Assert.Null(await _world.Seats().Now(Token));
        Assert.Null(await _world.Seats().Fresh(Token));
    }

    // why: which of two unrelated agents in one block is the Mate would be a guess
    [Fact]
    public async Task Two_unrelated_agents_in_the_block_are_no_mate()
    {
        _world.Rex.Block = _block;
        _world.Observe(MateChatWorld.InRex("blk_1", pid: 1), MateChatWorld.InRex("blk_1", "other", pid: 2));
        _ = _world.Processes.With(new ProcessEntry(1, 0, "claude", 0, 10)).With(new ProcessEntry(2, 0, "claude", 0, 10));
        Assert.Null(await _world.Seats().Fresh(Token));

        _ = _world.Processes.With(new ProcessEntry(2, 1, "claude", 0, 10));
        Assert.Equal(MateChatWorld.Session, (await _world.Seats().Fresh(Token))?.Session.Ref.Id.Value);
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
