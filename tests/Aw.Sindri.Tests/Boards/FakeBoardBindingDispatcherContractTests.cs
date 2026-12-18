using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Contract suite against the in-memory <see cref="FakeBoardBindingDispatcher"/>.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeBoardBindingDispatcherContractTests : BoardBindingDispatcherContract
{
    protected override ValueTask<(IBoardBindingDispatcher Dispatcher, BoardCardRow ActiveCard, BoardCardRow HandsOffCard, BoardBindingId Binding)> Create(bool autoMove = false)
    {
        var fake = new FakeBoardBindingDispatcher { AutoMoveEnabled = autoMove };
        var board = BoardId.From("brd-contract");
        var active = new BoardCardRow(BoardCardId.From("crd-active"), board, "In Progress", "Active", "ENG-1", PrimaryPr: null, HandsOff: false, Version: 2, KnownInstants.Epoch);
        var handsOff = new BoardCardRow(BoardCardId.From("crd-handsoff"), board, "In Progress", "Owner", "ENG-2", PrimaryPr: null, HandsOff: true, Version: 2, KnownInstants.Epoch);
        fake.SetHandsOff(handsOff.Id, handsOff: true);
        return ValueTask.FromResult<(IBoardBindingDispatcher, BoardCardRow, BoardCardRow, BoardBindingId)>((fake, active, handsOff, BoardBindingId.From("bnd-1")));
    }
}
