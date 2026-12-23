using System.Diagnostics;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The Step's pre-push hook, against a real temp repo: pushes pass, except to the default branch or past the secret scan (LN-LCH1).</summary>
[Lane(TestLane.Integration)]
public sealed class PrePushGuardTests : IDisposable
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
    public async Task A_missing_hook_is_installed_and_lets_a_scanned_branch_push_through()
    {
        var repo = await Repo();

        var error = await PrePushGuard.Install(repo.Path, Token);

        Assert.Null(error);
        var (exit, _) = await RunHook(HookPath(repo), worktree: "/work/wt", pushed: "refs/heads/work", scanExit: 0);
        Assert.Equal(0, exit);
    }

    [Theory]
    [InlineData("refs/heads/main")]
    [InlineData("refs/heads/master")]
    public async Task A_Step_does_not_push_straight_to_the_default_branch(string branch)
    {
        var repo = await Repo();
        _ = await PrePushGuard.Install(repo.Path, Token);

        var (exit, error) = await RunHook(HookPath(repo), worktree: "/work/wt", pushed: branch, scanExit: 0);

        Assert.Equal(1, exit);
        Assert.Contains("push a branch and open a pull request", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_push_the_secret_scan_does_not_pass_is_refused()
    {
        var repo = await Repo();
        _ = await PrePushGuard.Install(repo.Path, Token);

        var (exit, error) = await RunHook(HookPath(repo), worktree: "/work/wt", pushed: "refs/heads/work", scanExit: 1);

        Assert.Equal(1, exit);
        Assert.Contains("the secret scan did not pass", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_old_hook_that_refused_every_push_is_replaced()
    {
        var repo = await Repo();
        var hook = HookPath(repo);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(hook)!);
        await File.WriteAllTextAsync(hook, "#!/bin/sh\n# aw-sindri pre-push guard (LN-LCH1)\nexit 1\n", Token);

        _ = await PrePushGuard.Install(repo.Path, Token);

        Assert.Equal(0, (await RunHook(hook, worktree: "/work/wt", pushed: "refs/heads/work", scanExit: 0)).Exit);
    }

    [Fact]
    public async Task The_hook_lets_the_owner_push_where_no_worktree_variable_is_set()
    {
        var repo = await Repo();
        _ = await PrePushGuard.Install(repo.Path, Token);

        Assert.Equal(0, (await RunHook(HookPath(repo), worktree: null, pushed: "refs/heads/main", scanExit: 1)).Exit);
    }

    // why: the hook exits without reading where no worktree variable is set; far more refs than a pipe holds make that write fail every time, not once in many runs
    [Fact]
    public async Task The_hook_that_reads_nothing_still_passes_a_push_of_very_many_refs()
    {
        var repo = await Repo();
        _ = await PrePushGuard.Install(repo.Path, Token);

        Assert.Equal(0, (await RunHook(HookPath(repo), worktree: null, pushed: "refs/heads/main", scanExit: 1, refs: 5000)).Exit);
    }

    [Fact]
    public async Task Our_own_hook_is_installed_again_without_error()
    {
        var repo = await Repo();
        _ = await PrePushGuard.Install(repo.Path, Token);

        Assert.Null(await PrePushGuard.Install(repo.Path, Token));
    }

    [Fact]
    public async Task A_foreign_hook_is_never_overwritten_and_the_Step_still_launches()
    {
        var repo = await Repo();
        var hook = HookPath(repo);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(hook)!);
        await File.WriteAllTextAsync(hook, "#!/bin/sh\necho mine\n", Token);

        var error = await PrePushGuard.Install(repo.Path, Token);

        Assert.Null(error);
        Assert.Equal("#!/bin/sh\necho mine\n", await File.ReadAllTextAsync(hook, Token));
    }

    [Fact]
    public async Task A_linked_worktree_gets_the_hook_in_the_shared_hooks_directory()
    {
        var repo = await Repo();
        var worktree = Path.Combine(repo.Path, ".claude", "worktrees", "step-1");
        _ = await repo.Git("worktree", "add", "--detach", worktree);

        var error = await PrePushGuard.Install(worktree, Token);

        Assert.Null(error);
        Assert.True(File.Exists(HookPath(repo)));
    }

    [Fact]
    public async Task A_directory_that_is_not_a_repo_is_left_alone()
    {
        using var temp = new TempHome();

        Assert.Null(await PrePushGuard.Install(temp.Path, Token));
    }

    [Fact]
    public async Task An_empty_foreign_hook_is_never_overwritten()
    {
        var repo = await Repo();
        var hook = HookPath(repo);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(hook)!);
        await File.WriteAllTextAsync(hook, string.Empty, Token);

        var error = await PrePushGuard.Install(repo.Path, Token);

        Assert.Null(error);
        Assert.Equal(string.Empty, await File.ReadAllTextAsync(hook, Token));
    }

    [Fact]
    public async Task Concurrent_installs_across_many_tasks_never_fail_with_SND_LAUNCH_022_or_leave_temp_files()
    {
        var repo = await Repo();
        var worktreeA = Path.Combine(repo.Path, ".claude", "worktrees", "step-a");
        var worktreeB = Path.Combine(repo.Path, ".claude", "worktrees", "step-b");
        _ = await repo.Git("worktree", "add", "--detach", worktreeA);
        _ = await repo.Git("worktree", "add", "--detach", worktreeB);
        string[] targets = [repo.Path, worktreeA, worktreeB];

        var results = await Task.WhenAll(Enumerable.Range(0, 24).Select(i => PrePushGuard.Install(targets[i % targets.Length], Token).AsTask()));

        Assert.All(results, Assert.Null);
        var hook = HookPath(repo);
        Assert.True(File.Exists(hook));
        Assert.Equal(1, (await RunHook(hook, worktree: "/work/wt", pushed: "refs/heads/main", scanExit: 0)).Exit);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(hook)!, ".pre-push.*.tmp"));
    }

    [Fact]
    public async Task Concurrent_readers_never_observe_an_empty_or_partial_hook_during_repeated_atomic_reinstalls()
    {
        using var temp = new TempHome();
        var hooksDir = Path.Combine(temp.Path, "hooks");
        _ = Directory.CreateDirectory(hooksDir);
        var hook = Path.Combine(hooksDir, "pre-push");
        Assert.Null(await PrePushGuard.InstallAt(hooksDir, Token));

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var sawPartial = 0;
        var readers = Enumerable.Range(0, 4).Select(_ => WatchHook(hook, () => Interlocked.Increment(ref sawPartial), stop.Token)).ToArray();

        // Force repeated atomic rewrites by writing an older marker-bearing hook before each batch of parallel installs.
        for (var round = 0; round < 15; round++)
        {
            var oldTemp = Path.Combine(hooksDir, ".seed-" + round.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".tmp");
            await File.WriteAllTextAsync(oldTemp, "#!/bin/sh\n# aw-sindri pre-push guard (LN-LCH1)\nexit 0\n", Token);
            File.Move(oldTemp, hook, overwrite: true);

            var batch = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => PrePushGuard.InstallAt(hooksDir, Token).AsTask()));
            Assert.All(batch, Assert.Null);
        }

        await stop.CancelAsync();
        await Task.WhenAll(readers);

        Assert.Equal(0, Volatile.Read(ref sawPartial));
        Assert.Empty(Directory.GetFiles(hooksDir, ".pre-push.*.tmp"));
    }

    [Fact]
    public async Task A_worktree_relative_hooks_path_is_git_excluded_so_git_status_stays_clean()
    {
        var repo = await Repo();
        _ = await repo.Git("config", "core.hooksPath", ".husky/_");

        var error = await PrePushGuard.Install(repo.Path, Token);

        Assert.Null(error);
        Assert.True(File.Exists(Path.Combine(repo.Path, ".husky", "_", "pre-push")));
        var status = await repo.Git("status", "--porcelain");
        Assert.Equal(string.Empty, status.Trim());
    }

    private static Task WatchHook(string hook, Action onPartial, CancellationToken ct) => Task.Run(async () =>
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var content = await File.ReadAllTextAsync(hook, ct);
                if (!content.Contains("# aw-sindri pre-push guard (LN-LCH1)", StringComparison.Ordinal))
                {
                    onPartial();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // expected when readers stop
        }
    }, Token);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string HookPath(TempGitRepo repo) => Path.Combine(repo.Path, ".git", "hooks", "pre-push");

    // Runs the hook as git does, with a stub 'sindri' on PATH that answers the scan with scanExit.
    private static async Task<(int Exit, string Error)> RunHook(string hook, string? worktree, string pushed, int scanExit, int refs = 1)
    {
        using var bin = new TempHome();
        var stub = Path.Combine(bin.Path, "sindri");
        await File.WriteAllTextAsync(stub, "#!/bin/sh\nexit " + scanExit.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n", Token);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(stub, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var start = new ProcessStartInfo("sh", [hook, "origin", "url"]) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardError = true };
        _ = start.Environment.Remove("AW_SINDRI_WORKTREE");
        start.Environment["PATH"] = bin.Path + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
        if (worktree is not null)
        {
            start.Environment["AW_SINDRI_WORKTREE"] = worktree;
        }

        using var process = Process.Start(start)!;   // why: Start returns a process for a command it found
        var error = process.StandardError.ReadToEndAsync(Token);
        try
        {
            await process.StandardInput.WriteAsync(string.Concat(Enumerable.Repeat($"refs/heads/work {new string('1', 40)} {pushed} {new string('0', 40)}\n", refs)));
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // why: a hook may exit before it reads every ref, and git ignores that broken pipe too; the exit code and the error text still judge the hook
        }
        await process.WaitForExitAsync(Token);
        return (process.ExitCode, await error);
    }

    private async Task<TempGitRepo> Repo()
    {
        var repo = await TempGitRepo.Create();
        _repos.Add(repo);
        return repo;
    }
}
