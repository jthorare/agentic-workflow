using Aw.Meta.Core.Config;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Idle;

// #5409: Claude Code 2.1.351 doesn't always print "to interrupt" while a turn runs, so a busy lane read as idle. Its sessions record says what it is doing.
public sealed class IdleSessionRecordTests
{
    private const string Session = "t1-api";
    private const string Spinner = "✻ Forming… (running PreToolUse hooks… 8/9 · 6s · ↓ 414 tokens)\n";
    private const string Interrupt = "⏺ The old spinner said esc to interrupt.\n";

    private static readonly string _rule = new('─', 20);

    private readonly MetaWorld _world = new();

    // Lane api with an empty prompt under the output; its transcript was last written 30 minutes before the first look, its limit is 20 minutes.
    private async Task Lane(string output, string? status)
    {
        await _world.Ready();
        _ = await _world.Config.Save(new TeamConfig("t1", "/work", ["meta", "api"], "meta") { Idle = new IdleConfig("20m") }, CancellationToken.None);
        _world.Panes.Put(Session, "claude");
        _world.Panes.Show(Session, output + _rule + "\n❯ \n" + _rule + "\n");
        _world.Sessions.Add(A.Live(Session, "s-api"));
        _world.ClaudeTranscripts.Put("s-api", "{}\n", A.At(30));
        _world.LaneSessions.Set(Session, "s-api");
        if (status is not null)
        {
            _world.LaneSessions.SetStatus(Session, status);
        }
    }

    private async Task<IReadOnlyList<string>> Check()
    {
        var team = (await _world.Config.Load(CancellationToken.None)).Value;
        return await _world.Idle.Check(team, CancellationToken.None);
    }

    // Two looks, two minutes apart: the second reports a lane already past its limit.
    private async Task<IReadOnlyList<string>> TwoLooks()
    {
        _ = await Check();
        _world.Clock.Advance(TimeSpan.FromMinutes(2));
        return await Check();
    }

    // "waiting" is an open dialog: it may be the running turn's own question.
    [Theory, Trait("Lane", "unit")]
    [InlineData("busy")]
    [InlineData("waiting")]
    public async Task A_lane_whose_record_says_it_works_is_never_reported_idle(string status)
    {
        await Lane(Spinner, status);

        Assert.Empty(await TwoLooks());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_lane_reported_idle_is_LANE_BUSY_once_its_record_says_so()
    {
        await Lane(Spinner, "idle");
        Assert.Equal(["LANE IDLE api 32m"], await TwoLooks());
        _world.LaneSessions.SetStatus(Session, "busy");

        Assert.Equal(["LANE BUSY api"], await Check());
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("idle")]
    [InlineData("shell")]
    public async Task A_record_at_its_prompt_wins_over_the_words_to_interrupt_on_the_screen(string status)
    {
        await Lane(Interrupt, status);

        Assert.Equal(["LANE IDLE api 32m"], await TwoLooks());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_record_that_can_not_be_read_is_neither_idle_nor_busy()
    {
        await Lane(Spinner, "idle");
        _world.LaneSessions.SetUnreadable(Session, unreadable: true);
        Assert.Empty(await TwoLooks());

        _world.LaneSessions.SetUnreadable(Session, unreadable: false);
        Assert.Equal(["LANE IDLE api 34m"], await TwoLooks());

        _world.LaneSessions.SetUnreadable(Session, unreadable: true);
        Assert.Empty(await Check());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_record_with_no_status_leaves_it_to_the_screen()
    {
        await Lane(Interrupt, status: null);
        Assert.Empty(await TwoLooks());

        _world.Panes.Show(Session, "⏺ Done.\n" + _rule + "\n❯ \n" + _rule + "\n");
        Assert.Equal(["LANE IDLE api 34m"], await TwoLooks());
    }
}
