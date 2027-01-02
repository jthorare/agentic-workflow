using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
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
    public async Task The_launch_hears_when_its_worktree_is_being_made_and_nothing_when_it_is_there()
    {
        var repo = await Repo();
        var worktree = Path.Combine(repo.Path, ".claude", "worktrees", "step-1");
        var heard = new List<(bool Making, bool There)>();
        var request = A.LaunchRequest().Build() with { RepoPath = repo.Path, Worktree = worktree, MakingWorktree = making => heard.Add((making, Directory.Exists(worktree))) };

        Assert.Null(await LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, TestContext.Current.CancellationToken));
        Assert.Null(await LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, TestContext.Current.CancellationToken));

        Assert.Equal([(true, false), (false, true)], heard);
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
        var request = A.LaunchRequest().Build() with { RepoPath = rig.Repo.Path, Worktree = worktree, Attended = false };

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => rig.CutOff(ct => new ValueTask<Error?>(LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, ct).AsTask())));

        Assert.False(Directory.Exists(worktree), "the half-made tree is still there");
        Assert.DoesNotContain("step-1", await rig.Repo.Git("worktree", "list", "--porcelain"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_detached_add_that_somebody_else_won_leaves_their_worktree()
    {
        var repo = await Repo();
        var worktree = Path.Combine(repo.Path, ".claude", "worktrees", "step-1");
        var request = A.LaunchRequest().Build() with { RepoPath = repo.Path, Worktree = worktree, Attended = false };
        var theirs = new BeforeTheAdd(LaunchWorktrees.Git(), () => repo.Git("worktree", "add", "-q", "--detach", worktree));

        var error = await LaunchWorktree.Ensure(theirs, request, TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.LaunchRepoMissing.Code, error?.Code);
        Assert.True(Directory.Exists(worktree), "their tree is gone");
        Assert.Contains("already exists", error!.Message, StringComparison.Ordinal);
        Assert.Null(await LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, TestContext.Current.CancellationToken));   // theirs is finished
    }

    [Fact]
    public async Task A_failed_detached_add_keeps_a_tree_with_a_file_in_it()
    {
        using var rig = await CutOffRig.WithSlowHook("echo mine > saved.txt; exit 1");
        var worktree = rig.TreeOf("step-1");
        var request = A.LaunchRequest().Build() with { RepoPath = rig.Repo.Path, Worktree = worktree, Attended = false };

        var error = await LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, TestContext.Current.CancellationToken);
        var again = await LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, TestContext.Current.CancellationToken);

        Assert.True(File.Exists(Path.Combine(worktree, "saved.txt")), "the file is gone");
        Assert.Contains(worktree, error!.Message, StringComparison.Ordinal);
        Assert.Contains("kept this tree", again!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_half_written_detached_tree_of_another_commit_stays()
    {
        using var rig = await CutOffRig.WithSlowFiles("sleep 60");
        var worktree = rig.TreeOf("step-1");
        var request = A.LaunchRequest().Build() with { RepoPath = rig.Repo.Path, Worktree = worktree, Attended = false };
        var other = await rig.Repo.Git([.. CutOffRig.Identity, "commit-tree", "-p", "HEAD", "-m", "theirs", "HEAD^{tree}"]);

        var error = await rig.CutOff(
            ct => new ValueTask<Error?>(LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, ct).AsTask()),
            () => rig.Repo.Git("-C", worktree, "update-ref", "--no-deref", "HEAD", other));

        Assert.True(Directory.Exists(worktree), "the tree is gone");
        Assert.Contains("it is in use", error!.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_tree_that_git_would_not_lock_is_not_handed_out_and_can_be_cleared(bool attended)
    {
        using var rig = await CutOffRig.WithSlowHook("sleep 60");
        var worktree = rig.TreeOf("step-1");
        var request = A.LaunchRequest().Build() with { RepoPath = rig.Repo.Path, Worktree = worktree, Attended = attended };

        _ = await rig.CutOff(
            ct => new ValueTask<Error?>(LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, ct).AsTask()),
            () => rig.Repo.Git("worktree", "lock", "--reason", "theirs", worktree));
        var again = await LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.LaunchRepoMissing.Code, again?.Code);
        Assert.Contains("did not see it finish", again!.Message, StringComparison.Ordinal);

        _ = await rig.Repo.Git("config", "core.hooksPath", "/dev/null");
        _ = await rig.Repo.Git("worktree", "unlock", worktree);
        _ = await rig.Repo.Git("-C", worktree, "worktree", "remove", worktree);
        Assert.Null(await LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, TestContext.Current.CancellationToken));
        Assert.Null(await LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, TestContext.Current.CancellationToken));   // a finished tree carries no mark
    }

    [Fact]
    public async Task The_commands_that_a_kept_tree_names_free_its_path()
    {
        using var rig = await CutOffRig.WithSlowHook("sleep 60");
        var worktree = rig.TreeOf("step-1");
        var request = A.LaunchRequest().Build() with { RepoPath = rig.Repo.Path, Worktree = worktree };
        _ = await rig.CutOff(
            ct => new ValueTask<Error?>(LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, ct).AsTask()),
            () => File.WriteAllTextAsync(Path.Combine(worktree, "saved.txt"), "mine", TestContext.Current.CancellationToken));
        var again = await LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, TestContext.Current.CancellationToken);

        Assert.Contains($"git -C {rig.Repo.Path} worktree unlock {worktree}", again!.Message, StringComparison.Ordinal);   // from the repo: they work when the folder is gone too
        Assert.Contains($"git -C {rig.Repo.Path} worktree remove {worktree}", again.Message, StringComparison.Ordinal);
        _ = await rig.Repo.Git("config", "core.hooksPath", "/dev/null");
        _ = await rig.Repo.Git("-C", worktree, "worktree", "unlock", worktree);
        _ = await rig.Repo.Git("-C", worktree, "worktree", "remove", "--force", worktree);
        Assert.Null(await LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_second_start_at_a_path_that_is_being_made_is_refused()
    {
        using var rig = await CutOffRig.WithSlowHook("sleep 60");
        var request = A.LaunchRequest().Build() with { RepoPath = rig.Repo.Path, Worktree = rig.TreeOf("step-1") };
        Error? second = null;

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.CutOff(
            ct => new ValueTask<Error?>(LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, ct).AsTask()),
            async () => second = await LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, TestContext.Current.CancellationToken)));

        Assert.Equal(SindriErrors.LaunchRepoMissing.Code, second?.Code);
        Assert.Contains("another start is making it", second!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_detached_add_says_what_git_said()
    {
        using var rig = await CutOffRig.WithSlowHook("echo the-hook-broke >&2; exit 1");
        var worktree = rig.TreeOf("step-1");

        var error = await LaunchWorktree.Ensure(LaunchWorktrees.Git(), A.LaunchRequest().Build() with { RepoPath = rig.Repo.Path, Worktree = worktree, Attended = false }, TestContext.Current.CancellationToken);

        Assert.Contains("the-hook-broke", error!.Message, StringComparison.Ordinal);
    }

    // why: a failing hook or git-lfs can print without end, and the error goes into the ledger
    [Fact]
    public async Task A_failed_detached_add_keeps_only_the_end_of_what_git_said()
    {
        using var rig = await CutOffRig.WithSlowHook("seq 1 3000 >&2; echo the-hook-broke >&2; exit 1");
        var worktree = rig.TreeOf("step-1");

        var error = await LaunchWorktree.Ensure(LaunchWorktrees.Git(), A.LaunchRequest().Build() with { RepoPath = rig.Repo.Path, Worktree = worktree, Attended = false }, TestContext.Current.CancellationToken);

        Assert.Contains("the-hook-broke", error!.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Preparing worktree", error.Message, StringComparison.Ordinal);
        Assert.InRange(error.Message.Length, 1, 2500);
    }

    /// <summary>Runs <paramref name="before"/> when the start commit is asked for, which is between the look at the path and the add.</summary>
    private sealed class BeforeTheAdd(ILaunchWorktrees inner, Func<Task> before) : ILaunchWorktrees
    {
        public async ValueTask<Result<string>> BaseOf(string repoRoot, string reference, CancellationToken cancellationToken)
        {
            await before();
            return await inner.BaseOf(repoRoot, reference, cancellationToken);
        }

        public ValueTask<string> Strategy(CancellationToken cancellationToken) => inner.Strategy(cancellationToken);

        public ValueTask<Result<WorktreeCheckout>> Ensure(WorktreeRequest request, CancellationToken cancellationToken) => inner.Ensure(request, cancellationToken);

        public ValueTask<Result<Unit>> Reuse(string path, string branch, string baseCommit, CancellationToken cancellationToken) => inner.Reuse(path, branch, baseCommit, cancellationToken);

        public ValueTask<Result<Unit>> Remove(string path, CancellationToken cancellationToken) => inner.Remove(path, cancellationToken);

        public ValueTask<Result<string>> Root(string repoRoot, CancellationToken cancellationToken) => inner.Root(repoRoot, cancellationToken);
    }

    private async Task<TempGitRepo> Repo()
    {
        var repo = await TempGitRepo.Create();
        _repos.Add(repo);
        return repo;
    }
}
