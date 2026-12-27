using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A line about a commit that is no longer the red head is not typed later.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardWakerStaleLineTests
{
    [Fact]
    public async Task A_line_that_still_waits_for_a_head_that_moved_is_taken_back()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        _ = rig.OnForge(BoardWakeRig.OtherSha);
        rig.Wakes.Kept = new CardWake(card, "kept-1", "hash", "CI is red", CardWakeState.Waiting);

        var woken = (await rig.Red()).Value;

        Assert.Equal(BoardWakeBranch.Skip, woken.Branch);
        Assert.Equal(["kept-1"], rig.Wakes.Cancelled);
    }
}
