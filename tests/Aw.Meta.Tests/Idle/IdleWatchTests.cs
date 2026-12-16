using Aw.Meta.Core.Config;
using Aw.Meta.Core.Idle;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Idle;

// #4913: the idle clock, pure. Limit 20m unless a test says otherwise.
public sealed class IdleWatchTests
{
    private static readonly IdleConfig _config = new("20m");

    private IdleMemory _memory = IdleMemory.Empty;

    private static IdleReading Idle(string lane = "api", int? activity = null) =>
        new(lane, "t1-" + lane, IdleState.Idle, activity is { } minute ? A.At(minute) : null);

    private static IdleReading Busy(string lane = "api") => new(lane, "t1-" + lane, IdleState.Busy);

    // One look at the given minute; the memory goes through its stored form, as it does between watches.
    private IdleStep Look(int minute, params IdleReading[] readings) => Look(minute, _config, readings);

    private IdleStep Look(int minute, IdleConfig config, params IdleReading[] readings)
    {
        var step = IdleWatch.Step(IdleMemory.Parse(_memory.Format()), readings, A.At(minute), config);
        _memory = step.Memory;
        return step;
    }

    [Fact, Trait("Lane", "unit")]
    public void The_clock_starts_at_the_first_idle_look_and_reports_once_two_looks_past_the_limit_agree()
    {
        Assert.Empty(Look(0, Idle()).Lines);
        Assert.Empty(Look(10, Idle()).Lines);
        Assert.Empty(Look(20, Idle()).Lines);

        var step = Look(22, Idle());

        Assert.Equal(["LANE IDLE api 22m"], step.Lines);
        var nudge = Assert.Single(step.Opened);
        Assert.Equal(("api", "t1-api", false, A.At(22), 22), (nudge.Lane, nudge.Session, nudge.LaneSend, nudge.At, nudge.Minutes));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_known_earlier_activity_starts_the_clock_there()
    {
        Assert.Empty(Look(30, Idle(activity: 0)).Lines);

        Assert.Equal(["LANE IDLE api 32m"], Look(32, Idle(activity: 0)).Lines);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_single_look_past_the_limit_followed_by_activity_reports_nothing()
    {
        _ = Look(0, Idle(activity: 0));
        Assert.Empty(Look(21, Idle(activity: 0)).Lines);

        Assert.Empty(Look(23, Idle(activity: 22)).Lines);
        Assert.Empty(Look(42, Idle(activity: 22)).Lines);
        Assert.Equal(["LANE IDLE api 22m"], Look(44, Idle(activity: 22)).Lines);
    }

    [Fact, Trait("Lane", "unit")]
    public void Activity_after_a_report_restarts_the_clock_and_settles_the_nudge_without_a_line()
    {
        _ = Look(0, Idle(activity: 0));
        _ = Look(20, Idle(activity: 0));
        _ = Look(22, Idle(activity: 0));

        var step = Look(30, Idle(activity: 29));

        Assert.Empty(step.Lines);
        Assert.Equal(["api"], step.Settled);
        Assert.Equal(A.At(29), _memory.Entries["api"].Since);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_re_armed_watch_does_not_repeat_a_report_and_the_next_comes_a_whole_limit_later()
    {
        _ = Look(0, Idle());
        _ = Look(20, Idle());
        _ = Assert.Single(Look(22, Idle()).Lines);

        Assert.Empty(Look(24, Idle()).Lines);
        Assert.Empty(Look(42, Idle()).Lines);
        Assert.Equal(["LANE IDLE api 44m"], Look(44, Idle()).Lines);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_busy_look_prints_LANE_BUSY_once_after_a_report_settles_the_nudge_and_forgets_the_clock()
    {
        _ = Look(0, Idle());
        _ = Look(20, Idle());
        _ = Look(22, Idle());

        var busy = Look(25, Busy());

        Assert.Equal(["LANE BUSY api"], busy.Lines);
        Assert.Equal(["api"], busy.Settled);
        Assert.False(_memory.Entries.ContainsKey("api"));
        Assert.Empty(Look(26, Busy()).Lines);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_busy_look_before_any_report_prints_nothing()
    {
        _ = Look(0, Idle());

        Assert.Empty(Look(5, Busy()).Lines);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_unknown_look_leaves_the_clock_running()
    {
        _ = Look(0, Idle());
        _ = Look(20, new IdleReading("api", "t1-api", IdleState.Unknown));

        Assert.Empty(Look(21, Idle()).Lines);
        Assert.Equal(["LANE IDLE api 22m"], Look(22, Idle()).Lines);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_escalation_fires_at_escalateAfter_reports_in_a_row_and_only_once()
    {
        var config = new IdleConfig("10m", escalateAfter: 2);
        _ = Look(0, config, Idle());
        _ = Look(10, config, Idle());
        Assert.Empty(Look(11, config, Idle()).Escalations);
        _ = Look(21, config, Idle());

        var second = Look(22, config, Idle());

        Assert.Equal(["LANE IDLE api 22m"], second.Lines);
        Assert.Equal(new IdleEscalation("api", 2, 22), Assert.Single(second.Escalations));
        _ = Look(32, config, Idle());
        Assert.Empty(Look(33, config, Idle()).Escalations);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_busy_look_between_reports_resets_the_count()
    {
        var config = new IdleConfig("10m", escalateAfter: 2);
        _ = Look(0, config, Idle());
        _ = Look(10, config, Idle());
        _ = Look(11, config, Idle());
        _ = Look(12, config, Busy());
        _ = Look(13, config, Idle());
        _ = Look(23, config, Idle());

        var again = Look(24, config, Idle());

        Assert.Equal(["LANE IDLE api 11m"], again.Lines);
        Assert.Empty(again.Escalations);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_lane_with_no_reading_is_forgotten()
    {
        _ = Look(0, Idle());

        _ = Look(5);

        Assert.Empty(_memory.Entries);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_unseen_remote_lane_reports_LANE_IDLE_question_since_its_last_message_and_never_counts()
    {
        var config = new IdleConfig("10m", escalateAfter: 1);
        var unseen = new IdleReading("mac", "t1-mac", IdleState.Unseen, A.At(0));
        _ = Look(10, config, unseen);

        var step = Look(12, config, unseen);

        Assert.Equal(["LANE IDLE? mac 12m since its last message"], step.Lines);
        Assert.Empty(step.Opened);
        Assert.Empty(step.Escalations);
        Assert.Equal(0, _memory.Entries["mac"].Count);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_unseen_lane_with_no_message_says_its_state_cant_be_read()
    {
        var unseen = new IdleReading("mac", "t1-mac", IdleState.Unseen);
        _ = Look(0, unseen);
        _ = Look(20, unseen);

        Assert.Equal(["LANE IDLE? mac 22m: its state can't be read"], Look(22, unseen).Lines);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_lane_send_lane_opens_a_lane_send_nudge()
    {
        var beat = new IdleReading("codex", "t1-codex", IdleState.Idle, A.At(0), LaneSend: true);
        _ = Look(20, beat);

        Assert.True(Assert.Single(Look(22, beat).Opened).LaneSend);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_stored_form_round_trips_and_damaged_lines_read_as_no_clock()
    {
        _ = Look(0, Idle(activity: 0));
        _ = Look(20, Idle(activity: 0));

        Assert.Equal(_memory.Format(), IdleMemory.Parse(_memory.Format()).Format());
        Assert.True(_memory.Entries["api"].Pending);
        Assert.Empty(IdleMemory.Parse("api\tnot a time\t-\t-\t0\t0\t0\t0").Entries);
        Assert.Empty(IdleMemory.Parse(null).Entries);
    }
}
