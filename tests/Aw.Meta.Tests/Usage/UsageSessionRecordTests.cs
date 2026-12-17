using Aw.Meta.Core.Usage;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Usage;

// #5409: the watch types the resume line into a lane that reads idle, so a lane in a turn must not read idle because its screen lacks "to interrupt".
public sealed class UsageSessionRecordTests
{
    private const string Spinner = "\n✻ Forming… (running PreToolUse hooks… 8/9 · 6s · ↓ 414 tokens)";

    private readonly UsageWorld _w = new();

    private async Task<UsageReading> Api()
    {
        var team = (await _w.World.Config.Load(CancellationToken.None)).Value;
        var rows = await _w.Reader.Read(team, CancellationToken.None);
        Assert.True(rows.IsSuccess, rows.IsError ? rows.Error.Message : string.Empty);
        return rows.Value[0];
    }

    private async Task Lane(string screen, string status)
    {
        await _w.Ready();
        _w.LaneSession("api", "s-api");
        _w.World.Panes.Show("t1-api", screen);
        _w.World.LaneSessions.SetStatus("t1-api", status);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("busy")]
    [InlineData("waiting")]
    public async Task A_stop_on_the_screen_of_a_lane_whose_record_says_it_works_is_not_idle(string status)
    {
        await Lane(UsageWorld.Idle(UsageWorld.Limit + Spinner), status);

        var api = await Api();

        Assert.Equal(UsageState.Limited, api.State);
        Assert.False(api.Idle);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_passed_stop_in_the_transcript_of_a_lane_whose_record_says_busy_is_not_idle()
    {
        await Lane(UsageWorld.Idle("⏺ fine" + Spinner), "busy");
        _w.World.ClaudeTranscripts.Put("s-api", UsageWorld.LimitLine + "\n", A.At(58));
        _w.World.Clock.Advance(TimeSpan.FromMinutes(40));

        var api = await Api();

        Assert.Equal("transcript, reset passed", api.Source);
        Assert.False(api.Idle);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_record_that_can_not_be_read_keeps_the_stop_and_is_not_idle()
    {
        await Lane(UsageWorld.Idle(UsageWorld.Limit), "idle");
        _w.World.LaneSessions.SetUnreadable("t1-api", unreadable: true);

        var api = await Api();

        Assert.Equal(UsageState.Limited, api.State);
        Assert.False(api.Idle);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_record_at_its_prompt_wins_over_the_words_to_interrupt_on_the_screen()
    {
        await Lane(UsageWorld.Busy(UsageWorld.Limit), "idle");

        Assert.True((await Api()).Idle);
    }

    // The turn starts right after the first of the two reads, whichever that is: the second one must show it.
    [Fact, Trait("Lane", "unit")]
    public async Task A_turn_that_starts_between_the_read_of_the_screen_and_of_the_record_is_not_idle()
    {
        await Lane(UsageWorld.Idle(UsageWorld.Limit), "idle");
        _w.World.Panes.AfterCapture = StartTurn;
        _w.World.LaneSessions.AfterRead = StartTurn;

        Assert.False((await Api()).Idle);
    }

    private void StartTurn(string session)
    {
        if (string.Equals(session, "t1-api", StringComparison.Ordinal))
        {
            _w.World.Panes.Show(session, UsageWorld.Busy(UsageWorld.Limit));
            _w.World.LaneSessions.SetStatus(session, "busy");
        }
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_status_this_build_does_not_know_leaves_it_to_the_screen()
    {
        await Lane(UsageWorld.Busy(UsageWorld.Limit), "dreaming");
        Assert.False((await Api()).Idle);

        _w.World.Panes.Show("t1-api", UsageWorld.Idle(UsageWorld.Limit));
        Assert.True((await Api()).Idle);
    }
}
