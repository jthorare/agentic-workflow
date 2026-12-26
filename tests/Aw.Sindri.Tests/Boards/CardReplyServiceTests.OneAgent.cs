using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A card never has two agents (issue 6086): a workflow step waits for the card's own agent, and the workflow starts none beside it.</summary>
public sealed partial class CardReplyServiceTests
{
    private static readonly LaunchId _step = LaunchId.From("LCH-" + new string('5', 32));

    [Fact]
    public async Task A_workflow_starts_no_agent_while_the_cards_own_agent_is_starting()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: string.Empty), Token);

        var woken = await first.Messenger.Tell(new BoardWakeAsk(WorkflowRunId.Of(WorkflowSlug.From("event-pr-ci-failed"), 1, 1), NodeId.From("wake"), "acme/app#4", "abc1234"), _card, Token);

        Assert.Equal((BoardWakeBranch.Skip, true), (woken.Value?.Branch, woken.Value?.AskAgain));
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
        w.Files.EndTurn(asked.Launch, w.Slice.Clock.GetUtcNow());
        var free = await seat.Claim();

        Assert.Equal((CardWaits.Turn, null), (busy, free));
        Assert.Equal([asked.Launch], launcher.Stops);
    }

    [Fact]
    public async Task A_turn_that_takes_too_long_is_stopped()
    {
        var (w, first, asked) = await Running();
        var launcher = new FakeLauncher();
        var seat = await StepSeat(w, first, launcher);

        _ = await seat.Claim();
        w.Slice.Clock.Advance(CardOwnAgentStop.Longest);
        var free = await seat.Claim();

        Assert.Null(free);
        Assert.Equal([asked.Launch], launcher.Stops);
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
        w.Files.EndTurn(asked.Launch, w.Slice.Clock.GetUtcNow());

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

    private static async Task<StepClaim> StepSeat(World w, Never first, FakeLauncher launcher, string mode = WorkflowRunMode.Live, bool onCard = true)
    {
        var runs = new InMemoryWorkflowRunStore(w.Slice.Clock);
        var trigger = onCard ? """{"kind":"board_binding","payload":{"cardId":"crd-1"}}""" : """{"kind":"manual"}""";
        var run = new WorkflowRun(WorkflowRunId.Of(WorkflowSlug.From("stage-in-review"), 1, 1), WorkflowId.From("WF-00000000000000000000000000000003"), 1, trigger,
            WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, w.Slice.Clock.GetUtcNow(), EndedAt: null, Mode: mode);
        var kept = (await runs.Insert(run, Token)).Value;
        var stop = new CardOwnAgentStop(first.Proof, w.Wakes, w.Files, launcher, new CardStepWaits());
        var seat = new CardStepSeat(runs, new FakeCardAutomationGate(), first.Cards, first.Own, stop);
        return new StepClaim(seat, kept.Id);
    }

    private sealed record StepClaim(CardStepSeat Seat, WorkflowRunId Run)
    {
        internal async Task<string?> Claim()
        {
            var claimed = await Seat.Claim(Run, _step, Token);
            Assert.True(claimed.IsSuccess, claimed.IsError ? claimed.Error.Message : null);
            return claimed.Value;
        }
    }
}
