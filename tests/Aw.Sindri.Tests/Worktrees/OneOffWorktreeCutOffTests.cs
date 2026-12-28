using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Worktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// A one-off worktree whose checkout is cut off leaves nothing behind, over a real git that is too slow: a smudge filter holds the checkout at the file 'b0.slow', after 'a.txt' is written.
/// Git has the tree locked as 'initializing' then, and the writing is done by a child of the 'git worktree add'. A make is given up only when git writes nothing for the quiet time.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class OneOffWorktreeCutOffTests
{
    private static readonly TimeSpan _quiet = TimeSpan.FromSeconds(3);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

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

    [Fact]
    public async Task A_checkout_that_writes_no_file_for_the_quiet_time_is_given_up_and_says_how_to_go_on()
    {
        using var rig = await CutOffRig.WithSlowFiles("sleep 60");

        var made = await Sut(rig).Make(rig.Repo.Path, "fix-login", Token);

        Assert.True(made.IsError);
        Assert.Contains("no file was written for 3 s", made.Error.Message, StringComparison.Ordinal);
        Assert.Contains("start it again", made.Error.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(rig.TreeOf("fix-login")), "the half-made tree is still there");
        Assert.Empty(await rig.Repo.Git("branch", "--list", "fix-login*"));
    }

    [Fact]
    public async Task A_worktree_add_that_hangs_before_the_folder_exists_is_given_up()
    {
        using var rig = await CutOffRig.WithSlowBranch("sleep 60");

        var made = await Sut(rig).Make(rig.Repo.Path, "fix-login", Token).AsTask().WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.True(made.IsError);
        Assert.Contains("no file was written for 3 s", made.Error.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(rig.TreeOf("fix-login")), "a tree was made");
        Assert.Empty(await rig.Repo.Git("branch", "--list", "fix-login*"));
        await rig.AssertHeldShellEnds();
    }

    [Fact]
    public async Task A_half_made_folder_that_git_does_not_list_is_named_and_not_called_gone()
    {
        using var rig = await CutOffRig.WithSlowFiles("rm -rf \"$(git rev-parse --path-format=absolute --git-dir)\"; sleep 60");

        var made = await Sut(rig).Make(rig.Repo.Path, "fix-login", Token);

        Assert.True(made.IsError);
        Assert.True(Directory.Exists(rig.TreeOf("fix-login")), "the folder is gone, so this shows nothing");
        Assert.Contains(rig.TreeOf("fix-login"), made.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("nothing was left behind", made.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_checkout_that_takes_longer_than_the_quiet_time_but_still_writes_files_is_finished()
    {
        using var rig = await CutOffRig.WithSlowFiles("sleep 0.6", files: 10);

        var made = await Sut(rig).Make(rig.Repo.Path, "fix-login", Token);

        Assert.True(made.IsSuccess, Why(made));
        Assert.Equal(10, Directory.GetFiles(made.Value.Path, "*.slow").Length);
    }

    [Fact]
    public async Task A_start_that_waits_longer_than_the_quiet_time_for_another_start_in_the_repo_is_finished()
    {
        using var rig = await CutOffRig.WithSlowFiles("sleep 0.6", files: 8);
        var sut = Sut(rig);

        var made = await Task.WhenAll(sut.Make(rig.Repo.Path, "first", Token).AsTask(), sut.Make(rig.Repo.Path, "second", Token).AsTask());

        Assert.All(made, m => Assert.True(m.IsSuccess, Why(m)));
    }

    [Theory]
    [InlineData("lfs/tmp")]        // git-lfs downloads here before a file reaches the tree
    [InlineData("objects/pack")]   // a partial clone fetches the missing files here
    public async Task A_checkout_that_downloads_into_the_git_folder_for_longer_than_the_quiet_time_is_finished(string folder)
    {
        using var rig = await CutOffRig.WithSlowFiles($"d=\"$(git rev-parse --path-format=absolute --git-common-dir)/{folder}\"; mkdir -p \"$d\"; for i in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16; do echo part >> \"$d/tmp_part\"; sleep 0.6; done");

        var made = await Sut(rig).Make(rig.Repo.Path, "fix-login", Token);

        Assert.True(made.IsSuccess, Why(made));
    }

    [Fact]
    public async Task A_checkout_that_still_writes_after_the_upper_limit_is_given_up()
    {
        using var rig = await CutOffRig.WithSlowFiles("d=\"$(git rev-parse --path-format=absolute --git-common-dir)/lfs\"; mkdir -p \"$d\"; while :; do echo part >> \"$d/tmp_part\"; sleep 0.5; done");
        var sut = new OneOffWorktrees(new GitWorktrees(), FakeToolkit.Write(rig.Home), _quiet, ceiling: TimeSpan.FromSeconds(5));

        var made = await sut.Make(rig.Repo.Path, "fix-login", Token).AsTask().WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.True(made.IsError);
        Assert.Contains("not finished in 5 s", made.Error.Message, StringComparison.Ordinal);
        Assert.Contains("git-lfs", made.Error.Message, StringComparison.Ordinal);
        Assert.Contains("start it again", made.Error.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(rig.TreeOf("fix-login")), "the half-made tree is still there");
        Assert.Empty(await rig.Repo.Git("branch", "--list", "fix-login*"));
        await rig.AssertHeldShellEnds();
    }

    [Fact]
    public async Task The_quiet_time_does_not_count_the_git_calls_before_the_add()
    {
        using var rig = await CutOffRig.WithSlowFiles("sleep 0.1");
        var sut = new OneOffWorktrees(new SlowBeforeTheAdd(new GitWorktrees(), _quiet * 2.5), FakeToolkit.Write(rig.Home), _quiet);

        var made = await sut.Make(rig.Repo.Path, "fix-login", Token);

        Assert.True(made.IsSuccess, Why(made));
    }

    [Fact]
    public async Task A_stopped_start_whose_tree_has_to_stay_still_says_why_it_was_stopped()
    {
        using var rig = await CutOffRig.WithSlowHook("echo mine > saved.txt; sleep 60");

        var made = await Sut(rig).Make(rig.Repo.Path, "fix-login", Token);

        Assert.True(made.IsError);
        Assert.Contains("no file was written for 3 s", made.Error.Message, StringComparison.Ordinal);
        Assert.Contains("could not all be removed", made.Error.Message, StringComparison.Ordinal);
        Assert.Contains("worktree unlock", made.Error.Message, StringComparison.Ordinal);
        Assert.Contains("worktree remove", made.Error.Message, StringComparison.Ordinal);
        Assert.Contains("start it again", made.Error.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(rig.TreeOf("fix-login"), "saved.txt")), "the file is gone");
    }

    [Fact]
    public async Task A_path_script_that_is_cut_off_does_not_go_on_running()
    {
        using var rig = await CutOffRig.WithSlowFiles("sleep 60");
        var sut = new OneOffWorktrees(new GitWorktrees(), FakeToolkit.Write(rig.Home, rig.Held("sleep 60")), _quiet);

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.CutOff(ct => sut.Make(rig.Repo.Path, "fix-login", ct)));

        await rig.AssertHeldShellEnds();
    }

    private static async Task CutOff(CutOffRig rig, Func<Task>? meanwhile = null)
    {
        var sut = new OneOffWorktrees(new GitWorktrees(), FakeToolkit.Write(rig.Home));
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.CutOff(ct => sut.Make(rig.Repo.Path, "fix-login", ct), meanwhile));
    }

    private static OneOffWorktrees Sut(CutOffRig rig) => new(new GitWorktrees(), FakeToolkit.Write(rig.Home), _quiet);

    private static string? Why(Result<OneOffWorktree> made) => made.IsError ? made.Error.Message : null;

    /// <summary>Takes <paramref name="wait"/> before it hands the create on, as the git calls before a 'worktree add' can, and writes nothing meanwhile.</summary>
    private sealed class SlowBeforeTheAdd(IWorktrees inner, TimeSpan wait) : IWorktrees
    {
        public async ValueTask<Result<WorktreeCheckout>> Create(WorktreeRequest request, CancellationToken cancellationToken)
        {
            await Task.Delay(wait, cancellationToken);
            return await inner.Create(request, cancellationToken);
        }

        public ValueTask<Result<string>> Resolve(string repoRoot, string branch, CancellationToken cancellationToken) => inner.Resolve(repoRoot, branch, cancellationToken);

        public ValueTask<Result<Unit>> Remove(string path, CancellationToken cancellationToken) => inner.Remove(path, cancellationToken);
    }
}
