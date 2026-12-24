using System.Diagnostics;
using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// A one-off worktree whose checkout is cut off leaves nothing behind, over a real git that is too slow: a smudge filter holds the checkout at the file 'b0.slow', after 'a.txt' is written.
/// Git has the tree locked as 'initializing' then, and the writing is done by a child of the 'git worktree add'.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class OneOffWorktreeCutOffTests : IDisposable
{
    private static readonly string[] _identity = ["-c", "user.email=test@example.invalid", "-c", "user.name=test"];

    private readonly TempHome _home = new();
    private TempGitRepo? _repo;

    public void Dispose()
    {
        _repo?.Dispose();
        _home.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string FilterPid => Path.Combine(_home.Path, "filter.pid");

    private string TreeOf(string name) => Path.Combine(_home.Path, "wt", name);

    [Fact]
    public async Task A_checkout_that_is_cut_off_leaves_no_tree_no_branch_and_no_git_that_still_writes()
    {
        var repo = await SlowRepo("sleep 60");

        await CutOff(repo, "fix-login");

        Assert.False(Directory.Exists(TreeOf("fix-login")), "the half-made tree is still there");
        Assert.DoesNotContain("fix-login", await repo.Git("worktree", "list", "--porcelain"), StringComparison.Ordinal);
        Assert.Empty(await repo.Git("branch", "--list", "fix-login*"));
        await AssertFilterEnds();
    }

    [Fact]
    public async Task A_checkout_that_is_cut_off_leaves_the_tree_and_the_branch_of_the_same_name_that_were_there()
    {
        var repo = await SlowRepo("sleep 60");
        _ = await repo.Git("worktree", "add", "-q", "--no-checkout", "-b", "fix-login", TreeOf("fix-login"));

        await CutOff(repo, "fix-login");

        Assert.True(Directory.Exists(TreeOf("fix-login")));
        Assert.False(Directory.Exists(TreeOf("fix-login-2")), "the half-made tree is still there");
        Assert.Equal("fix-login", await repo.Git("branch", "--list", "--format=%(refname:short)", "fix-login*"), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_checkout_that_is_cut_off_keeps_its_branch_once_that_has_a_commit_of_its_own()
    {
        var repo = await SlowRepo("sleep 60");
        var commit = await repo.Git([.. _identity, "commit-tree", "-p", "HEAD", "-m", "work", "HEAD^{tree}"]);

        await CutOff(repo, "fix-login", () => repo.Git("update-ref", "refs/heads/fix-login", commit));

        Assert.False(Directory.Exists(TreeOf("fix-login")), "the half-made tree is still there");
        Assert.Equal(commit, await repo.Git("rev-parse", "refs/heads/fix-login"), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_checkout_that_writes_no_file_for_the_quiet_time_is_given_up_and_says_how_to_go_on()
    {
        var repo = await SlowRepo("sleep 60");

        var made = await Sut(TimeSpan.FromSeconds(3)).Make(repo.Path, "fix-login", Token);

        Assert.True(made.IsError);
        Assert.Contains("no file was written for 3 s", made.Error.Message, StringComparison.Ordinal);
        Assert.Contains("start it again", made.Error.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(TreeOf("fix-login")), "the half-made tree is still there");
        Assert.Empty(await repo.Git("branch", "--list", "fix-login*"));
    }

    [Fact]
    public async Task A_checkout_that_takes_longer_than_the_quiet_time_but_still_writes_files_is_finished()
    {
        var repo = await SlowRepo("sleep 0.6", files: 10);

        var made = await Sut(TimeSpan.FromSeconds(3)).Make(repo.Path, "fix-login", Token);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        Assert.Equal(10, Directory.GetFiles(made.Value.Path, "*.slow").Length);
    }

    /// <summary>Makes the worktree and cancels while git's filter holds the checkout.</summary>
    private async Task CutOff(TempGitRepo repo, string name, Func<Task>? before = null)
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var making = Sut().Make(repo.Path, name, caller.Token).AsTask();
        while (!making.IsCompleted && !File.Exists(FilterPid))
        {
            await Task.Delay(20, Token);
        }

        Assert.False(making.IsCompleted, "the checkout ended before it was cut off");
        await (before?.Invoke() ?? Task.CompletedTask);
        await caller.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => making);
    }

    /// <summary>The filter is a grandchild of 'git worktree add': it ends only when the whole tree of processes was ended.</summary>
    private async Task AssertFilterEnds()
    {
        var pid = int.Parse(await File.ReadAllTextAsync(FilterPid, Token), CultureInfo.InvariantCulture);
        try
        {
            using var filter = Process.GetProcessById(pid);
            await filter.WaitForExitAsync(Token).WaitAsync(TimeSpan.FromSeconds(10), Token);
        }
        catch (ArgumentException)
        {
            // it is gone already
        }
    }

    private OneOffWorktrees Sut(TimeSpan? quiet = null)
    {
        var toolkit = Path.Combine(_home.Path, "toolkit");
        var shared = Directory.CreateDirectory(Path.Combine(toolkit, "skills", "_shared")).FullName;
        File.WriteAllText(Path.Combine(shared, "worktree-path.sh"), $"#!/usr/bin/env bash\nprintf '%s\\n' \"{TreeOf("$1")}\"\n");
        return new OneOffWorktrees(new GitWorktrees(), name => name == "AW_TOOLKIT" ? toolkit : null, quiet);
    }

    /// <summary>A repo with 'a.txt' and <paramref name="files"/> files '*.slow', each held by <paramref name="hold"/> while git checks it out.</summary>
    private async Task<TempGitRepo> SlowRepo(string hold, int files = 1)
    {
        _repo = await TempGitRepo.Create();
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, ".gitattributes"), "*.slow filter=slow\n", Token);
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "a.txt"), "a\n", Token);
        for (var i = 0; i < files; i++)
        {
            await File.WriteAllTextAsync(Path.Combine(_repo.Path, string.Create(CultureInfo.InvariantCulture, $"b{i}.slow")), "b\n", Token);
        }

        _ = await _repo.Git("add", "-A");
        _ = await _repo.Git([.. IsolatedGit.NoHooks, .. _identity, "commit", "-q", "-m", "files"]);
        _ = await _repo.Git("config", "filter.slow.smudge", $"echo $$ > '{FilterPid}.new'; mv '{FilterPid}.new' '{FilterPid}'; {hold}; cat");
        return _repo;
    }
}
