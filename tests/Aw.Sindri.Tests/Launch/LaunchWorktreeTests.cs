using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Workflow.Effects;
using Aw.Sindri.Tests.Worktrees;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The Step's worktree against a real temp repo.</summary>
[Lane(TestLane.Integration)]
public sealed class LaunchWorktreeTests : IDisposable
{
    private readonly List<TempGitRepo> _repos = [];

    public void Dispose()
    {
        foreach (var repo in _repos)
        {
            repo.Dispose();
        }
    }

    [Fact]
    public async Task A_missing_worktree_is_created_and_registered()
    {
        var repo = await Repo();
        var worktree = Path.Combine(repo.Path, ".claude", "worktrees", "step-1");

        var error = await LaunchWorktree.Ensure(LaunchWorktrees.Git(), A.LaunchRequest().Build() with { RepoPath = repo.Path, Worktree = worktree }, TestContext.Current.CancellationToken);

        Assert.Null(error);
        Assert.Contains(worktree, await repo.Git("worktree", "list", "--porcelain"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_add_is_SND_LAUNCH_004_and_leaves_no_worktree_registered()
    {
        var repo = await Repo();
        var blocker = Path.Combine(repo.Path, "not-a-directory");
        await File.WriteAllTextAsync(blocker, "x", TestContext.Current.CancellationToken);
        var worktree = Path.Combine(blocker, "step-1");

        var error = await LaunchWorktree.Ensure(LaunchWorktrees.Git(), A.LaunchRequest().Build() with { RepoPath = repo.Path, Worktree = worktree }, TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.LaunchRepoMissing.Code, error?.Code);
        Assert.DoesNotContain("step-1", await repo.Git("worktree", "list", "--porcelain"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_cancelled_launch_keeps_a_worktree_that_somebody_saved_a_file_in()
    {
        using var rig = await CutOffRig.WithSlowHook("sleep 60");
        var worktree = rig.TreeOf("step-1");
        var saved = Path.Combine(worktree, "saved.txt");
        var request = A.LaunchRequest().Build() with { RepoPath = rig.Repo.Path, Worktree = worktree, Attended = true };

        var error = await rig.CutOff(
            ct => new ValueTask<Error?>(LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, ct).AsTask()),
            () => File.WriteAllTextAsync(saved, "mine", TestContext.Current.CancellationToken));

        Assert.True(File.Exists(saved), "the saved file is gone");
        Assert.Equal(SindriErrors.LaunchRepoMissing.Code, error?.Code);
        Assert.Contains(worktree, error!.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]    // a graph node's and an attended open's: on a branch
    [InlineData(false)]   // a skill trial's: detached
    public async Task A_tree_that_a_cancelled_launch_kept_is_refused_with_its_reason(bool attended)
    {
        using var rig = await CutOffRig.WithSlowHook("sleep 60");
        var worktree = rig.TreeOf("step-1");
        var saved = Path.Combine(worktree, "saved.txt");
        var request = A.LaunchRequest().Build() with { RepoPath = rig.Repo.Path, Worktree = worktree, Attended = attended };

        var cut = await rig.CutOff(
            ct => new ValueTask<Error?>(LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, ct).AsTask()),
            () => File.WriteAllTextAsync(saved, "mine", TestContext.Current.CancellationToken));
        var again = await LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, TestContext.Current.CancellationToken);

        Assert.True(File.Exists(saved), "the saved file is gone");
        Assert.Equal(SindriErrors.LaunchRepoMissing.Code, cut?.Code);
        Assert.Equal(SindriErrors.LaunchRepoMissing.Code, again?.Code);
        Assert.Contains("kept this tree", again!.Message, StringComparison.Ordinal);
        Assert.Contains("untracked", again.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_cancelled_detached_add_that_is_still_writing_leaves_nothing()
    {
        using var rig = await CutOffRig.WithSlowFiles("sleep 60");
        var worktree = rig.TreeOf("step-1");
        var request = A.LaunchRequest().Build() with { RepoPath = rig.Repo.Path, Worktree = worktree };

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => rig.CutOff(ct => new ValueTask<Error?>(LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, ct).AsTask())));

        Assert.False(Directory.Exists(worktree), "the half-made tree is still there");
        Assert.DoesNotContain("step-1", await rig.Repo.Git("worktree", "list", "--porcelain"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_detached_add_at_a_path_that_somebody_else_has_leaves_their_worktree_registered()
    {
        var repo = await Repo();
        var worktree = Path.Combine(repo.Path, ".claude", "worktrees", "step-1");
        _ = await repo.Git("worktree", "add", "-q", "--detach", worktree);
        _ = await repo.Git("worktree", "lock", worktree);   // theirs, on a disk that is away
        Directory.Delete(worktree, recursive: true);

        var error = await LaunchWorktree.Ensure(LaunchWorktrees.Git(), A.LaunchRequest().Build() with { RepoPath = repo.Path, Worktree = worktree }, TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.LaunchRepoMissing.Code, error?.Code);
        Assert.Contains(worktree, await repo.Git("worktree", "list", "--porcelain"), StringComparison.Ordinal);
    }

    private async Task<TempGitRepo> Repo()
    {
        var repo = await TempGitRepo.Create();
        _repos.Add(repo);
        return repo;
    }
}
