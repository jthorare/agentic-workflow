using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Hands-off on a card (boards spec REQ-9; agent parity Ph3d): the flag is recorded first, then the card's runs in flight are cancelled through the cancel 'sindri wf cancel' uses; a cancel that
/// fails leaves the card hands-off and its run named; an authenticated owner or agent session may toggle hands-off or move a card (no caller gets SND-AUTH-002) and refuses a stale version,
/// while background automation still blocks on hands-off (SND-BOARD-003).
/// </summary>
public sealed class BoardCardHandsOffTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>NoBabysitterLaunchWhenHandsOff, for runs already going: hands-off during a run cancels the card's queued, running and waiting runs and no other run.</summary>
    [Fact, Trait("Lane", "unit")]
    public async Task Hands_off_during_a_run_cancels_the_cards_runs_in_flight_and_no_other()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        var other = await rig.Card("b");
        var running = (await rig.Fire(card, 1)).Value;
        var queued = (await rig.Fire(card, 2, GraphConcurrency.Queue)).Value;
        var waiting = (await rig.Fire(card, 3)).Value;
        _ = (await rig.Runs.SetStatus(waiting.RunId, WorkflowRunStatus.Waiting, outputs: null, error: null, Token)).Value;
        var elsewhere = (await rig.Fire(other, 4)).Value;
        var unbound = (await rig.Fire(card: null, 5)).Value;
        using var human = rig.H.Boards.Human();

        var on = await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: true), Token);

        Assert.True(on.IsSuccess, on.IsError ? on.Error.ToString() : null);
        Assert.Equal((GraphStartKind.Started, GraphStartKind.Queued), (running.Kind, queued.Kind));
        Assert.Equal((true, true, 2L), (on.Value.Card.HandsOff, on.Value.Changed, on.Value.Card.Version));
        Assert.True(on.Value.Accepted.Sequence > 0);
        Assert.Equal(((WorkflowRunId[])[running.RunId, queued.RunId, waiting.RunId]).OrderBy(static r => r.Value, StringComparer.Ordinal), on.Value.Cancelled.OrderBy(static r => r.Value, StringComparer.Ordinal));
        Assert.Empty(on.Value.StillRunning);
        Assert.Null(on.Value.Unread);
        Assert.Equal(((WorkflowRunId[])[running.RunId, waiting.RunId]).OrderBy(static r => r.Value, StringComparer.Ordinal), rig.Canceller.Cancelled.OrderBy(static r => r.Value, StringComparer.Ordinal));   // the queued run has no workflow: the store cancels it
        Assert.Equal(WorkflowRunStatus.Cancelled, (await rig.Runs.Get(queued.RunId, Token)).Value.Status);
        Assert.Equal(1, rig.H.Count(EventTypes.WorkflowRunCancelled));
        Assert.Equal((WorkflowRunStatus.Running, WorkflowRunStatus.Running), ((await rig.Runs.Get(elsewhere.RunId, Token)).Value.Status, (await rig.Runs.Get(unbound.RunId, Token)).Value.Status));
        Assert.Equal(BoardCardChange.HandsOff, (await rig.H.Detail(card)).History[^1].Change);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_cancel_that_fails_halfway_leaves_the_card_hands_off_names_the_run_and_a_repeat_finishes()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        var running = (await rig.Fire(card, 1)).Value;
        var queued = (await rig.Fire(card, 2, GraphConcurrency.Queue)).Value;
        rig.Canceller.Fail = SindriErrors.EngineUnavailable.With("temporal is down");
        using var human = rig.H.Boards.Human();

        var half = await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: true), Token);
        var refused = await rig.Fire(card, 3);
        rig.Canceller.Fail = null;
        var again = await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: true), Token);

        Assert.True(half.IsSuccess, half.IsError ? half.Error.ToString() : null);
        Assert.Equal((true, true), (half.Value.Card.HandsOff, half.Value.Changed));
        Assert.Equal([queued.RunId], half.Value.Cancelled);   // the failure of the first cancel did not stop the second
        Assert.Equal((running.RunId, SindriErrors.EngineUnavailable.Code), (Assert.Single(half.Value.StillRunning).Run, half.Value.StillRunning[0].Code));
        Assert.Equal(SindriErrors.CardHandsOff.Code, refused.Error.Code);   // nothing new starts while a run is left
        Assert.Equal((true, false, 2L), (again.Value.Card.HandsOff, again.Value.Changed, again.Value.Card.Version));
        Assert.Equal([running.RunId], again.Value.Cancelled);
        Assert.Empty(again.Value.StillRunning);
        Assert.Equal(1, rig.H.Count(EventTypes.BoardCardFlagsSet));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Runs_that_cant_be_listed_leave_the_card_hands_off_and_say_so()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        rig.Workflows.ListFault = static () => SindriErrors.ServiceFailed.With("the store is busy");
        using var human = rig.H.Boards.Human();

        var on = await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: true), Token);

        Assert.True(on.IsSuccess, on.IsError ? on.Error.ToString() : null);
        Assert.True(on.Value.Card.HandsOff);
        Assert.StartsWith(SindriErrors.ServiceFailed.Code, on.Value.Unread, StringComparison.Ordinal);
        Assert.True((await rig.Row(card)).HandsOff);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task No_caller_gets_snd_auth_002_while_an_agent_session_may_set_hands_off_and_move_with_its_own_actor()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        var run = (await rig.Fire(card, 1)).Value;
        var queued = (await rig.Fire(card, 2, GraphConcurrency.Queue)).Value;
        var events = rig.H.Boards.Slice.Store.Events.Count;

        var nobodyFlag = await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: true), Token);
        var nobodyMove = await rig.Move().Handle(new MoveBoardCardRequest(card.Value, "Done"), Token);
        Assert.All([nobodyFlag.Error, nobodyMove.Error], static e => Assert.Equal("SND-AUTH-002", e.Code));
        Assert.Equal(events, rig.H.Boards.Slice.Store.Events.Count);
        Assert.Empty(rig.Canceller.Cancelled);

        using var session = rig.H.Boards.Session();
        var flag = await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: true), Token);
        var blocked = await rig.Fire(card, 3);   // background automation is still blocked by hands_off (SND-BOARD-003)
        var move = await rig.Move().Handle(new MoveBoardCardRequest(card.Value, "Done"), Token);

        Assert.True(flag.IsSuccess, flag.IsError ? flag.Error.ToString() : null);
        Assert.True(move.IsSuccess, move.IsError ? move.Error.ToString() : null);
        Assert.Equal(SindriErrors.CardHandsOff.Code, blocked.Error.Code);
        Assert.Equal(((WorkflowRunId[])[run.RunId, queued.RunId]).OrderBy(static r => r.Value, StringComparer.Ordinal), flag.Value.Cancelled.OrderBy(static r => r.Value, StringComparer.Ordinal));
        Assert.Equal([run.RunId], rig.Canceller.Cancelled);
        Assert.Equal((true, "Done", 3L), ((await rig.Row(card)).HandsOff, (await rig.Row(card)).Column, (await rig.Row(card)).Version));
        var recorded = rig.H.Boards.Slice.Store.Events.Skip(events)
            .Where(static e => string.Equals(e.Envelope.Type, EventTypes.BoardCardFlagsSet, StringComparison.Ordinal) || string.Equals(e.Envelope.Type, EventTypes.BoardCardMoved, StringComparison.Ordinal))
            .ToList();
        Assert.Equal(2, recorded.Count);
        Assert.All(recorded, static e => Assert.StartsWith("session:", e.Envelope.Actor, StringComparison.Ordinal));
        var cancelEvent = Assert.Single(rig.H.Boards.Slice.Store.Events.Skip(events), static e => string.Equals(e.Envelope.Type, EventTypes.WorkflowRunCancelled, StringComparison.Ordinal));
        Assert.Contains("\"by\":\"session:", cancelEvent.PayloadJson, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stale_version_is_refused_and_cancels_nothing_and_an_unknown_card_is_not_found()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        _ = (await rig.Fire(card, 1)).Value;
        using var human = rig.H.Boards.Human();
        _ = (await rig.Move().Handle(new MoveBoardCardRequest(card.Value, "In Progress", Version: 1), Token)).Value;   // the card is at version 2 now

        var staleFlag = await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: true, Version: 1), Token);
        var staleMove = await rig.Move().Handle(new MoveBoardCardRequest(card.Value, "Done", Version: 1), Token);
        var missing = await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest("crd_nobody_made", On: true), Token);
        var bad = await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest("not a card id", On: true), Token);
        var current = await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: true, Version: 2), Token);

        Assert.Equal((SindriErrors.CardConflict.Code, SindriErrors.CardConflict.Code), (staleFlag.Error.Code, staleMove.Error.Code));
        Assert.Contains("version 2, not 1", staleFlag.Error.Message, StringComparison.Ordinal);
        Assert.Equal((SindriErrors.CardNotFound.Code, SindriErrors.InvalidInput.Code), (missing.Error.Code, bad.Error.Code));
        Assert.Equal((true, 3L), (current.Value.Card.HandsOff, current.Value.Card.Version));
        Assert.Equal([CardGateRig.Run(1)], rig.Canceller.Cancelled);   // only the write that was accepted cancelled
    }

    /// <summary>NoAutoMoveWhenHandsOff: the PR sweep's reopen moves the column, so it leaves a hands-off card alone and reopens it once the owner puts it back.</summary>
    [Fact, Trait("Lane", "unit")]
    public async Task A_merged_revert_does_not_reopen_a_hands_off_card_until_hands_off_is_off()
    {
        const string Fix = "jthorare/agentic-workflow#101";
        const string Revert = "jthorare/agentic-workflow#109";
        var h = await BoardCardsHarness.Start();
        var card = (await h.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local("fix"), "Login times out"), Token)).Value.Card.Id;
        _ = (await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, Fix, Primary: true), Token)).Value;
        _ = (await h.Cards().Move(new BoardCardMoving(card, "Done"), Token)).Value;
        _ = (await h.Cards().SetHandsOff(new BoardCardFlagging(card, HandsOff: true), Token)).Value;

        var whileOff = (await h.Cards().ReopenReverted(Fix, Revert, Token)).Value;
        var held = (await h.Detail(card)).Card;
        _ = (await h.Cards().SetHandsOff(new BoardCardFlagging(card, HandsOff: false), Token)).Value;
        var after = (await h.Cards().ReopenReverted(Fix, Revert, Token)).Value;
        var reopened = (await h.Detail(card)).Card;

        Assert.Empty(whileOff);
        Assert.Equal(("Done", true, null), (held.Column, held.HandsOff, held.Reopened?.RevertPr));
        Assert.Equal(card, Assert.Single(after).Card.Id);
        Assert.Equal(("In Progress", false, Revert), (reopened.Column, reopened.HandsOff, reopened.Reopened?.RevertPr));
        Assert.Equal(1, h.Count(EventTypes.BoardCardReopened));
    }

    /// <summary>Carryover #1: a revert reopen racing hands-off on waits on the card's lock (ICardAutomationGate), sees hands-off on once the lock frees, and reopens nothing.</summary>
    [Fact, Trait("Lane", "unit")]
    public async Task A_revert_reopen_racing_hands_off_on_waits_for_the_cards_lock_and_reopens_nothing()
    {
        const string Fix = "jthorare/agentic-workflow#101";
        const string Revert = "jthorare/agentic-workflow#109";
        var rig = await CardGateRig.Start();
        var card = await rig.Card("fix");
        var cards = rig.H.Cards(rig.Gate);
        _ = (await cards.Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, Fix, Primary: true), Token)).Value;
        _ = (await cards.Move(new BoardCardMoving(card, "Done"), Token)).Value;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var setting = rig.Gate.Owner(card, async ct =>
        {
            var flag = await cards.SetHandsOff(new BoardCardFlagging(card, HandsOff: true), ct);
            entered.SetResult();
            await release.Task;
            return flag;
        }, Token).AsTask();
        await entered.Task;
        var reopen = cards.ReopenReverted(Fix, Revert, Token).AsTask();
        var waited = !reopen.IsCompleted;
        release.SetResult();
        _ = (await setting).Value;
        var reopened = (await reopen).Value;
        var after = await rig.Row(card);

        Assert.True(waited);
        Assert.Empty(reopened);
        Assert.Equal(("Done", true, null), (after.Column, after.HandsOff, after.Reopened?.RevertPr));
        Assert.Equal(0, rig.H.Count(EventTypes.BoardCardReopened));
    }
}
