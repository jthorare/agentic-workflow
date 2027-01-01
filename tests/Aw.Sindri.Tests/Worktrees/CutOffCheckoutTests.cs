using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Server;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>What a cancelled <see cref="IWorktrees.Create"/> must not remove, over a real git: a branch it did not make, a branch or a tree that somebody uses, and a file that somebody saved.</summary>
[Lane(TestLane.Integration)]
public sealed class CutOffCheckoutTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_branch_that_was_there_before_the_add_stays()
    {
        using var rig = await CutOffRig.WithSlowFiles("sleep 60");
        _ = await rig.Repo.Git("branch", "work");

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CutOff(rig));

        Assert.False(Directory.Exists(rig.TreeOf("work")), "the half-made tree is still there");
        Assert.Equal("work", await Branch(rig), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_new_branch_that_is_checked_out_in_another_worktree_stays()
    {
        using var rig = await CutOffRig.WithSlowFiles("sleep 60");

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CutOff(rig, () => rig.Repo.Git("worktree", "add", "-q", "--force", "--no-checkout", rig.TreeOf("other"), "work")));

        Assert.False(Directory.Exists(rig.TreeOf("work")), "the half-made tree is still there");
        Assert.Equal("work", await Branch(rig), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_finished_tree_that_was_switched_to_another_branch_stays_and_is_named()
    {
        using var rig = await CutOffRig.WithSlowHook("sleep 60");
        _ = await rig.Repo.Git("branch", "theirs");

        var made = await CutOff(rig, () => rig.Repo.Git("-C", rig.TreeOf("work"), "symbolic-ref", "HEAD", "refs/heads/theirs"));

        AssertNamed(rig, made);
    }

    [Fact]
    public async Task A_finished_tree_with_a_file_that_git_does_not_know_stays_and_is_named()
    {
        using var rig = await CutOffRig.WithSlowHook("sleep 60");
        var saved = Path.Combine(rig.TreeOf("work"), "saved.txt");

        var made = await CutOff(rig, () => File.WriteAllTextAsync(saved, "mine", Token));

        AssertNamed(rig, made);
        Assert.True(File.Exists(saved), "the saved file is gone");
        Assert.Equal("work", await Branch(rig), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_tree_that_was_kept_is_not_handed_out_again()
    {
        using var rig = await CutOffRig.WithSlowHook("sleep 60");
        _ = await CutOff(rig, () => File.WriteAllTextAsync(Path.Combine(rig.TreeOf("work"), "saved.txt"), "mine", Token));
        var request = new WorktreeRequest(rig.Repo.Path, await rig.Repo.Git("rev-parse", "HEAD"), "work", rig.TreeOf("work"));

        var again = await new GitWorktrees().Create(request, Token);

        AssertNamed(rig, again);
        Assert.Contains("kept this tree", again.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_finished_tree_with_an_ignored_file_stays_and_is_named()
    {
        using var rig = await CutOffRig.WithSlowHook("sleep 60");
        var saved = Path.Combine(rig.TreeOf("work"), ".env");

        var made = await CutOff(rig, () => Ignored(rig, ".env", saved));

        AssertNamed(rig, made);
        Assert.Contains(".env", made.Error.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(saved), "the ignored file is gone");
        Assert.Equal("work", await Branch(rig), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_finished_tree_that_holds_only_ignored_build_output_goes()
    {
        using var rig = await CutOffRig.WithSlowHook("sleep 60");
        var built = Path.Combine(rig.TreeOf("work"), "node_modules", "made.js");

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CutOff(rig, () => Ignored(rig, "node_modules/", built)));

        Assert.False(Directory.Exists(rig.TreeOf("work")), "the tree is still there");
    }

    [Fact]
    public async Task A_finished_tree_with_a_change_that_git_status_hides_stays_and_is_named()
    {
        using var rig = await CutOffRig.WithSlowHook("sleep 60");
        var changed = Path.Combine(rig.TreeOf("work"), "a.txt");

        var made = await CutOff(rig, async () =>
        {
            _ = await rig.Repo.Git("-C", rig.TreeOf("work"), "update-index", "--assume-unchanged", "a.txt");
            await File.WriteAllTextAsync(changed, "mine", Token);
        });

        AssertNamed(rig, made);
        Assert.Equal("mine", await File.ReadAllTextAsync(changed, Token), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_half_written_tree_of_another_branch_at_the_path_stays_and_is_named()
    {
        using var rig = await CutOffRig.WithSlowFiles("sleep 60");
        _ = await rig.Repo.Git("branch", "theirs");

        var made = await CutOff(rig, () => rig.Repo.Git("-C", rig.TreeOf("work"), "symbolic-ref", "HEAD", "refs/heads/theirs"));

        AssertNamed(rig, made);
    }

    [Fact]
    public async Task A_half_written_tree_that_git_refuses_to_remove_is_named_and_keeps_its_branch()
    {
        using var rig = await CutOffRig.WithSlowFiles("sleep 60");

        var made = await CutOff(rig, () => LoseGitFile(rig));

        AssertNamed(rig, made);
        Assert.Equal("work", await Branch(rig), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_tree_that_stays_is_logged_for_a_caller_that_has_left()
    {
        using var rig = await CutOffRig.WithSlowFiles("sleep 60");
        var log = new ListLogger<GitWorktrees>();

        _ = await CutOff(rig, () => LoseGitFile(rig), log);

        Assert.Contains(rig.TreeOf("work"), Assert.Single(log.Lines), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_finished_tree_that_nobody_touched_goes_with_its_branch()
    {
        using var rig = await CutOffRig.WithSlowHook("sleep 60");

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CutOff(rig));

        Assert.False(Directory.Exists(rig.TreeOf("work")), "the tree is still there");
        Assert.Empty(await Branch(rig));
        await rig.AssertHeldShellEnds();
    }

    // why: a computer without free memory kills git, and git clears nothing up then
    [Fact]
    public async Task An_add_whose_git_was_killed_from_outside_leaves_no_tree_and_no_branch()
    {
        using var rig = await CutOffRig.WithSlowFiles("kill -9 $(ps -o ppid= -p $PPID)");   // the filter's parent is the 'git reset' that writes the files, and its parent is the 'worktree add'
        var request = new WorktreeRequest(rig.Repo.Path, await rig.Repo.Git("rev-parse", "HEAD"), "work", rig.TreeOf("work"));

        var made = await new GitWorktrees().Create(request, Token);

        Assert.True(made.IsError);
        Assert.False(Directory.Exists(rig.TreeOf("work")), "the half-made tree is still there");
        Assert.DoesNotContain("initializing", await rig.Repo.Git("worktree", "list", "--porcelain"), StringComparison.Ordinal);
        Assert.Empty(await Branch(rig));
    }

    // why: git ends with the hook's own exit, and these look like a signal
    [Theory]
    [InlineData("exit 255")]
    [InlineData("kill -9 $$")]
    public async Task A_finished_tree_whose_hook_failed_is_not_taken_for_a_killed_add(string end)
    {
        using var rig = await CutOffRig.WithSlowHook(end);
        var request = new WorktreeRequest(rig.Repo.Path, await rig.Repo.Git("rev-parse", "HEAD"), "work", rig.TreeOf("work"));

        var made = await new GitWorktrees().Create(request, Token);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        Assert.True(File.Exists(Path.Combine(rig.TreeOf("work"), "a.txt")), "the finished tree is gone");
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task An_add_that_finds_the_branch_already_made_leaves_the_branch()
    {
        using var rig = await CutOffRig.WithSlowHook(":");
        _ = Directory.CreateDirectory(rig.Home.Path);
        var git = ExecutableScript.Write(Path.Combine(rig.Home.Path, "git"), $"git -C '{rig.Repo.Path}' branch work\necho \"fatal: a branch named 'work' already exists\" >&2\nexit 255\n");   // another start makes it after this one's look
        var request = new WorktreeRequest(rig.Repo.Path, await rig.Repo.Git("rev-parse", "HEAD"), "work", rig.TreeOf("work"));

        var made = await new GitWorktrees(git: git).Create(request, Token);

        Assert.True(made.IsError);
        Assert.Equal("work", await Branch(rig), StringComparer.Ordinal);
    }

    private static async Task<Result<WorktreeCheckout>> CutOff(CutOffRig rig, Func<Task>? meanwhile = null, ILogger<GitWorktrees>? log = null)
    {
        var head = await rig.Repo.Git("rev-parse", "HEAD");
        return await rig.CutOff(ct => new GitWorktrees(log: log).Create(new WorktreeRequest(rig.Repo.Path, head, "work", rig.TreeOf("work")), ct), meanwhile);
    }

    private static async Task Ignored(CutOffRig rig, string rule, string file)
    {
        var info = Directory.CreateDirectory(Path.Combine(rig.Repo.Path, ".git", "info"));   // why: the test repo is made without git's templates, so it has no 'info' folder
        await File.AppendAllTextAsync(Path.Combine(info.FullName, "exclude"), rule + "\n", Token);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, "mine", Token);
    }

    // git removes no tree without its '.git' file, not even by force
    private static Task LoseGitFile(CutOffRig rig)
    {
        File.Delete(Path.Combine(rig.TreeOf("work"), ".git"));
        return Task.CompletedTask;
    }

    private static Task<string> Branch(CutOffRig rig) => rig.Repo.Git("branch", "--list", "--format=%(refname:short)", "work");

    private static void AssertNamed(CutOffRig rig, Result<WorktreeCheckout> made)
    {
        Assert.True(made.IsError);
        Assert.Contains(rig.TreeOf("work"), made.Error.Message, StringComparison.Ordinal);
        Assert.True(Directory.Exists(rig.TreeOf("work")), "the tree is gone");
    }
}
