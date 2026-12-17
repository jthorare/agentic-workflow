using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Tests.Sandbox.Bubblewrap;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Sandbox;

/// <summary>
/// A guard for issue 5377: the pre-push hook of the run area is the one a push runs, whatever the repo's and the worktree's own config say. The sandbox's git settings travel in
/// the environment, which git reads after every config file. 'git -c', a changed GIT_CONFIG_* variable and 'git push --no-verify' do get past it: docs/csharp/sindri-sandbox.md, "Known limit".
/// </summary>
[Lane(TestLane.Integration)]
[UnsupportedOSPlatform("windows")]
public sealed class SandboxPushHookConfigTests : IDisposable
{
    private const string RunAreaHook = "run-area-hook";
    private const string OtherHook = "other-hook";

    private readonly TempRunArea _area = new();

    private string Remote => _area.Root + "/remote.git";

    private string Worktree => _area.Root + "/wt";

    private string HooksDir => _area.Root + "/area/githooks";

    private string OtherHooksDir => _area.Root + "/other-hooks";

    public void Dispose() => _area.Dispose();

    [Fact]
    public async Task The_worktrees_own_config_does_not_move_a_push_to_another_hooks_folder()
    {
        using var repo = await Prepared();
        await TempGitRepo.GitIn(Worktree, "config", "core.hooksPath", OtherHooksDir);
        await TempGitRepo.GitIn(Worktree, "config", "--worktree", "core.hooksPath", OtherHooksDir);

        var (exit, error) = await Push(sandboxed: true);

        Assert.NotEqual(0, exit);
        Assert.Contains(RunAreaHook, error, StringComparison.Ordinal);
        Assert.DoesNotContain(OtherHook, error, StringComparison.Ordinal);
        Assert.Equal(string.Empty, await repo.Git("--git-dir", Remote, "for-each-ref"));
    }

    // Without the sandbox's settings the same config does move it, so the test above can fail.
    [Fact]
    public async Task The_same_config_moves_a_push_that_has_no_sandbox_settings()
    {
        using var repo = await Prepared();
        await TempGitRepo.GitIn(Worktree, "config", "--worktree", "core.hooksPath", OtherHooksDir);

        var (exit, error) = await Push(sandboxed: false);

        Assert.True(exit == 0, error);
        Assert.Contains(OtherHook, error, StringComparison.Ordinal);
        Assert.DoesNotContain(RunAreaHook, error, StringComparison.Ordinal);
    }

    // A repo with a linked worktree that may have its own config, an empty bare remote, and two hooks folders: the run area's, which refuses, and another one, which lets the push through.
    private async Task<TempGitRepo> Prepared()
    {
        var repo = await TempGitRepo.Create();
        _ = await repo.Git([.. IsolatedGit.Init("--bare"), Remote]);
        _ = await repo.Git("config", "extensions.worktreeConfig", "true");
        _ = await repo.Git([.. IsolatedGit.NoHooks, "worktree", "add", "-q", "-b", "work", Worktree]);
        WriteHook(HooksDir, RunAreaHook, exit: 1);
        WriteHook(OtherHooksDir, OtherHook, exit: 0);
        return repo;
    }

    // why: git starts the hook itself and has no retry for 'text file busy', so the fresh hook is started here until it runs once.
    private static void WriteHook(string directory, string name, int exit)
    {
        _ = Directory.CreateDirectory(directory);
        _ = ExecutableScript.Write(directory + "/pre-push", $"echo {name} >&2\nexit {exit.ToString(CultureInfo.InvariantCulture)}\n");
        using var process = ExecutableScript.StartWhenNotBusy(new ProcessStartInfo(directory + "/pre-push") { UseShellExecute = false });
        process.WaitForExit();
        Assert.Equal(exit, process.ExitCode);
    }

    private async Task<(int Exit, string Error)> Push(bool sandboxed)
    {
        var start = new ProcessStartInfo("git", ["-C", Worktree, "push", Remote, "HEAD:refs/heads/work"]) { UseShellExecute = false, RedirectStandardError = true };
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        start.Environment["GIT_CONFIG_GLOBAL"] = "/dev/null";
        if (sandboxed)
        {
            foreach (var variable in GitSettings.ToEnvironment(GitSettings.For(Worktree, HooksDir), "/dev/null"))
            {
                start.Environment[variable.Name] = variable.Value;
            }
        }

        using var git = Process.Start(start)!;   // why: Start returns a process for a command it found
        var error = await git.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await git.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (git.ExitCode, error);
    }
}
