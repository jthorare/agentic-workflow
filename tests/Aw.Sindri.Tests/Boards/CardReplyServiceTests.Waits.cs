using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Boards;

/// <summary>When a step that waits for a card's agent keeps on waiting (issue 6086).</summary>
public sealed partial class CardReplyServiceTests
{
    [Fact]
    public async Task A_text_typed_to_the_agent_keeps_it_for_minutes_while_its_turn_has_not_begun()
    {
        var (w, first, asked) = await Running();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var launcher = new FakeLauncher();
        var seat = await StepSeat(w, first, launcher);
        Rest(w, first, asked.Launch);
        _ = await first.Waker().Handle(Wake(Second, text: Typed), Token);
        w.Slice.Clock.Advance(TimeSpan.FromMinutes(6));
        Scanned(w, first, asked.Launch, attached: 0);

        var claimed = await seat.Claim();

        Assert.Equal(CardWaits.Turn, claimed);
        Assert.Empty(launcher.Stops);
    }

    [Fact]
    public async Task An_agent_with_a_terminal_open_on_it_is_not_stopped()
    {
        var (w, first, asked) = await Running();
        var launcher = new FakeLauncher();
        var seat = await StepSeat(w, first, launcher);
        Rest(w, first, asked.Launch);
        Scanned(w, first, asked.Launch, attached: 1);

        var claimed = await seat.Claim();

        Assert.Equal("Waiting for the card's agent: a terminal is open on it.", claimed);
        Assert.Empty(launcher.Stops);
    }

    [Fact]
    public async Task A_step_on_a_card_that_was_set_hands_off_starts_nothing()
    {
        var (w, first, asked) = await Running();
        var launcher = new FakeLauncher();
        var seat = await StepSeat(w, first, launcher);
        Rest(w, first, asked.Launch);
        first.HandOff();

        var claimed = await seat.Claim();

        Assert.Equal("Waiting for the card's agent: the card is hands-off.", claimed);
        Assert.Empty(launcher.Stops);
    }

    [Fact]
    public async Task A_step_of_another_run_sees_after_a_restart_the_agent_that_was_starting()
    {
        var (w, first, asked) = await Running();
        var one = await StepSeat(w, first, new FakeLauncher());
        var two = await StepSeat(w, first, new FakeLauncher(), sequence: 2);
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Running(asked) with { Id = _step, Step = new LaunchStep { Run = one.Run.Value }, State = LaunchState.Requested, RequestedAt = w.Slice.Clock.GetUtcNow() });
        _ = first.Waker();   // a new process: the seat that was taken is gone

        var claimed = await two.Claim(LaunchId.From("LCH-" + new string('6', 32)));

        Assert.Equal("Waiting for the card's agent of the workflow 'stage-in-review' to finish.", claimed);
    }

    [Theory]
    [InlineData("parentRun")]
    [InlineData("launchRun")]
    public async Task A_called_runs_step_does_not_wait_for_the_run_that_called_it(string field)
    {
        var (w, first, asked) = await Running();
        var caller = await StepSeat(w, first, new FakeLauncher());
        var called = await StepSeat(w, first, new FakeLauncher(), sequence: 2,
            trigger: $$"""{"kind":"workflow_call","payload":{"cardId":"crd-1"},"{{field}}":"{{caller.Run.Value}}"}""");
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Running(asked) with { State = LaunchState.Failed });
        first.Views.Launches.Add(OfStep(Running(asked)) with { Step = new LaunchStep { Run = caller.Run.Value } });

        var claimed = await called.Claim();

        Assert.Null(claimed);
    }

    [Fact]
    public async Task Text_typed_in_Sindris_terminal_and_not_sent_keeps_the_agent_for_ten_minutes()
    {
        var (w, first, asked) = await Running();
        var launcher = new FakeLauncher();
        var input = new TerminalInputTimes(w.Slice.Clock);
        var seat = await StepSeat(w, first, launcher, input: input);
        Rest(w, first, asked.Launch);
        input.Typed(first.Snapshot.Current!.Sessions[0].Ref);
        w.Slice.Clock.Advance(TimeSpan.FromMinutes(9));
        Scanned(w, first, asked.Launch, attached: 0);

        var within = await seat.Claim();
        w.Slice.Clock.Advance(TimeSpan.FromMinutes(2));
        Scanned(w, first, asked.Launch, attached: 0);
        var after = await seat.Claim();

        Assert.Equal((CardWaits.Unsent, null), (within, after));
        _ = Assert.Single(launcher.Stops);
    }

    [Fact]
    public async Task Text_typed_in_a_terminal_opened_by_the_launchs_session_name_keeps_the_agent()
    {
        var (w, first, asked) = await Running();
        var input = new TerminalInputTimes(w.Slice.Clock);
        var seat = await StepSeat(w, first, new FakeLauncher(), input: input);
        Rest(w, first, asked.Launch);
        input.Typed(new SessionRef(AgentId.From("claude-code"), SessionId.From(LaunchSessionName.For(asked.Launch))));

        var claimed = await seat.Claim();

        Assert.Equal(CardWaits.Unsent, claimed);
    }

    [Fact]
    public async Task A_step_says_that_Sindri_cant_tell_whether_the_agent_works()
    {
        var (w, first, _) = await Running();
        var seat = await StepSeat(w, first, new FakeLauncher());

        var claimed = await seat.Claim();

        Assert.Equal(CardWaits.Unknown, claimed);
    }

    [Fact]
    public async Task A_run_two_calls_down_does_not_wait_for_the_run_at_the_top()
    {
        var (w, first, asked) = await Running();
        var top = await StepSeat(w, first, new FakeLauncher());
        var middle = await StepSeat(w, first, new FakeLauncher(), sequence: 2,
            trigger: $$"""{"kind":"workflow_call","payload":{"cardId":"crd-1"},"parentRun":"{{top.Run.Value}}"}""");
        var bottom = await StepSeat(w, first, new FakeLauncher(), sequence: 3,
            trigger: $$"""{"kind":"manual","payload":{"cardId":"crd-1"},"launchRun":"{{middle.Run.Value}}"}""");
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Running(asked) with { State = LaunchState.Failed });
        first.Views.Launches.Add(OfStep(Running(asked)) with { Step = new LaunchStep { Run = top.Run.Value } });

        var claimed = await bottom.Claim(LaunchId.From("LCH-" + new string('6', 32)));

        Assert.Null(claimed);
    }

    [Theory]
    [InlineData(9, CardWaits.Unknown)]
    [InlineData(11, null)]
    public async Task An_agent_that_never_had_a_turn_rests_ten_minutes_after_its_start(int minutes, string? waits)
    {
        var (w, first, asked) = await Running();
        var seat = await StepSeat(w, first, new FakeLauncher());
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Running(asked) with { RequestedAt = w.Slice.Clock.GetUtcNow() });
        w.Slice.Clock.Advance(TimeSpan.FromMinutes(minutes));
        Scanned(w, first, asked.Launch, attached: 0);

        var claimed = await seat.Claim();

        Assert.Equal(waits, claimed);
    }

    [Fact]
    public async Task A_terminal_that_is_open_and_not_typed_in_for_half_an_hour_holds_nothing()
    {
        var (w, first, asked) = await Running();
        var seat = await StepSeat(w, first, new FakeLauncher());
        Rest(w, first, asked.Launch);
        w.Slice.Clock.Advance(TimeSpan.FromMinutes(31));
        Scanned(w, first, asked.Launch, attached: 1);

        var claimed = await seat.Claim();

        Assert.Null(claimed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Two_steps_of_one_run_have_one_seat(bool onRecord)
    {
        var (w, first, asked) = await Running();
        var seat = await StepSeat(w, first, new FakeLauncher());
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Running(asked) with { State = LaunchState.Failed });
        _ = await seat.Claim();
        if (onRecord)
        {
            first.Views.Launches.Add(OfStep(Running(asked)) with { Step = new LaunchStep { Run = seat.Run.Value, Node = "build" } });
        }

        var second = await seat.Claim(LaunchId.From("LCH-" + new string('6', 32)));

        Assert.Equal(CardWaits.OtherStep(onRecord ? "build" : null), second);
    }

    [Fact]
    public async Task Two_steps_of_one_run_side_by_side_both_get_the_seat_one_after_the_other()
    {
        var (w, first, asked) = await Running();
        var seat = await StepSeat(w, first, new FakeLauncher());
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Running(asked) with { State = LaunchState.Failed });
        var other = LaunchId.From("LCH-" + new string('6', 32));
        var one = await seat.Claim();
        var waits = await seat.Claim(other);
        first.Views.Launches.Add(OfStep(Running(asked)) with { Step = new LaunchStep { Run = seat.Run.Value, Node = "build" }, State = LaunchState.Failed });

        var then = await seat.Claim(other);

        Assert.Equal((null, CardWaits.OtherStep(step: null), null), (one, waits, then));
    }

    private static void Scanned(World w, Never first, LaunchId launch, int attached) => first.Snapshot.Publish(new SessionSnapshot(
        [new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From(EndedConversation)), 4, 1, SessionState.Idle, StateSource.None, w.Slice.Clock.GetUtcNow())
            { LaunchId = launch, Host = new HostInfo("tmux", "tmux") { Tmux = new TmuxFacts(Socket: null, "default", "s", "%1") { AttachedClients = attached } } }],
        [], [], w.Slice.Clock.GetUtcNow()));
}
