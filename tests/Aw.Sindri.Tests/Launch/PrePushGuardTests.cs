using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A Step's push goes through: the pre-push guard an earlier Sindri installed is removed, and a push git rejects keeps the commit, against real temp repos.</summary>
[Lane(TestLane.Integration)]
public sealed class PrePushGuardTests : IDisposable
{
    // The hook as the earlier build wrote it.
    private const string OldGuard = "#!/bin/sh\n# aw-sindri pre-push guard (LN-LCH1)\nif [ -n \"${AW_SINDRI_WORKTREE:-x}\" ]; then\n  echo \"SND-LAUNCH-023: agent Steps can't push; Sindri pushes\" >&2\n  exit 1\nfi\n";

    private readonly List<TempGitRepo> _repos = [];

    public void Dispose()
    {
        foreach (var repo in _repos)
        {
            repo.Dispose();
        }
    }

    [Fact]
    public async Task The_old_guard_refuses_a_push_until_a_launch_removes_it_from_a_linked_worktrees_shared_hooks()
    {
        var repo = await Repo();
        var remote = await Remote(repo);
        var worktree = Path.Combine(repo.Path, ".claude", "worktrees", "step-1");
        _ = await repo.Git("worktree", "add", "--detach", worktree);
        var hook = await WriteHook(HookPath(repo), OldGuard);
        var (refused, _, error) = await repo.Run("push", "origin", "HEAD:refs/heads/work");
        Assert.NotEqual(0, refused);
        Assert.Contains("SND-LAUNCH-023", error, StringComparison.Ordinal);

        await PrePushGuard.Remove(worktree, Token);

        Assert.False(File.Exists(hook));
        await TempGitRepo.GitIn(worktree, "push", "origin", "HEAD:refs/heads/work");
        Assert.Equal(await repo.Git("rev-parse", "HEAD"), await TempGitRepo.GitOut(remote, "rev-parse", "refs/heads/work"));
    }

    [Fact]
    public async Task A_hook_that_is_not_Sindris_is_left_alone()
    {
        var repo = await Repo();
        var hook = await WriteHook(HookPath(repo), "#!/bin/sh\necho mine\n");

        await PrePushGuard.Remove(repo.Path, Token);

        Assert.Equal("#!/bin/sh\necho mine\n", await File.ReadAllTextAsync(hook, Token));
    }

    [Fact]
    public async Task A_rejected_push_keeps_the_local_commit_and_shows_gits_reason()
    {
        var repo = await Repo();
        var remote = await Remote(repo);
        _ = await WriteHook(Path.Combine(remote, "hooks", "pre-receive"), "#!/bin/sh\necho 'branch is protected' >&2\nexit 1\n");
        var head = await repo.Git("rev-parse", "HEAD");
        await PrePushGuard.Remove(repo.Path, Token);

        var (exit, _, error) = await repo.Run("push", "origin", "HEAD:refs/heads/work");

        Assert.NotEqual(0, exit);
        Assert.Contains("branch is protected", error, StringComparison.Ordinal);
        Assert.Equal(head, await repo.Git("rev-parse", "HEAD"));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string HookPath(TempGitRepo repo) => Path.Combine(repo.Path, ".git", "hooks", "pre-push");

    private static async Task<string> WriteHook(string path, string script)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, script, Token);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return path;
    }

    private async Task<string> Remote(TempGitRepo repo)
    {
        var remote = Path.Combine(repo.Path, ".git", "test-remote.git");
        _ = await repo.Git("init", "--bare", remote);
        _ = await repo.Git("remote", "add", "origin", remote);
        return remote;
    }

    private async Task<TempGitRepo> Repo()
    {
        var repo = await TempGitRepo.Create();
        _repos.Add(repo);
        return repo;
    }
}
