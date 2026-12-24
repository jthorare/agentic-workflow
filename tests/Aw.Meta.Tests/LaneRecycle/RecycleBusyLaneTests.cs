using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Ids;
using Aw.Meta.Core.Lanes;
using Aw.Meta.Features.LaneRecycle;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.LaneRecycle;

// #5400: /clear typed into a running turn was queued and ran 15 minutes later. lane-recycle gave up after 180 s and lane-sessions kept the dead id.
public sealed class RecycleBusyLaneTests
{
    private const string Digest = "/home/x/digests/t1-api-2026-12-17.md";
    private const string Pane = "t1-api";
    private const string ContinueLine = "Read and continue from " + Digest;
    private const string Again = "aw-meta lane-recycle api --digest '" + Digest + "'";
    private readonly MetaWorld _world = new();

    private LaneRecycleService Service(Action<TimeSpan>? afterWait = null)
    {
        var start = _world.Clock.GetUtcNow();
        var delay = new HookingDelay(_world.Delay, _world.Clock, (_, now) =>
        {
            afterWait?.Invoke(now - start);
            return ValueTask.CompletedTask;
        });
        var runner = new RecycleRunner(new PaneSubmitter(_world.Panes, delay), _world.LaneSessions, _world.LaneFiles, _world.Log, delay, _world.Clock, new RecycleSettler(_world.Messages, _world.Sync, _world.Clock));
        return new LaneRecycleService(
            _world.Config,
            new RecycleGuard(_world.LaneFiles, _world.LaneSessions, _world.Digests, _world.Context, _world.Clock),
            runner,
            new SwitchRunner(new PaneSubmitter(_world.Panes, delay), _world.LaneSessions, _world.Runner, _world.Log, delay, _world.Clock),
            new RecycleWaiter(new InMemoryWaiterLauncher(), _world.LaneFiles, new InMemoryProcessLiveness(), new LaneBeats(_world.Values, delay), runner, _world.Log, _world.Clock));
    }

    private async Task Ready(string status, string lane = "api")
    {
        await _world.Ready();
        _world.LaneFiles.Put(new LaneRecord(lane, SessionId.From("s-old"), Agent: null, A.At(1)));
        _world.LaneSessions.Set("t1-" + lane, "s-old");
        _world.LaneSessions.SetStatus("t1-" + lane, status);
        _world.Panes.Put("t1-" + lane, "claude");
        _world.ClaudeTranscripts.PutUsage("s-old", 487_000, A.At(30));
        _world.Digests.Put(Digest, 1200, _world.Clock.GetUtcNow().AddMinutes(-5));
    }

    private async Task<Result<LaneRecycleResponse>> Run(Action<TimeSpan>? afterWait = null, bool dryRun = false) =>
        await Service(afterWait).Handle(new LaneRecycleRequest("api", Digest, dryRun), CancellationToken.None);

    private async Task<string> Recorded(string lane = "api") =>
        (await _world.LaneFiles.Record(lane, CancellationToken.None)).Value!.Session!.Value.Value;

    [Fact, Trait("Lane", "unit")]
    public async Task A_lane_busy_for_longer_than_180_s_gets_no_keys_until_its_turn_ends_and_is_then_recycled()
    {
        await Ready("busy");
        var typedInTheTurn = 0;

        var result = await Run(elapsed =>
        {
            if (elapsed < TimeSpan.FromMinutes(15))
            {
                typedInTheTurn = _world.Panes.Woken.Count;
                return;
            }

            _world.LaneSessions.SetStatus(Pane, "idle");
            if (_world.Panes.Woken.Count > 0)
            {
                _world.LaneSessions.Set(Pane, "s-new");
            }
        });

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal(0, typedInTheTurn);
        Assert.Equal([(Pane, "/clear"), (Pane, ContinueLine)], _world.Panes.Woken);
        Assert.Equal("s-new", await Recorded());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_clear_queued_earlier_that_lands_during_the_wait_is_not_typed_again_and_its_session_is_recorded()
    {
        await Ready("busy");

        var result = await Run(elapsed =>
        {
            if (elapsed > TimeSpan.FromMinutes(10))
            {
                _world.LaneSessions.Set(Pane, "s-new");
                _world.LaneSessions.SetStatus(Pane, "idle");
            }
        });

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal([(Pane, ContinueLine)], _world.Panes.Woken);
        Assert.Equal(("s-old", "s-new"), (result.Value.OldSession, result.Value.NewSession));
        Assert.Equal("s-new", await Recorded());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_turn_that_does_not_end_in_30_minutes_is_refused_with_nothing_typed_and_the_command_to_run_again()
    {
        await Ready("busy");
        var start = _world.Clock.GetUtcNow();

        var result = await Run();

        Assert.Equal(MetaErrors.RecycleRefused.Code, result.Error.Code);
        Assert.Contains("30 min", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains(Again, result.Error.Message, StringComparison.Ordinal);
        Assert.True(_world.Clock.GetUtcNow() - start >= TimeSpan.FromMinutes(30));
        Assert.Empty(_world.Panes.Woken);
        Assert.Equal(0, _world.Panes.Enters);
        Assert.Equal("s-old", await Recorded());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_lane_with_a_dialog_open_is_refused_at_once_with_nothing_typed()
    {
        await Ready("waiting");

        var result = await Run();

        Assert.Equal(MetaErrors.RecycleRefused.Code, result.Error.Code);
        Assert.Contains("dialog", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains(Again, result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_world.Delay.Waits);
        Assert.Empty(_world.Panes.Woken);
    }

    // A message can start a turn between the check and the /clear, which then waits in Claude Code's queue.
    [Fact, Trait("Lane", "unit")]
    public async Task A_turn_that_starts_under_the_clear_does_not_use_up_the_180_s()
    {
        await Ready("idle");

        var result = await Run(elapsed =>
        {
            if (elapsed > TimeSpan.FromMinutes(12))
            {
                _world.LaneSessions.SetStatus(Pane, "idle");
                _world.LaneSessions.Set(Pane, "s-new");
            }
            else if (_world.Panes.Woken.Count > 0)
            {
                _world.LaneSessions.SetStatus(Pane, "busy");
            }
        });

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal([(Pane, "/clear"), (Pane, ContinueLine)], _world.Panes.Woken);
        Assert.Equal("s-new", await Recorded());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task After_a_give_up_the_named_command_records_the_late_session_and_continues_without_a_second_clear()
    {
        await Ready("idle");
        var gaveUp = await Run();
        Assert.Equal(MetaErrors.RecycleTimedOut.Code, gaveUp.Error.Code);
        Assert.Contains("lane-sessions/api still holds s-old", gaveUp.Error.Message, StringComparison.Ordinal);
        Assert.Contains(Again, gaveUp.Error.Message, StringComparison.Ordinal);

        _world.LaneSessions.Set(Pane, "s-new");   // the /clear lands late; nothing has run in the new session yet
        var again = await Run();

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : string.Empty);
        Assert.Equal([(Pane, "/clear"), (Pane, ContinueLine)], _world.Panes.Woken);
        Assert.Equal(("s-old", "s-new"), (again.Value.OldSession, again.Value.NewSession));
        Assert.Equal("s-new", await Recorded());
    }

    // A lane cleared by hand that has worked since and then wrote the digest: its context is real, so a recycle clears it as always.
    [Fact, Trait("Lane", "unit")]
    public async Task A_live_session_that_was_used_is_cleared_even_when_lane_sessions_holds_an_older_id()
    {
        await Ready("idle");
        _world.LaneSessions.Set(Pane, "s-used", since: A.At(30));   // the digest is from A.At(55)
        _world.ClaudeTranscripts.PutUsage("s-used", 310_000, A.At(40));

        var result = await Run(ClearLands);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal([(Pane, "/clear"), (Pane, ContinueLine)], _world.Panes.Woken);
        Assert.Equal("s-new", await Recorded());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_dry_run_on_a_lane_that_is_already_cleared_lists_no_clear()
    {
        await Ready("idle");
        _world.LaneSessions.Set(Pane, "s-new");

        var result = await Run(dryRun: true);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.DoesNotContain(result.Value.Steps, static s => s.StartsWith("type /clear", StringComparison.Ordinal));
        Assert.Contains(result.Value.Steps, static s => s.Contains("already cleared", StringComparison.Ordinal));
        Assert.Empty(_world.Panes.Woken);
    }

    // The cleared meta sits at an empty prompt, so no turn ends and no stop beat comes: the waiter must not wait 30 minutes for one.
    [Fact, Trait("Lane", "unit")]
    public async Task The_meta_waiter_continues_an_already_cleared_meta_without_a_stop_beat()
    {
        await Ready("idle", lane: "meta");
        _world.LaneSessions.Set("t1-meta", "s-new");

        var result = await Service().Handle(new LaneRecycleRequest("meta", Digest, DryRun: false, Detach: false, WaitIdle: true), CancellationToken.None);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal([("t1-meta", ContinueLine)], _world.Panes.Woken);
        Assert.Equal("s-new", await Recorded("meta"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_new_session_that_can_not_be_recorded_names_the_dead_id_and_the_command()
    {
        await Ready("idle");
        _world.LaneFiles.RecordFailure = MetaErrors.HostUnreadable.With("disk full");

        var result = await Run(_ =>
        {
            if (_world.Panes.Woken.Count > 0)
            {
                _world.LaneSessions.Set(Pane, "s-new");
            }
        });

        Assert.Equal(MetaErrors.HostUnreadable.Code, result.Error.Code);
        Assert.Contains("disk full", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains("lane-sessions/api still holds s-old", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains(Again, result.Error.Message, StringComparison.Ordinal);
        Assert.Equal([(Pane, "/clear")], _world.Panes.Woken);
    }

    // The /clear, once typed, takes effect at the next poll.
    private void ClearLands(TimeSpan _)
    {
        if (_world.Panes.Woken.Count > 0)
        {
            _world.LaneSessions.Set(Pane, "s-new");
        }
    }

    // One tmux call that times out, or a sessions record read while Claude Code writes it, says nothing about the turn.
    [Fact, Trait("Lane", "unit")]
    public async Task One_read_that_fails_during_a_turn_does_not_end_the_wait()
    {
        await Ready("busy");
        var polls = 0;
        var typedInTheTurn = 0;

        var result = await Run(elapsed =>
        {
            _world.LaneSessions.SetUnreadable(Pane, ++polls == 2);
            if (elapsed < TimeSpan.FromMinutes(5))
            {
                typedInTheTurn = _world.Panes.Woken.Count;
                return;
            }

            _world.LaneSessions.SetStatus(Pane, "idle");
            ClearLands(elapsed);
        });

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal(0, typedInTheTurn);
        Assert.Equal([(Pane, "/clear"), (Pane, ContinueLine)], _world.Panes.Woken);
        Assert.Equal("s-new", await Recorded());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_lane_that_stays_unreadable_for_30_minutes_is_refused_with_nothing_typed()
    {
        await Ready("busy");

        var result = await Run(_ => _world.LaneSessions.SetUnreadable(Pane, unreadable: true));

        Assert.Empty(_world.Panes.Woken);
        Assert.Equal(MetaErrors.RecycleRefused.Code, result.Error.Code);
        Assert.Contains("can't be read", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains(Again, result.Error.Message, StringComparison.Ordinal);
        Assert.Equal("s-old", await Recorded());
    }

    // The old id in lane-sessions is not the live one, so a /clear here would let the poll take the live id from before it as the new one.
    [Fact, Trait("Lane", "unit")]
    public async Task An_already_cleared_lane_that_can_not_be_read_for_a_moment_gets_no_clear()
    {
        await Ready("busy");
        _world.LaneSessions.Set(Pane, "s-new");
        var polls = 0;

        var result = await Run(_ =>
        {
            _world.LaneSessions.SetStatus(Pane, "idle");
            _world.LaneSessions.SetUnreadable(Pane, ++polls < 3);
        });

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal([(Pane, ContinueLine)], _world.Panes.Woken);
        Assert.Equal("s-new", await Recorded());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Time_the_lane_can_not_be_read_after_the_clear_does_not_use_up_the_180_s()
    {
        await Ready("idle");

        var result = await Run(elapsed =>
        {
            if (_world.Panes.Woken.Count > 0)
            {
                _world.LaneSessions.SetUnreadable(Pane, elapsed < TimeSpan.FromMinutes(5));
                _world.LaneSessions.Set(Pane, "s-new");
            }
        });

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal([(Pane, "/clear"), (Pane, ContinueLine)], _world.Panes.Woken);
        Assert.Equal("s-new", await Recorded());
    }

    // Claude Code may show "idle" for a moment before it runs the /clear an earlier recycle left in its queue.
    [Fact, Trait("Lane", "unit")]
    public async Task A_queued_clear_that_runs_just_after_the_turn_ends_is_not_typed_again()
    {
        await Ready("busy");
        var polls = 0;

        var result = await Run(_ =>
        {
            polls++;
            if (polls == 3)
            {
                _world.LaneSessions.SetStatus(Pane, "idle");
            }
            else if (polls == 4)
            {
                _world.LaneSessions.Set(Pane, "s-new");
            }
        });

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal([(Pane, ContinueLine)], _world.Panes.Woken);
        Assert.Equal("s-new", await Recorded());
    }

    // The first run gave up, its /clear landed as s-new, and someone worked in s-new: the digest knows nothing of that work.
    [Fact, Trait("Lane", "unit")]
    public async Task A_session_used_after_the_late_clear_is_refused_while_the_digest_is_older_than_it()
    {
        await Ready("idle");
        _world.LaneSessions.Set(Pane, "s-new", since: A.At(57));   // the digest is from A.At(55)
        _world.ClaudeTranscripts.PutUsage("s-new", 60_000, A.At(58));

        var result = await Run(ClearLands);

        Assert.Empty(_world.Panes.Woken);
        Assert.Equal(MetaErrors.RecycleRefused.Code, result.Error.Code);
        Assert.Contains("s-new", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains("fresh digest", result.Error.Message, StringComparison.Ordinal);
        Assert.Equal("s-old", await Recorded());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_used_session_is_refused_for_an_older_digest_also_when_the_lane_has_no_recorded_id()
    {
        await Ready("idle");
        _world.LaneFiles.Put(new LaneRecord("api", Session: null, Agent: null));
        _world.LaneSessions.Set(Pane, "s-new", since: A.At(57));
        _world.ClaudeTranscripts.PutUsage("s-new", 60_000, A.At(58));

        var result = await Run(ClearLands);

        Assert.Empty(_world.Panes.Woken);
        Assert.Equal(MetaErrors.RecycleRefused.Code, result.Error.Code);
    }

    // Nothing shows whether the digest covers the session, so the refusal names the way on: clear it by hand, then run the command again.
    [Fact, Trait("Lane", "unit")]
    public async Task A_used_session_with_no_known_start_is_refused_when_lane_sessions_holds_another_id()
    {
        await Ready("idle");
        _world.LaneSessions.Set(Pane, "s-used");
        _world.ClaudeTranscripts.PutUsage("s-used", 60_000, A.At(40));

        var result = await Run(ClearLands);

        Assert.Empty(_world.Panes.Woken);
        Assert.Equal(MetaErrors.RecycleRefused.Code, result.Error.Code);
        Assert.Contains("type /clear", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains(Again, result.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_whose_transcript_can_not_be_read_is_not_taken_for_a_cleared_one()
    {
        await Ready("idle");
        _world.LaneSessions.Set(Pane, "s-full", since: A.At(30));
        _world.ClaudeTranscripts.FailFor("s-full");

        var result = await Run(ClearLands);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal([(Pane, "/clear"), (Pane, ContinueLine)], _world.Panes.Woken);
    }

    // The context check reads the last 1 MiB; one long tool result can fill it with no API call in sight.
    [Fact, Trait("Lane", "unit")]
    public async Task A_session_with_its_last_API_call_far_back_in_the_transcript_is_not_taken_for_a_cleared_one()
    {
        await Ready("idle");
        _world.LaneSessions.Set(Pane, "s-full", since: A.At(30));
        var longResult = "{\"type\":\"user\",\"text\":\"" + new string('x', LaneContextReader.TailBytes) + "\"}";
        _world.ClaudeTranscripts.Put("s-full", A.UsageLine(310_000) + "\n" + longResult + "\n", A.At(40));

        var result = await Run(ClearLands);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal([(Pane, "/clear"), (Pane, ContinueLine)], _world.Panes.Woken);
    }
}
