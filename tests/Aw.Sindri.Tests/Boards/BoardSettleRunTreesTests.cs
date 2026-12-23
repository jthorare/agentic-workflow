using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Worktrees;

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
        Assert.Empty(settled.Value.Kept);
        Assert.Equal("Done", await rig.Column(card));
    }

    [Theory]
    [InlineData("a changed file", "notes.txt")]
    [InlineData("a commit nobody else holds", "push them first")]
    [InlineData("a lock set by hand", "locked")]
    [InlineData("an agent in a folder of it", "claude-code/s-1")]
    [InlineData("a run that goes on", "has not ended")]
    [InlineData("a branch somebody took it for", "feat/else")]
    [InlineData("no look at the agents yet", "has not looked for agents")]
    public async Task A_runs_tree_that_may_still_be_needed_stays_and_the_answer_says_why(string held, string reason)
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        var card = await rig.Card();
        var (path, _) = await rig.RunTree(CardGateRig.Trigger(card), ended: !string.Equals(held, "a run that goes on", StringComparison.Ordinal));
        await Hold(rig, path, held);
        var run = await rig.Run(BoardSettleRig.PullEvent());

        var settled = await rig.Settle(run, card);

        Assert.True(settled.IsSuccess, settled.IsError ? settled.Error.Message : null);
        Assert.True(Directory.Exists(path));
        Assert.Empty(settled.Value.Removed);
        var kept = Assert.Single(settled.Value.Kept);
        Assert.Contains(path, kept, StringComparison.Ordinal);
        Assert.Contains(reason, kept, StringComparison.Ordinal);
        Assert.Equal("Done", await rig.Column(card));
    }

    [Fact]
    public async Task A_tree_a_run_of_another_card_made_is_neither_removed_nor_named()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        var card = await rig.Card();
        var (path, _) = await rig.RunTree(CardGateRig.Trigger(BoardCardId.From("card-other")));
        var run = await rig.Run(BoardSettleRig.PullEvent());

        var settled = (await rig.Settle(run, card)).Value;

        Assert.True(Directory.Exists(path));
        Assert.Empty(settled.Removed);
        Assert.Empty(settled.Kept);
    }

    private static async Task Hold(BoardSettleRig rig, string path, string held)
    {
        switch (held)
        {
            case "a changed file":
                await File.WriteAllTextAsync(Path.Combine(path, "notes.txt"), "work", Token);
                break;
            case "a commit nobody else holds":
                await WorktreeRig.Commit(path);
                break;
            case "a lock set by hand":
                _ = await rig.Trees.Repo.Git("worktree", "lock", path);
                break;
            case "an agent in a folder of it":
                rig.Sessions = BoardSettleRig.Live(Path.Combine(path, "src"));
                break;
            case "a branch somebody took it for":
                _ = await rig.Trees.Repo.Git("-C", path, "checkout", "-q", "-b", "feat/else");
                break;
            case "no look at the agents yet":
                rig.Sessions = new InMemorySessionSnapshot();
                break;
            default:
                break;   // the run that goes on is set up by the caller
        }
    }
}
