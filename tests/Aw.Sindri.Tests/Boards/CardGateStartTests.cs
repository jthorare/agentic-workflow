using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Starts of card-bound runs through the real run starter and the real per-card lock (boards spec REQ-9; BoardConcurrencyFixed.tla, where a start is BabysitCheck and
/// BabysitLaunch and the lock is cardLock). The check, the admit and the launch are one step per card.
/// </summary>
public sealed class CardGateStartTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>TypeOK: cardLock has one holder. The second start is not even admitted while the first is inside its launch.</summary>
    [Fact, Trait("Lane", "unit")]
    public async Task Two_starts_racing_on_one_card_run_one_after_the_other_and_another_card_is_not_held_up()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        var other = await rig.Card("b");
        var (entered, release) = rig.Launcher.PauseNext();

        var first = rig.Fire(card, 1).AsTask();
        await entered;   // the first start holds the card's lock, inside its launch
        var second = rig.Fire(card, 2).AsTask();
        var elsewhere = await rig.Fire(other, 3);
        var admittedEarly = (await rig.Runs.Get(CardGateRig.Run(2), Token)).IsSuccess;
        var waited = !second.IsCompleted;
        release();
        var one = await first;
        var two = await second;

        Assert.True(waited);
        Assert.False(admittedEarly);
        Assert.Equal((GraphStartKind.Started, GraphStartKind.Started, GraphStartKind.Started), (one.Value.Kind, two.Value.Kind, elsewhere.Value.Kind));
        Assert.Equal([CardGateRig.Run(1), CardGateRig.Run(3), CardGateRig.Run(2)], rig.Launcher.Launched.Select(static r => r.Id));
    }

    /// <summary>NoBabysitterLaunchWhenHandsOff: hands-off on waits for the start in flight, then cancels its run; no launch ever happens with the flag on.</summary>
    [Fact, Trait("Lane", "unit")]
    public async Task Hands_off_racing_a_start_lands_after_it_cancels_its_run_and_refuses_the_next()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        var flagsAtLaunch = new List<bool>();
        rig.Launcher.Probe = async _ => flagsAtLaunch.Add((await rig.Row(card)).HandsOff);
        using var human = rig.H.Boards.Human();
        var (entered, release) = rig.Launcher.PauseNext();

        var start = rig.Fire(card, 1).AsTask();
        await entered;
        var handsOff = rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: true), Token).AsTask();
        var waited = !handsOff.IsCompleted;
        var flagWhileStarting = (await rig.Row(card)).HandsOff;
        release();
        var started = await start;
        var off = await handsOff;
        var late = await rig.Fire(card, 2);

        Assert.True(waited);
        Assert.False(flagWhileStarting);
        Assert.Equal(GraphStartKind.Started, started.Value.Kind);
        Assert.True(off.Value.Card.HandsOff);
        Assert.Equal([CardGateRig.Run(1)], off.Value.Cancelled);
        Assert.Equal([CardGateRig.Run(1)], rig.Canceller.Cancelled);
        Assert.Equal(SindriErrors.CardHandsOff.Code, late.Error.Code);
        Assert.Equal("SND-BOARD-003", late.Error.Code);
        Assert.Equal(SindriErrors.GraphRunNotFound.Code, (await rig.Runs.Get(CardGateRig.Run(2), Token)).Error.Code);   // the refused start recorded nothing
        Assert.Equal([false], flagsAtLaunch);   // the one launch happened with the flag off
    }

    /// <summary>NoBabysitterLaunchWhenHandsOff, after the owner puts the card back: off, then a start runs.</summary>
    [Fact, Trait("Lane", "unit")]
    public async Task Hands_off_off_lets_the_next_start_run()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        using var human = rig.H.Boards.Human();

        var on = await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: true), Token);
        var refused = await rig.Fire(card, 1);
        var back = await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: false), Token);
        var started = await rig.Fire(card, 1);

        Assert.Equal((true, 2L, true), (on.Value.Card.HandsOff, on.Value.Card.Version, on.Value.Changed));
        Assert.Equal(SindriErrors.CardHandsOff.Code, refused.Error.Code);
        Assert.Equal((false, 3L, true), (back.Value.Card.HandsOff, back.Value.Card.Version, back.Value.Changed));
        Assert.Empty(back.Value.Cancelled);
        Assert.Equal(GraphStartKind.Started, started.Value.Kind);
        Assert.Equal(CardGateRig.Run(1), Assert.Single(rig.Launcher.Launched).Id);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_bound_to_no_card_starts_unchecked_and_one_bound_to_an_unknown_card_is_refused()
    {
        var rig = await CardGateRig.Start();

        var free = await rig.Fire(card: null, 1);
        var unknown = await rig.Fire(BoardCardId.From("crd_nobody_made"), 2);

        Assert.Equal(GraphStartKind.Started, free.Value.Kind);
        Assert.Equal(SindriErrors.CardNotFound.Code, unknown.Error.Code);
        Assert.Equal(CardGateRig.Run(1), Assert.Single(rig.Launcher.Launched).Id);
    }

    /// <summary>NoBabysitterLaunchWhenHandsOff across a restart: the lock is memory and is gone, the flag is a ledger event and still refuses.</summary>
    [Fact, Trait("Lane", "unit")]
    public async Task After_a_restart_a_hands_off_card_still_refuses_a_start_and_the_sweep_cancels_the_run_a_failed_cancel_left()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        _ = (await rig.Fire(card, 1)).Value;
        rig.Canceller.Fail = SindriErrors.EngineUnavailable.With("temporal is down");
        using (rig.H.Boards.Human())
        {
            var on = await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: true), Token);
            Assert.Equal((true, CardGateRig.Run(1), SindriErrors.EngineUnavailable.Code), (on.Value.Card.HandsOff, Assert.Single(on.Value.StillRunning).Run, on.Value.StillRunning[0].Code));
        }

        await rig.H.Rebuild();   // a restart: the views are folded again from the ledger
        rig.Restart();           // and the lock and the starter are new
        rig.Canceller.Fail = null;
        var refused = await rig.Fire(card, 2);
        var swept = await rig.Sweep().Run(Token);
        var again = await rig.Sweep().Run(Token);

        Assert.Equal(SindriErrors.CardHandsOff.Code, refused.Error.Code);
        Assert.Equal((1, 0), swept.Value);
        Assert.Equal([CardGateRig.Run(1), CardGateRig.Run(1)], rig.Canceller.Cancelled);
        Assert.Equal(1, again.Value.Cancelled);   // the fake canceller ends no run, so the row is still in flight and the pass asks again: a cancel is safe to repeat
        Assert.Equal(CardGateRig.Run(1), Assert.Single(rig.Launcher.Launched).Id);
    }

    /// <summary>NoBabysitterLaunchWhenHandsOff for a queued run: its turn came after hands-off, with its cancel lost, so it ends cancelled and the next card's run gets the turn.</summary>
    [Fact, Trait("Lane", "unit")]
    public async Task A_queued_run_whose_turn_comes_while_its_card_is_hands_off_ends_cancelled_and_the_next_one_starts()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        var other = await rig.Card("b");
        var mine = await rig.Queued(card, 1);
        var next = await rig.Queued(other, 2);
        _ = (await rig.H.Cards().SetHandsOff(new BoardCardFlagging(card, HandsOff: true), Token)).Value;   // the flag alone: the cancel of the queued run never arrived

        var advanced = await rig.Starter.StartNextQueued(CardGateRig.Workflow, Token);

        Assert.Equal(next, advanced.Value);
        Assert.Equal(next, Assert.Single(rig.Launcher.Launched).Id);
        var refused = (await rig.Runs.Get(mine, Token)).Value;
        Assert.Equal(WorkflowRunStatus.Cancelled, refused.Status);
        Assert.StartsWith("SND-BOARD-003", refused.Error, StringComparison.Ordinal);
        Assert.Equal(1, rig.H.Count(EventTypes.WorkflowRunCancelled));
    }

    /// <summary>TypeOK: cardLock is free again before the next queued run asks for it, so a failed launch can hand the turn to a run of the same card.</summary>
    [Fact, Trait("Lane", "unit")]
    public async Task A_failed_launch_hands_the_turn_to_a_queued_run_of_the_same_card()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        var (entered, release) = rig.Launcher.PauseNext();
        rig.Launcher.FailNext = SindriErrors.GraphInvalid.With("the workflow id is refused");

        var first = rig.Fire(card, 1, GraphConcurrency.Queue).AsTask();
        await entered;
        var queued = await rig.Queued(card, 2);
        release();
        var failed = await first.WaitAsync(TimeSpan.FromSeconds(10), Token);   // a lock held twice would hang here

        Assert.Equal(SindriErrors.GraphInvalid.Code, failed.Error.Code);
        Assert.Equal([CardGateRig.Run(1), queued], rig.Launcher.Launched.Select(static r => r.Id));
        Assert.Equal((WorkflowRunStatus.Failed, WorkflowRunStatus.Running), ((await rig.Runs.Get(CardGateRig.Run(1), Token)).Value.Status, (await rig.Runs.Get(queued, Token)).Value.Status));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_queued_run_whose_card_cant_be_read_keeps_its_place_in_the_queue()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        var queued = await rig.Queued(card, 1);
        using var starter = rig.StarterOn(new FakeCardAutomationGate { Fault = SindriErrors.ServiceFailed.With("the views are behind") });

        var advanced = await starter.StartNextQueued(CardGateRig.Workflow, Token);
        var launching = await starter.RunningNotLaunching(Token);

        Assert.Equal(SindriErrors.ServiceFailed.Code, advanced.Error.Code);
        Assert.Equal(WorkflowRunStatus.Queued, (await rig.Runs.Get(queued, Token)).Value.Status);
        Assert.Empty(rig.Launcher.Launched);
        Assert.Empty(launching.Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_sweep_leaves_a_card_alone_once_the_owner_turned_hands_off_back_off()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        using var human = rig.H.Boards.Human();
        _ = (await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: true), Token)).Value;
        _ = (await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: false), Token)).Value;
        _ = (await rig.Fire(card, 1)).Value;
        _ = await rig.Row(card);   // the views hold the flag off

        var swept = await rig.Sweep().Run(Token);

        Assert.Equal((0, 0), swept.Value);
        Assert.Empty(rig.Canceller.Cancelled);
    }

    /// <summary>Queued runs are cancelled before running ones, so a finishing running run cannot promote a queued run of the same card during hands-off.</summary>
    [Fact, Trait("Lane", "unit")]
    public async Task Hands_off_cancels_queued_runs_before_running_runs_on_the_same_card()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        _ = (await rig.Fire(card, 1)).Value;
        rig.H.Boards.Slice.Clock.Advance(TimeSpan.FromSeconds(1));
        var queued = await rig.Queued(card, 2);
        using var human = rig.H.Boards.Human();

        var off = await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: true), Token);

        Assert.True(off.IsSuccess, off.IsError ? off.Error.Message : null);
        Assert.Equal([queued, CardGateRig.Run(1)], off.Value.Cancelled);
        Assert.Empty(off.Value.StillRunning);
        Assert.Equal(WorkflowRunStatus.Cancelled, (await rig.Runs.Get(queued, Token)).Value.Status);
        Assert.Equal([CardGateRig.Run(1)], rig.Canceller.Cancelled);
    }

    /// <summary>The sweep waits for the ledger under the card's lock before re-reading hands-off, so a card taken off hands-off after the scan keeps its runs.</summary>
    [Fact, Trait("Lane", "unit")]
    public async Task The_sweep_waits_for_the_ledger_under_the_lock_and_keeps_runs_when_hands_off_turned_off_in_between()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        using var human = rig.H.Boards.Human();
        _ = (await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: true), Token)).Value;
        _ = await rig.Row(card);   // views.Where(HandsOff="1") lists the card
        var staleBeforeStop = false;
        var run = CardGateRig.Run(1);
        var racing = new BeforeOwnerGate(rig.Gate, async () =>
        {
            _ = (await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: false), Token)).Value;
            _ = (await rig.Runs.Insert(new WorkflowRun(run, CardGateRig.Workflow, 1, CardGateRig.Trigger(card), WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, rig.H.Boards.Slice.Clock.GetUtcNow(), EndedAt: null), Token)).Value;
            staleBeforeStop = (await rig.H.Boards.Views.Views.Get<BoardCardRow>(ViewNames.BoardCards, card.Value, Token)).Value is { HandsOff: true };
        });

        var swept = await rig.Sweep(gate: racing).Run(Token);

        Assert.True(staleBeforeStop);
        Assert.Equal((0, 0), swept.Value);
        Assert.Empty(rig.Canceller.Cancelled);
        Assert.Equal(WorkflowRunStatus.Running, (await rig.Runs.Get(run, Token)).Value.Status);
    }

    private sealed class BeforeOwnerGate(ICardAutomationGate inner, Func<Task> before) : ICardAutomationGate
    {
        public ValueTask<Result<T>> Automated<T>(BoardCardId card, Func<BoardCardRow, CancellationToken, ValueTask<Result<T>>> act, CancellationToken cancellationToken) =>
            inner.Automated(card, act, cancellationToken);

        public async ValueTask<Result<T>> Owner<T>(BoardCardId card, Func<CancellationToken, ValueTask<Result<T>>> write, CancellationToken cancellationToken)
        {
            await before();
            return await inner.Owner(card, write, cancellationToken);
        }
    }
}
