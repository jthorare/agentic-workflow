using Aw.Kernel.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What settling a merged card does to the worktrees its workflow runs made (issue 5849). A launch makes them under the checkout's '.claude/worktrees' and tracks them nowhere.</summary>
[Lane(TestLane.Integration)]
public sealed class BoardSettleRunTreesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_clean_trees_the_cards_runs_made_go_when_its_pr_merges()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        var card = await rig.Card();
        var build = await rig.RunTree(CardGateRig.Trigger(card));
        var review = await rig.RunTree(CardGateRig.Trigger(card), "review_1");
        var conflict = await rig.RunTree(BoardSettleRig.PullEvent(kind: "github.pr.conflict"), "fix");
        var run = await rig.Run(BoardSettleRig.PullEvent(headSha: await rig.Trees.SquashMerge(build.Path, build.Branch, Token)));

        var settled = await rig.Settle(run, card);

        Assert.True(settled.IsSuccess, settled.IsError ? settled.Error.Message : null);
        Assert.Equal([build.Path, review.Path, conflict.Path], settled.Value.Removed.Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.False(Directory.Exists(build.Path));
        Assert.False(Directory.Exists(review.Path));
        Assert.False(Directory.Exists(conflict.Path));
        Assert.Equal("Done", await rig.Column(card));
    }
}
