using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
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
}
