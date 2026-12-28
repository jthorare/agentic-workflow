using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Worktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// A one-off worktree whose checkout is cut off leaves nothing behind, over a real git that is too slow: a smudge filter holds the checkout at the file 'b0.slow', after 'a.txt' is written.
/// Git has the tree locked as 'initializing' then, and the writing is done by a child of the 'git worktree add'.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class OneOffWorktreeCutOffTests
{
    [Fact]
    public async Task A_checkout_that_is_cut_off_leaves_no_tree_no_branch_and_no_git_that_still_writes()
    {
        using var rig = await CutOffRig.WithSlowFiles("sleep 60");

        await CutOff(rig);

        Assert.False(Directory.Exists(rig.TreeOf("fix-login")), "the half-made tree is still there");
        Assert.DoesNotContain("fix-login", await rig.Repo.Git("worktree", "list", "--porcelain"), StringComparison.Ordinal);
        Assert.Empty(await rig.Repo.Git("branch", "--list", "fix-login*"));
        await rig.AssertHeldShellEnds();
    }

    [Fact]
    public async Task A_checkout_that_is_cut_off_leaves_the_tree_and_the_branch_of_the_same_name_that_were_there()
    {
        using var rig = await CutOffRig.WithSlowFiles("sleep 60");
        _ = await rig.Repo.Git("worktree", "add", "-q", "--no-checkout", "-b", "fix-login", rig.TreeOf("fix-login"));

        await CutOff(rig);

        Assert.True(Directory.Exists(rig.TreeOf("fix-login")));
        Assert.False(Directory.Exists(rig.TreeOf("fix-login-2")), "the half-made tree is still there");
        Assert.Equal("fix-login", await rig.Repo.Git("branch", "--list", "--format=%(refname:short)", "fix-login*"), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_checkout_that_is_cut_off_keeps_its_branch_once_that_has_a_commit_of_its_own()
    {
        using var rig = await CutOffRig.WithSlowFiles("sleep 60");
        var commit = await rig.Repo.Git([.. CutOffRig.Identity, "commit-tree", "-p", "HEAD", "-m", "work", "HEAD^{tree}"]);

        await CutOff(rig, () => rig.Repo.Git("update-ref", "refs/heads/fix-login", commit));

        Assert.False(Directory.Exists(rig.TreeOf("fix-login")), "the half-made tree is still there");
        Assert.Equal(commit, await rig.Repo.Git("rev-parse", "refs/heads/fix-login"), StringComparer.Ordinal);
    }

    private static async Task CutOff(CutOffRig rig, Func<Task>? meanwhile = null)
    {
        var sut = new OneOffWorktrees(new GitWorktrees(), FakeToolkit.Write(rig.Home));
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.CutOff(ct => sut.Make(rig.Repo.Path, "fix-login", ct), meanwhile));
    }
}
