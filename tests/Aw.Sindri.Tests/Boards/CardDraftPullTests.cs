using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The card of a run that opened a draft pull request shows it and moves to 'Drafts', or says why it stays (issue 6750).</summary>
[Lane(TestLane.Unit)]
public sealed class CardDraftPullTests
{
    private const string Pr = "acme/api#7";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task With_auto_move_on_the_card_holds_the_pull_request_and_goes_to_Drafts()
    {
        var (rig, card, run) = await Rig(autoMove: true);

        await Show(rig, card, run);

        var row = await rig.Row(card);
        Assert.Equal((Pr, "Drafts"), (row.PrimaryPr, row.Column));
        Assert.Null(row.AutoMove);
    }

    [Fact]
    public async Task With_auto_move_off_the_card_stays_and_says_why()
    {
        var (rig, card, run) = await Rig(autoMove: false);

        await Show(rig, card, run);
        await Show(rig, card, run);

        var row = await rig.Row(card);
        Assert.Equal((Pr, "Backlog"), (row.PrimaryPr, row.Column));
        Assert.Equal(BoardAutoMoveReasons.PullRequestOpen, row.AutoMove?.Reason);
        Assert.Equal("Its pull request is open. Auto-move is off for this board, so this card didn't go to Drafts.", row.AutoMove?.Text);
        Assert.Equal(1, rig.H.Count(EventTypes.BoardBindingSettled));
    }

    [Fact]
    public async Task A_card_that_is_past_Drafts_is_not_moved_back()
    {
        var (rig, card, run) = await Rig(autoMove: true);
        _ = (await rig.H.Cards().Move(new BoardCardMoving(card, "In Review"), Token)).Value;

        await Show(rig, card, run);

        var row = await rig.Row(card);
        Assert.Equal((Pr, "In Review"), (row.PrimaryPr, row.Column));
    }

    [Fact]
    public async Task A_hands_off_card_is_left_alone()
    {
        var (rig, card, run) = await Rig(autoMove: true);
        await rig.H.Record(EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(card, HandsOff: true, (await rig.Row(card)).Version + 1), "test.hands-off");

        await Show(rig, card, run);

        var row = await rig.Row(card);
        Assert.Equal((null, "Backlog"), (row.PrimaryPr, row.Column));
    }

    [Fact]
    public async Task A_link_that_was_replaced_does_not_come_back()
    {
        var (rig, card, run) = await Rig(autoMove: true);
        await Show(rig, card, run);
        _ = (await rig.H.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, "acme/api#8", Primary: true), Token)).Value;

        await Show(rig, card, run);

        Assert.Equal("acme/api#8", (await rig.Row(card)).PrimaryPr);
    }

    private static async Task Show(CardGateRig rig, BoardCardId card, WorkflowRunId run)
    {
        var slice = rig.H.Boards.Slice;
        var store = new BoardBindings(rig.H.Boards.Views.Views, slice.Store, slice.Held, slice.Events, new BoardCardsHarness.Folding(rig.H, lag: 0), rig.Workflows, slice.Clock);
        var shown = new CardDraftPull(new Published(), rig.Runs, rig.Gate, new CardPullShown(store, rig.H.Cards(rig.Gate), slice.Clock), NullLogger<CardDraftPull>.Instance);
        var made = await shown.Publish(new DraftPullAsk(run, NodeId.From("build"), card, "Title", "Body"), Token);
        Assert.Equal(7, made.Value.Number);
    }

    private static async Task<(CardGateRig Rig, BoardCardId Card, WorkflowRunId Run)> Rig(bool autoMove)
    {
        var rig = await CardGateRig.Start();
        await rig.H.Record(EventTypes.BoardSettingsUpdated, new BoardSettingsUpdated(BoardCardsHarness.Work, autoMove), "test.auto-move");
        var card = await rig.Card("a");
        var run = new WorkflowRun(CardGateRig.Run(1), CardGateRig.Workflow, 1, CardGateRig.Trigger(card), WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, rig.H.Boards.Slice.Clock.GetUtcNow(), EndedAt: null);
        _ = (await rig.Runs.Insert(run, Token)).Value;
        return (rig, card, run.Id);
    }

    // the push and the open went well: the pull request acme/api#7
    private sealed class Published : IDraftPullPort
    {
        public ValueTask<Result<DraftPullMade>> Publish(DraftPullAsk ask, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(new DraftPullMade("https://github.com/Acme/api/pull/7", 7, "sindri/crd_a", new string('a', 40), DraftPullMade.Opened)));
    }
}
