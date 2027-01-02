using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A run that the card's own agent asked for works under that agent's seat: the workflows are its tools (issue 6774).</summary>
public sealed partial class CardReplyServiceTests
{
    private static readonly LaunchId _second = LaunchId.From("LCH-" + new string('6', 32));

    // the id of the first run StepSeat keeps
    private const string AskingRun = "stage-in-review@1:1";

    private static LaunchRow OfRun(LaunchRow row) => OfStep(row) with { Step = new LaunchStep { Run = AskingRun } };

    private static string Asked(LaunchId by) => $$$"""{"kind":"manual","payload":{"cardId":"crd-1"},"sindriAskedBy":"{{{by.Value}}}"}""";

    [Fact]
    public async Task A_step_of_the_agents_own_run_starts_while_the_agent_works_and_never_stops_it()
    {
        var (w, first, asked) = await Running();
        var launcher = new FakeLauncher();
        var seat = await StepSeat(w, first, launcher, trigger: Asked(asked.Launch));

        var working = await seat.Claim();
        _ = first.Waker();   // a new process
        var after = await seat.Claim();

        Assert.Null(working);
        Assert.Null(after);
        Assert.Empty(launcher.Stops);
        Assert.Null((await first.Holder.Coming(_card, Token)).Value);
    }

    [Fact]
    public async Task The_steps_of_the_agents_own_run_take_turns_and_another_run_still_waits()
    {
        var (w, first, asked) = await Running();
        var launcher = new FakeLauncher();
        var own = await StepSeat(w, first, launcher, trigger: Asked(asked.Launch));
        var person = await StepSeat(w, first, launcher, sequence: 2);

        var left = await own.Claim();
        var right = await own.Claim(_second);
        var other = await person.Claim(_second);

        Assert.Null(left);
        Assert.Equal(CardWaits.OtherStep(step: null), right);
        Assert.Equal(CardWaits.Other("stage-in-review"), other);
        Assert.Empty(launcher.Stops);
    }

    [Fact]
    public async Task A_run_asked_for_by_an_agent_that_has_ended_takes_the_seat_like_any_other()
    {
        var (w, first, asked) = await Running();
        var seat = await StepSeat(w, first, new FakeLauncher(), trigger: Asked(asked.Launch));
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });

        var claimed = await seat.Claim();

        Assert.Null(claimed);
        Assert.Equal(_step, (await first.Holder.Coming(_card, Token)).Value);
    }

    [Fact]
    public async Task A_message_while_the_agents_own_run_works_goes_to_the_agent_and_not_to_the_step()
    {
        var (w, first, asked) = await Running();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        first.Cards.Actor = "service:boards";
        _ = await first.Cards.Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(asked.Launch)), Token);
        first.Views.Runs.Add(new WorkflowRunRow(WorkflowRunId.From(AskingRun), WorkflowId.From("WF-00000000000000000000000000000003"), 1,
            Asked(asked.Launch), "running", Error: null, w.Slice.Clock.GetUtcNow(), EndedAt: null, LastNodeId: null, ItemId: null, Sequence: 1));
        first.Views.Launches.Add(OfRun(Running(asked) with { SessionId = SessionId.From(Third) }));

        var told = await first.Waker().Handle(Wake(Second, text: Typed), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal(asked.Launch.Value, told.Value.Launch);
    }

    [Fact]
    public async Task A_step_never_stops_an_agent_that_is_not_live_while_its_session_still_works()
    {
        var (w, first, asked) = await Running();
        var launcher = new FakeLauncher();
        var seat = await StepSeat(w, first, launcher);
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Lost) with { Id = asked.Launch, Item = asked.Item });
        first.Snapshot.Publish(new SessionSnapshot(
            [new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From(EndedConversation)), 4, 1, SessionState.Running, StateSource.None, w.Slice.Clock.GetUtcNow()) { LaunchId = asked.Launch }],
            [], [], w.Slice.Clock.GetUtcNow()));

        var claimed = await seat.Claim();

        Assert.Equal(CardWaits.Turn, claimed);
        Assert.Empty(launcher.Stops);
    }

    [Theory]
    [InlineData("tmux", CardWaits.Unknown)]   // the source that would have shown it was not read
    [InlineData("claude-records", CardWaits.Unknown)]   // a Claude process without a terminal is listed only with its record
    [InlineData("launcher.json", null)]   // a problem that lasts and hides no session
    [InlineData(null, null)]
    public async Task An_agent_that_is_not_live_is_gone_only_when_the_scan_could_have_shown_it(string? source, string? waits)
    {
        var (w, first, asked) = await Running();
        var seat = await StepSeat(w, first, new FakeLauncher());
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Idle) with { Id = asked.Launch, Item = asked.Item });
        first.Snapshot.Publish(new SessionSnapshot(
            [], [], source is null ? [] : [new SessionProblem(source, SindriErrors.SessionSourceFailed.Code, "not read")], w.Slice.Clock.GetUtcNow()));

        var claimed = await seat.Claim();

        Assert.Equal(waits, claimed);
    }

    [Fact]
    public async Task A_scan_from_before_the_agent_ended_does_not_show_that_it_is_gone()
    {
        var (w, first, asked) = await Running();
        var launcher = new FakeLauncher();
        var seat = await StepSeat(w, first, launcher);
        first.Snapshot.Publish(new SessionSnapshot([], [], [], w.Slice.Clock.GetUtcNow()));
        w.Slice.Clock.Advance(TimeSpan.FromSeconds(10));
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Idle) with { Id = asked.Launch, Item = asked.Item, Ended = new LaunchEnd(SessionEndReason.Idle, ExitCode: 0, w.Slice.Clock.GetUtcNow()) });

        var claimed = await seat.Claim();

        Assert.Equal(CardWaits.Unknown, claimed);
        Assert.Empty(launcher.Stops);
    }
}
