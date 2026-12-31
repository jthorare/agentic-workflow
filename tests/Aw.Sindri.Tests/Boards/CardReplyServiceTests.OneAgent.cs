using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Infrastructure.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A card never has two agents (issue 6086): a workflow step waits for the card's own agent, and the workflow starts none beside it.</summary>
public sealed partial class CardReplyServiceTests
{
    private static readonly LaunchId _step = LaunchId.From("LCH-" + new string('5', 32));

    [Fact]
    public async Task A_workflows_message_waits_for_the_cards_agent_that_is_still_starting()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: string.Empty), Token);

        var woken = await first.Messenger.Tell(new BoardWakeAsk(WorkflowRunId.Of(WorkflowSlug.From("event-pr-ci-failed"), 1, 1), NodeId.From("wake"), "acme/app#4", "abc1234"), _card, Token);

        var asked = Assert.Single(await Requests(w));
        var kept = Assert.Single((await w.Wakes.Open(_card, Token)).Value, static m => m.Payload.Length > 0);
        Assert.Equal((BoardWakeBranch.Told, asked.Launch.Value), (woken.Value?.Branch, kept.Launch));
    }

    [Fact]
    public async Task A_step_waits_while_the_cards_agent_is_starting()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: string.Empty), Token);
        var seat = await StepSeat(w, first, new FakeLauncher());

        var claimed = await seat.Claim();

        Assert.Equal(CardWaits.Starting, claimed);
    }

    [Fact]
    public async Task A_step_waits_for_the_end_of_the_turn_and_then_takes_the_seat()
    {
        var (w, first, asked) = await Running();
        var launcher = new FakeLauncher();
        var seat = await StepSeat(w, first, launcher);

        var busy = await seat.Claim();
        Rest(w, first, asked.Launch);
        var free = await seat.Claim();

        Assert.Equal((CardWaits.Unknown, null), (busy, free));
        Assert.Equal([asked.Launch], launcher.Stops);
        Assert.Equal(1, await w.Count(EventTypes.BoardCardAgentStopped));
    }

    [Fact]
    public async Task A_turn_is_never_cut_short()
    {
        var (w, first, _) = await Running();
        var launcher = new FakeLauncher();
        var seat = await StepSeat(w, first, launcher);

        _ = await seat.Claim();
        w.Slice.Clock.Advance(TimeSpan.FromHours(2));
        var still = await seat.Claim();

        Assert.Equal(CardWaits.Unknown, still);
        Assert.Empty(launcher.Stops);
    }

    [Theory]
    [InlineData("asks", CardWaits.Asking)]
    [InlineData("background", CardWaits.Background)]
    [InlineData("typed", CardWaits.Typing)]
    [InlineData("message", CardWaits.Text)]
    [InlineData("tool", CardWaits.Turn)]
    [InlineData("unscanned", CardWaits.Unknown)]
    public async Task An_ended_turn_is_not_enough_to_stop_the_agent(string what, string waits)
    {
        var (w, first, asked) = await Running();
        var launcher = new FakeLauncher();
        var seat = await StepSeat(w, first, launcher);
        Rest(w, first, asked.Launch);
        switch (what)
        {
            case "asks": w.Files.MarkOwnerWaiting(asked.Launch, waiting: true); break;
            case "background": w.Files.SetBackgroundRunning(asked.Launch, running: true); break;
            case "typed": w.Files.Prompt(asked.Launch, w.Slice.Clock.GetUtcNow()); w.Files.EndTurn(asked.Launch, w.Slice.Clock.GetUtcNow()); break;
            case "message": await w.Keep(Second, asked.Launch); break;
            case "tool": w.Files.SetToolRunning(asked.Launch, running: true); break;
            default: first.Scan(there: null); break;
        }

        var claimed = await seat.Claim();

        Assert.Equal(waits, claimed);
        Assert.Empty(launcher.Stops);
    }

    [Theory]
    [InlineData("")]
    [InlineData(Typed)]
    public async Task The_owner_reaches_the_cards_agent_while_a_step_waits_for_it(string text)
    {
        var (w, first, asked) = await Running();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var launcher = new FakeLauncher();
        var seat = await StepSeat(w, first, launcher);
        _ = await seat.Claim();

        var told = await first.Waker().Handle(Wake(Second, text: text), Token);
        Rest(w, first, asked.Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        _ = Assert.Single(await Requests(w));
        Assert.Equal(text.Length > 0 ? [text] : [], w.Terminal.Sent);
    }

    [Theory]
    [InlineData("")]
    [InlineData(Typed)]
    public async Task The_owner_reaches_the_steps_agent_that_has_just_taken_the_seat(string text)
    {
        var (w, first, asked) = await Running();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var seat = await StepSeat(w, first, new FakeLauncher());
        Rest(w, first, asked.Launch);
        Assert.Null(await seat.Claim());

        var told = await first.Waker().Handle(Wake(Second, text: text), Token);
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        first.Views.Launches.Add(OfStep(Ended(SessionEndReason.Exit) with { Ended = null, SessionId = SessionId.From(Third) }));
        _ = await first.Cards.Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(_step)), Token);
        _ = w.Files.Reporting.Add(_step);
        w.Files.EndTurn(_step, w.Slice.Clock.GetUtcNow());
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal(_step.Value, told.Value.Launch);
        _ = Assert.Single(await Requests(w));
        Assert.Equal(text.Length > 0 ? [text] : [], w.Terminal.Sent);
    }

    [Fact]
    public async Task Two_runs_on_one_card_that_ask_at_once_get_one_seat()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = first.Waker();
        var one = await StepSeat(w, first, new FakeLauncher());
        var two = await StepSeat(w, first, new FakeLauncher(), sequence: 2);

        var claims = await Task.WhenAll(one.Claim(), two.Claim());
        var same = await one.Claim();

        Assert.Equal([null, CardWaits.Other("stage-in-review")], claims);
        Assert.Null(same);   // the launch that has the seat asks again
    }

    [Fact]
    public async Task An_agent_whose_terminal_a_person_holds_is_not_stopped()
    {
        var (w, first, asked) = await Running();
        var launcher = new FakeLauncher();
        var seat = await StepSeat(w, first, launcher);
        w.Files.MarkTakenOver(asked.Launch, taken: true);
        w.Files.EndTurn(asked.Launch, w.Slice.Clock.GetUtcNow());

        var claimed = await seat.Claim();

        Assert.Equal(CardWaits.Held, claimed);
        Assert.Empty(launcher.Stops);
    }

    [Fact]
    public async Task A_step_waits_when_the_agent_does_not_stop()
    {
        var (w, first, asked) = await Running();
        var seat = await StepSeat(w, first, new FakeLauncher { StopError = SindriErrors.SessionSourceFailed.With("tmux is gone") });
        Rest(w, first, asked.Launch);

        var claimed = await seat.Claim();

        Assert.Equal(CardWaits.Stopping, claimed);
    }

    [Fact]
    public async Task A_session_a_person_opened_and_linked_is_left_alone()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = first.Waker();
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Ended = null });
        _ = await first.Cards.Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(_launch)), Token);
        var launcher = new FakeLauncher();
        var seat = await StepSeat(w, first, launcher);

        var claimed = await seat.Claim();

        Assert.Null(claimed);
        Assert.Empty(launcher.Stops);
    }

    [Theory]
    [InlineData(WorkflowRunMode.Test, true)]
    [InlineData(WorkflowRunMode.Live, false)]
    public async Task A_run_that_is_not_on_a_card_never_waits(string mode, bool onCard)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: string.Empty), Token);
        var seat = await StepSeat(w, first, new FakeLauncher(), mode, onCard);

        var claimed = await seat.Claim();

        Assert.Null(claimed);
    }

    [Fact]
    public async Task The_cards_own_conversation_goes_on_after_a_steps_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        first.Views.Launches.Add(OfStep(Ended(SessionEndReason.Exit) with { SessionId = SessionId.From(Third) }));
        _ = await first.Cards.Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(_step)), Token);

        var told = await waker.Handle(Wake(Second, text: Typed), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal("resumed", told.Value.Outcome);
        Assert.Equal(asked.Launch, (await Requests(w))[^1].Resumes);
    }

    [Fact]
    public async Task A_text_of_a_failed_start_is_typed_to_the_steps_agent_that_comes_next()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: Typed), Token);
        first.Views.Launches.Add(Failed(Assert.Single(await Requests(w))));
        first.Views.Launches.Add(OfStep(Ended(SessionEndReason.Exit) with { Ended = null, SessionId = SessionId.From(Third) }));
        _ = await first.Cards.Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(_step)), Token);
        _ = w.Files.Reporting.Add(_step);
        w.Files.EndTurn(_step, w.Slice.Clock.GetUtcNow());

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal([Typed], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_message_refused_too_often_holds_back_neither_the_next_one_nor_the_idle_sweep()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First, _launch);
        for (var i = 0; i < CardWake.MaxTries; i++)
        {
            _ = await w.Wakes.Take(_card, ownerOnly: false, Token);
            _ = await w.Wakes.Requeue(First, Token);
        }

        var waits = await new CardWakeMessages(w.Wakes, new CardWakeTurns(w.Slice.Clock)).Waiting(_launch, Token);
        await w.Keep(Second, _launch);
        w.EndTurn();
        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);

        Assert.False(waits);
        Assert.Equal([Line], w.Terminal.Sent);
        Assert.Equal((CardWakeState.Waiting, Line), ((await w.Wakes.Find(First, Token)).Value!.State, (await w.Wakes.Find(First, Token)).Value!.Payload));
    }

    // why: the other direction of the open run: the return was decided and its launch is only asked for, so no row says that an agent is on its way
    [Fact]
    public async Task A_step_waits_while_the_return_of_the_cards_agent_is_only_asked_for()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        await w.Keep(Second, asked.Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        var launcher = new FakeLauncher();
        var seat = await StepSeat(w, first, launcher);

        var claimed = await seat.Claim();

        Assert.Equal(asked.Launch, (await Requests(w))[^1].Resumes);
        Assert.Equal(CardWaits.Starting, claimed);
        Assert.Empty(launcher.Stops);
    }

    private static LaunchRow OfStep(LaunchRow row) => row with { Id = _step, Step = new LaunchStep { Run = "stage-in-review-v1-1" }, Sequence = 2 };

    // a card whose own agent runs, in the middle of its first turn
    private async Task<(World World, Never First, ItemOpenRequested Asked)> Running()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Running(asked));
        _ = w.Files.Reporting.Add(asked.Launch);
        return (w, first, asked);
    }

    // why: what was typed is only in memory, so after a restart nobody can tell, and the step waits out the quiet time, then goes
    [Theory]
    [InlineData(0, CardWaits.Unsent, 10)]
    [InlineData(1, CardWaits.Held, 30)]
    public async Task A_step_waits_out_the_quiet_time_after_a_restart_and_then_goes(int attached, string waits, int minutes)
    {
        var (w, first, asked) = await Running();
        var seat = await StepSeat(w, first, new FakeLauncher(), input: new TerminalInputTimes(w.Slice.Clock));
        Rest(w, first, asked.Launch);
        Watched(w, first, attached);
        var early = await seat.Claim();

        w.Slice.Clock.Advance(TimeSpan.FromMinutes(minutes));
        Watched(w, first, attached);
        var late = await seat.Claim();

        Assert.Equal((waits, null), (early, late));
    }

    // a fresh scan of the same agent, with this many terminals attached
    private static void Watched(World w, Never first, int attached)
    {
        var seen = first.Snapshot.Current!.Sessions[0] with
        {
            Host = new HostInfo("tmux", "tmux") { Tmux = new TmuxFacts(Socket: null, "default", "s", "%1") { AttachedClients = attached } },
        };
        first.Snapshot.Publish(new SessionSnapshot([seen], [], [], w.Slice.Clock.GetUtcNow()));
    }

    // the turn ended and a fresh scan sees the agent idle
    private static void Rest(World w, Never first, LaunchId launch)
    {
        w.Slice.Clock.Advance(TimeSpan.FromMinutes(6));
        w.Files.EndTurn(launch, w.Slice.Clock.GetUtcNow());
        first.Snapshot.Publish(new SessionSnapshot(
            [new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From(EndedConversation)), 4, 1, SessionState.Idle, StateSource.None, w.Slice.Clock.GetUtcNow()) { LaunchId = launch }],
            [], [], w.Slice.Clock.GetUtcNow()));
    }

    private static async Task<StepClaim> StepSeat(World w, Never first, FakeLauncher launcher, string mode = WorkflowRunMode.Live, bool onCard = true, int sequence = 1, string? trigger = null, TerminalInputTimes? input = null)
    {
        var runs = first.WorkflowRuns;
        trigger ??= onCard ? """{"kind":"board_binding","payload":{"cardId":"crd-1"}}""" : """{"kind":"manual"}""";
        var run = new WorkflowRun(WorkflowRunId.Of(WorkflowSlug.From("stage-in-review"), 1, sequence), WorkflowId.From("WF-00000000000000000000000000000003"), 1, trigger,
            WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, w.Slice.Clock.GetUtcNow(), EndedAt: null, Mode: mode);
        var kept = (await runs.Insert(run, Token)).Value;
        var rest = new CardAgentRest(first.Proof, w.Wakes, w.Files, first.Snapshot, new CardWakeMessages(w.Wakes, first.Turns!), input ?? new TerminalInputTimes(new FakeTimeProvider(w.Slice.Clock.GetUtcNow() - TimeSpan.FromHours(1))));   // nobody typed, and no restart just now
        var stop = new CardOwnAgentStop(first.Proof, rest, launcher, new Host.Boards.BoardWakeHistoryAdapter(new Infrastructure.Ledger.CardWakeHistory(w.Ledger, w.Slice.Events, new PassThroughScrubber(), w.Slice.Held)));
        var seat = new CardStepSeat(runs, first.Gate, first.Cards, first.Own, stop, first.Holder);
        return new StepClaim(seat, kept.Id);
    }

    private sealed record StepClaim(CardStepSeat Seat, WorkflowRunId Run)
    {
        internal async Task<string?> Claim(LaunchId? step = null)
        {
            var claimed = await Seat.Claim(Run, step ?? _step, Token);
            Assert.True(claimed.IsSuccess, claimed.IsError ? claimed.Error.Message : null);
            return claimed.Value;
        }
    }
}
