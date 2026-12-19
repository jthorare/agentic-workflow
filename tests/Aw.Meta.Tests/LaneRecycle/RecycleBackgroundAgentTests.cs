using System.Globalization;
using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Ids;
using Aw.Meta.Core.Lanes;
using Aw.Meta.Features.LaneRecycle;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Routing;

namespace Aw.Meta.Tests.LaneRecycle;

// #5491: a lane at its prompt with a background agent running keeps status "busy" in Claude Code's sessions record, so lane-recycle waited
// 30 minutes for a turn that had ended. The screens are assembled from the rows Claude Code 2.1.353 showed in a scratch lane; no raw capture is saved.
// To take one at the wait prompt: tmux -L <socket> capture-pane -e -p -t '=<session>:'
public sealed class RecycleBackgroundAgentTests
{
    private const string Digest = "/home/x/digests/t1-api-2026-12-18.md";
    private const string Pane = "t1-api";
    private const string ContinueLine = "Read and continue from " + Digest;
    private const string Again = "aw-meta lane-recycle api --digest '" + Digest + "'";
    private static readonly string _rule = new('─', 60);
    private readonly MetaWorld _world = new();

    // The turn has ended and one background agent runs: the wait line sits right above the input box.
    internal static string Waiting(int agents = 1) => WaitingWith(WaitRow(agents));

    internal static string WaitRow(int agents) => $"✻ Waiting for {agents.ToString(CultureInfo.InvariantCulture)} background agent{(agents == 1 ? string.Empty : "s")} to finish";

    // The same screen with other rows where the wait line is (a narrow pane's forms of it; assembled, not captured).
    internal static string WaitingWith(string rows) =>
        "● Agent(Run sleep 200 then reply done)\n  ⎿  Backgrounded agent (↓ to manage · ctrl+o to expand)\n\n● started\n\n"
        + $"{rows}\n\n{_rule}\n❯ \n{_rule}\n"
        + "  -- INSERT -- ⏵⏵ bypass permissions on (shift+tab to cycle)\n\n  ● main\n  ◯ general-purpose  Running sleep 200 in Bash      47s · ↓ 29.9k tokens\n";

    // A turn runs while the agent does: the older wait line is still on the screen, and the row above the box is the turn's own.
    internal static string InTurn() =>
        "✻ Waiting for 1 background agent to finish\n\n❯ Run the Bash command \"sleep 40\" in the foreground, then answer only the word slept.\n\n"
        + "  Pause for 40 seconds · 11s\n  ⎿  $ sleep 40 (12s)\n     (ctrl+b twice to run in background)\n\n* Beaming… (13s · ↓ 81 tokens)\n"
        + $"  ⎿  Tip: Run /doctor prompt-audit to tune CLAUDE.md and skills for Haiku 5.5\n\n{_rule}\n❯ \n{_rule}\n"
        + "  -- INSERT -- ⏵⏵ bypass permissions on (shift+tab to cycle)\n\n  ● main\n  ◯ general-purpose  Running sleep 200 in Bash   1m 11s · ↓ 29.9k tokens\n";

    // After the /clear: the agent still runs and the record still says busy, with nothing above the box.
    internal static string Cleared() =>
        $" ▐▛███▛█   Claude Code v2.1.353\n\n{_rule}\n❯ \n{_rule}\n  -- INSERT -- ⏵⏵ bypass permissions on (shift+tab to cycle)\n\n  ● main\n  ◯ general-purpose  Running sleep 200 in Bash   2m 19s · ↓ 29.9k tokens\n";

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

    private async Task Ready(string screen)
    {
        await _world.Ready();
        _world.LaneFiles.Put(new LaneRecord("api", SessionId.From("s-old"), Agent: null, A.At(1)));
        _world.LaneSessions.Set(Pane, "s-old");
        _world.LaneSessions.SetStatus(Pane, "busy");
        _world.Panes.Put(Pane, "claude");
        _world.Panes.Show(Pane, screen);
        _world.ClaudeTranscripts.PutUsage("s-old", 487_000, A.At(30));
        _world.Digests.Put(Digest, 1200, _world.Clock.GetUtcNow().AddMinutes(-5));
    }

    private async Task<Result<LaneRecycleResponse>> Run(Action<TimeSpan>? afterWait = null) =>
        await Service(afterWait).Handle(new LaneRecycleRequest("api", Digest, DryRun: false), CancellationToken.None);

    private async Task<string> Recorded() => (await _world.LaneFiles.Record("api", CancellationToken.None)).Value!.Session!.Value.Value;

    // The /clear runs at once at a prompt, and the record stays busy after it: the agent goes on (seen on 2.1.353).
    private void ClearGoesThrough()
    {
        if (_world.Panes.Woken.Count > 0)
        {
            _world.LaneSessions.Set(Pane, "s-new");
            _world.Panes.Show(Pane, Cleared());
        }
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_lane_at_its_prompt_that_waits_for_a_background_agent_is_recycled_inside_a_minute_though_its_record_says_busy()
    {
        await Ready(Waiting());
        var start = _world.Clock.GetUtcNow();

        var result = await Run(_ => ClearGoesThrough());

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal([(Pane, "/clear"), (Pane, ContinueLine)], _world.Panes.Woken);
        Assert.Equal("s-new", await Recorded());
        Assert.True(_world.Clock.GetUtcNow() - start < TimeSpan.FromMinutes(1), $"took {_world.Clock.GetUtcNow() - start}");
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_wait_line_must_show_in_two_looks_in_a_row_before_a_key_is_typed()
    {
        await Ready(Waiting(agents: 2));
        string? boxAfterFirstLook = null;

        var result = await Run(_ =>
        {
            boxAfterFirstLook ??= _world.Panes.InputBox(Pane);   // the first wait is the one between the two looks
            ClearGoesThrough();
        });

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal(string.Empty, boxAfterFirstLook);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_lane_in_a_turn_gets_no_key_though_an_older_wait_line_is_still_on_its_screen()
    {
        await Ready(InTurn());

        var result = await Run();

        Assert.Equal(MetaErrors.RecycleRefused.Code, result.Error.Code);
        Assert.Contains("30 min", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains(Again, result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_world.Panes.Woken);
        Assert.Equal(0, _world.Panes.Enters);
        Assert.Equal("s-old", await Recorded());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_turn_that_starts_between_the_two_looks_gets_no_key()
    {
        await Ready(Waiting());

        var result = await Run(elapsed =>
        {
            if (elapsed <= TimeSpan.FromSeconds(2))
            {
                _world.Panes.Show(Pane, InTurn());   // the agent finished and its result started a turn
            }
        });

        Assert.Equal(MetaErrors.RecycleRefused.Code, result.Error.Code);
        Assert.Empty(_world.Panes.Woken);
    }

    // A wrong guess about a narrow pane's wait row costs the old wait and never a key: a row cut before "agent" is no wait.
    [Fact, Trait("Lane", "unit")]
    public async Task A_row_cut_too_short_to_be_the_wait_line_gets_no_key()
    {
        await Ready(WaitingWith("✻ Waiting for 1 backgr…"));

        var result = await Run();

        Assert.Equal(MetaErrors.RecycleRefused.Code, result.Error.Code);
        Assert.Empty(_world.Panes.Woken);
        Assert.Equal(0, _world.Panes.Enters);
    }

    // The last agent ended: the record says idle for a moment, then the "Agent ... finished" turn starts. One idle look is not a prompt yet.
    [Fact, Trait("Lane", "unit")]
    public async Task A_wait_line_followed_by_one_idle_look_gets_no_key_when_a_turn_starts_after_it()
    {
        await Ready(Waiting());

        var result = await Run(elapsed =>
        {
            if (elapsed <= TimeSpan.FromSeconds(2))
            {
                _world.LaneSessions.SetStatus(Pane, "idle");
            }
            else
            {
                _world.LaneSessions.SetStatus(Pane, "busy");
                _world.Panes.Show(Pane, InTurn());
            }
        });

        Assert.Equal(MetaErrors.RecycleRefused.Code, result.Error.Code);
        Assert.Empty(_world.Panes.Woken);
        Assert.Equal(0, _world.Panes.Enters);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_wait_line_followed_by_two_idle_looks_is_recycled()
    {
        await Ready(Waiting());

        var result = await Run(_ =>
        {
            _world.LaneSessions.SetStatus(Pane, "idle");
            ClearGoesThrough();
        });

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal("s-new", await Recorded());
    }

    // The wait and idle each need a second look, so a lane that flips between them on every look settles on neither: the 30 min limit must still end the wait.
    [Fact, Trait("Lane", "unit")]
    public async Task A_lane_that_flips_between_the_wait_and_idle_on_every_look_is_refused_at_the_limit()
    {
        await Ready(Waiting());
        var idle = false;

        var result = await Run(elapsed =>
        {
            Assert.True(elapsed < TimeSpan.FromMinutes(31), "still waiting after the 30 min limit");
            idle = !idle;
            _world.LaneSessions.SetStatus(Pane, idle ? "idle" : "busy");
        });

        Assert.Equal(MetaErrors.RecycleRefused.Code, result.Error.Code);
        Assert.Contains("two checks in a row within 30 min", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains(Again, result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_world.Panes.Woken);
        Assert.Equal(0, _world.Panes.Enters);
    }

    // The Enter is lost and the Ctrl+U after it too: /clear stays in the box, which hides nothing of the wait line above it.
    [Fact, Trait("Lane", "unit")]
    public async Task A_clear_left_in_the_input_box_times_out_after_180_s_when_the_lane_still_waits_at_its_prompt()
    {
        await Ready(Waiting());
        _world.Panes.SwallowEnters = int.MaxValue;
        _world.Panes.IgnoreClear = true;
        var start = _world.Clock.GetUtcNow();

        var result = await Run();

        Assert.True(result.IsError);
        Assert.Equal("/clear", _world.Panes.InputBox(Pane));
        Assert.True(_world.Clock.GetUtcNow() - start < TimeSpan.FromMinutes(5), $"took {_world.Clock.GetUtcNow() - start}");
        Assert.Equal("s-old", await Recorded());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_clear_that_does_not_go_through_times_out_after_180_s_when_the_lane_still_waits_at_its_prompt()
    {
        await Ready(Waiting());
        var start = _world.Clock.GetUtcNow();

        var result = await Run();   // the /clear is typed and the session id never changes

        Assert.Equal(MetaErrors.RecycleTimedOut.Code, result.Error.Code);
        Assert.True(_world.Clock.GetUtcNow() - start < TimeSpan.FromMinutes(5), $"took {_world.Clock.GetUtcNow() - start}");
        Assert.Equal("s-old", await Recorded());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_lane_routed_to_another_agent_is_refused_at_once_because_exit_would_end_its_background_agents()
    {
        await Ready(Waiting(agents: 2));
        var team = (await _world.Config.Load(CancellationToken.None)).Value;
        _ = await _world.Config.Save(team with { Routing = RoutingWorld.Cfg() with { Lanes = new Dictionary<string, LaneRoute>(StringComparer.Ordinal) { ["api"] = new("codex", "gpt-5.5") } } }, CancellationToken.None);
        var start = _world.Clock.GetUtcNow();

        var result = await Run();

        Assert.Equal(MetaErrors.RecycleRefused.Code, result.Error.Code);
        Assert.Contains("2 background agents", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains("nothing was typed", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains(Again, result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_world.Panes.Woken);
        Assert.True(_world.Clock.GetUtcNow() - start < TimeSpan.FromMinutes(1));
    }
}
