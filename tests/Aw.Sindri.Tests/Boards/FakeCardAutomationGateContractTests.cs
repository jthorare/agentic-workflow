using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The fake gate honours the same contract as the real one.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeCardAutomationGateContractTests : CardAutomationGateContract
{
    private readonly FakeCardAutomationGate _gate = new();

    protected override ValueTask<ICardAutomationGate> Create() => ValueTask.FromResult<ICardAutomationGate>(_gate);

    protected override ValueTask<BoardCardId> Seed(string name, bool handsOff)
    {
        var card = BoardCardId.From("card-" + name);
        _gate.Put(new BoardCardRow(card, BoardCardsHarness.Work, "To Do", "Card " + name, IssueKey: null, PrimaryPr: null, handsOff, Version: 1, KnownInstants.Epoch));
        return ValueTask.FromResult(card);
    }
}
