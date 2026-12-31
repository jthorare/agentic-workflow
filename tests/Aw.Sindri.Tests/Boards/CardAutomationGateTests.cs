using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The real per-card lock, over the card writer's ledger and views, honours the gate contract (boards spec REQ-9).</summary>
[Lane(TestLane.Unit)]
public sealed class CardAutomationGateTests : CardAutomationGateContract
{
    private BoardCardsHarness? _h;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    protected override async ValueTask<ICardAutomationGate> Create()
    {
        _h = await BoardCardsHarness.Start();
        return _h.Gate();
    }

    protected override async ValueTask<BoardCardId> Seed(string name, bool handsOff)
    {
        // why: the contract seeds only after Create
        var h = _h!;
        var card = (await h.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local(name), "Card " + name), Token)).Value.Card.Id;
        if (handsOff)
        {
            _ = (await h.Cards().SetHandsOff(new BoardCardFlagging(card, HandsOff: true), Token)).Value;
        }

        return card;
    }

    [Fact]
    public async Task Automated_work_refuses_rebuilding_or_stalled_views_instead_of_not_found()
    {
        var rebuilding = await BoardCardsHarness.Start();
        var rebuildingCard = (await rebuilding.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local("rebuilding"), "Rebuilding"), Token)).Value.Card.Id;
        rebuilding.Boards.Views.Progress.RequestRebuild();

        var wiped = await BoardCardsHarness.Start();
        var wipedCard = (await wiped.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local("wiped"), "Wiped"), Token)).Value.Card.Id;
        await wiped.Boards.CatchUp();
        _ = (await wiped.Boards.Views.Views.Reset([ViewNames.BoardCards], ViewSchema.Version, wiped.Boards.Slice.Clock.GetUtcNow(), 0, Token)).Value;

        var stalled = await BoardCardsHarness.Start();
        var stalledCard = (await stalled.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local("stalled"), "Stalled"), Token)).Value.Card.Id;
        stalled.Boards.Views.Publish(stalledAt: 1);

        var ran = false;
        ValueTask<Result<Unit>> Act(BoardCardRow _, CancellationToken __)
        {
            ran = true;
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }

        using var rebuildingGate = rebuilding.Gate();
        using var wipedGate = new CardAutomationGate(wiped.Boards.Views.Views, wiped.Boards.Slice.Store, wiped.Boards.Views.Progress);
        using var stalledGate = stalled.Gate();

        var rebuildingResult = await rebuildingGate.Automated(rebuildingCard, Act, Token);
        var wipedResult = await wipedGate.Automated(wipedCard, Act, Token);
        var stalledResult = await stalledGate.Automated(stalledCard, Act, Token);

        Assert.False(ran);
        Assert.Equal(SindriErrors.ViewsRebuilding.Code, rebuildingResult.Error.Code);
        Assert.Equal(SindriErrors.ViewsRebuilding.Code, wipedResult.Error.Code);
        Assert.Equal(SindriErrors.ViewsStalled.Code, stalledResult.Error.Code);
    }

    [Fact]
    public async Task Automated_work_refuses_partial_mid_rebuild_row_and_sees_restored_card_after_finish()
    {
        var auto = await BoardCardsHarness.Start();
        var autoCard = (await auto.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local("partial-auto"), "Partial auto"), Token)).Value.Card.Id;
        _ = (await auto.Cards().SetHandsOff(new BoardCardFlagging(autoCard, HandsOff: true), Token)).Value;
        await auto.Boards.CatchUp();
        var autoEvents = (await auto.Boards.Slice.Store.ReadAfter(0, 100, Token)).Value;
        var addSeq = autoEvents.First(e => string.Equals(e.Envelope.Type, EventTypes.BoardCardAdded, StringComparison.Ordinal)).Sequence;
        _ = (await auto.Boards.Views.Views.Reset([ViewNames.BoardCards], ViewSchema.Version, auto.Boards.Slice.Clock.GetUtcNow(), autoEvents[^1].Sequence, Token)).Value;
        _ = (await auto.Boards.Views.Views.Apply([.. autoEvents.Where(e => e.Sequence <= addSeq)], [new BoardCardsProjection(auto.Boards.Slice.Events)], auto.Boards.Slice.Clock.GetUtcNow(), Token)).Value;
        Assert.False((await auto.Boards.Views.Views.Get<BoardCardRow>(ViewNames.BoardCards, autoCard.Value, Token)).Value!.HandsOff);

        var ran = false;
        using var autoGate = new CardAutomationGate(auto.Boards.Views.Views, auto.Boards.Slice.Store, auto.Boards.Views.Progress);
        var autoResult = await autoGate.Automated(autoCard, (_, _) =>
        {
            ran = true;
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }, Token);

        Assert.False(ran);
        Assert.Equal(SindriErrors.ViewsRebuilding.Code, autoResult.Error.Code);

        _ = (await auto.Boards.Views.Views.Apply([.. autoEvents.Where(e => e.Sequence > addSeq)], [new BoardCardsProjection(auto.Boards.Slice.Events)], auto.Boards.Slice.Clock.GetUtcNow(), Token)).Value;
        _ = (await auto.Boards.Views.Views.FinishRebuild(Token)).Value;
        var afterFinish = await autoGate.Automated(autoCard, (_, _) => ValueTask.FromResult<Result<Unit>>(Unit.Value), Token);
        Assert.Equal(SindriErrors.CardHandsOff.Code, afterFinish.Error.Code);
    }

    [Fact]
    public async Task Hands_off_sweep_refuses_partial_mid_rebuild_row_and_cancels_nothing()
    {
        var rig = await CardGateRig.Start();
        var sweepCard = await rig.Card("partial-sweep");
        _ = (await rig.H.Cards().SetHandsOff(new BoardCardFlagging(sweepCard, HandsOff: true), Token)).Value;
        _ = (await rig.H.Cards().SetHandsOff(new BoardCardFlagging(sweepCard, HandsOff: false), Token)).Value;
        await rig.H.Boards.CatchUp();
        _ = (await rig.Fire(sweepCard, 1)).Value;
        var sweepEvents = (await rig.H.Boards.Slice.Store.ReadAfter(0, 100, Token)).Value;
        var onSeq = sweepEvents.First(e => string.Equals(e.Envelope.Type, EventTypes.BoardCardFlagsSet, StringComparison.Ordinal)).Sequence;
        _ = (await rig.H.Boards.Views.Views.Reset([ViewNames.BoardCards], ViewSchema.Version, rig.H.Boards.Slice.Clock.GetUtcNow(), sweepEvents[^1].Sequence, Token)).Value;
        _ = (await rig.H.Boards.Views.Views.Apply([.. sweepEvents.Where(e => e.Sequence <= onSeq)], [new BoardCardsProjection(rig.H.Boards.Slice.Events)], rig.H.Boards.Slice.Clock.GetUtcNow(), Token)).Value;
        Assert.True((await rig.H.Boards.Views.Views.Get<BoardCardRow>(ViewNames.BoardCards, sweepCard.Value, Token)).Value!.HandsOff);

        var sweep = new BoardHandsOffSweep(rig.H.Boards.Views.Views, rig.H.Boards.Slice.Store, rig.H.Boards.Views.Progress, rig.Gate, new BoardCardRunStop(rig.CardRuns()));
        var sweepResult = await sweep.Run(Token);

        Assert.Equal(SindriErrors.ViewsRebuilding.Code, sweepResult.Error.Code);
        Assert.Empty(rig.Canceller.Cancelled);
    }
}
