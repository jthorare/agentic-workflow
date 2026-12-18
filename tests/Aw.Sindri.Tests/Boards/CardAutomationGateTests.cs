using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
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
}
