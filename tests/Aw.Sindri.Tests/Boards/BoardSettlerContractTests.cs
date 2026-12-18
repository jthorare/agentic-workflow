using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The live settler, over a real git repo, honours the settle contract (boards spec REQ-9, REQ-10).</summary>
[Lane(TestLane.Integration)]
public sealed class BoardSettlerContractTests : BoardSettlePortContract, IDisposable
{
    private BoardSettleRig? _rig;

    public void Dispose() => _rig?.Dispose();

    protected override async ValueTask<BoardSettleFixture> Create(BoardSettleCase seed)
    {
        ArgumentNullException.ThrowIfNull(seed);
        var rig = _rig = await BoardSettleRig.Start();
        var card = await rig.Card();
        var tree = await rig.Tree();
        if (seed.Authorized)
        {
            await rig.Activate();
        }

        rig.Pulls.Set(BoardSettleRig.Pr, seed.Merged ? true : null);
        if (seed.HandsOff)
        {
            _ = (await rig.Cards.H.Cards().SetHandsOff(new BoardCardFlagging(card, HandsOff: true), TestContext.Current.CancellationToken)).Value;
        }

        if (seed.Dirty)
        {
            await File.WriteAllTextAsync(Path.Combine(tree.Path, "notes.txt"), "work", TestContext.Current.CancellationToken);
        }

        return new BoardSettleFixture(rig.Settler(), await rig.Run(BoardSettleRig.PullEvent()), card, DefaultBoard.Columns[^1]);
    }
}
