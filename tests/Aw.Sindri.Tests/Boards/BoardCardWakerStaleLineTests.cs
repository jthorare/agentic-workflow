using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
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

    // why: a conflict is still true after a new commit, and a person's message is nobody's to take back
    [Fact]
    public async Task Only_an_older_checks_line_is_taken_back()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        rig.OnForge().FailingChecks.Add("build");
        rig.Wakes.Waiting.Add(new CardWake(card, "older", "hash", "CI is red", CardWakeState.Waiting) { EventKey = "checks:0ld" });
        rig.Wakes.Waiting.Add(new CardWake(card, "conflict", "hash", "The branch conflicts", CardWakeState.Waiting) { EventKey = "conflict:0ld:ba5e" });
        rig.Wakes.Waiting.Add(new CardWake(card, "person", "hash", "Try the other way", CardWakeState.Waiting));

        _ = await rig.Red();

        Assert.Equal(["older"], rig.Wakes.Cancelled);
    }
}
