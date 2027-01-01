using System.Diagnostics;
using Aw.Kernel.Testing;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Workflow.Effects;

/// <summary>A throwaway git repo with one empty commit on 'main', with no global or system git config.</summary>
public sealed class TempGitRepo : IDisposable
{
    private readonly TempHome _temp = new();

    private TempGitRepo()
    {
        Path = System.IO.Path.Combine(_temp.RealPath, "repo");
        _ = Directory.CreateDirectory(Path);
    }

    /// <summary>The checkout.</summary>
    public string Path { get; }

    /// <summary>A repo with one commit (<paramref name="commits"/> 0 leaves it empty).</summary>
    public static async Task<TempGitRepo> Create(int commits = 1)
    {
        var repo = new TempGitRepo();
        _ = await repo.Git(IsolatedGit.Init("-b", "main"));
        for (var i = 0; i < commits; i++)
        {
            _ = await repo.Git([.. IsolatedGit.NoHooks, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", "init"]);
        }

        return repo;
    }

    public void Dispose() => _temp.Dispose();

    /// <summary>Runs git in the repo; asserts it exits 0 and returns its trimmed output.</summary>
    public async Task<string> Git(params string[] args)
    {
        var (exit, output, error) = await Run(args);
        Assert.True(exit == 0, $"git {string.Join(' ', args)}: {error}");
        return output;
    }

    /// <summary>Runs git in the repo and returns its exit code, output and error.</summary>
    public Task<(int Exit, string Output, string Error)> Run(params string[] args) => RunIn(Path, args);

    /// <summary>Runs git in <paramref name="directory"/> (a worktree of the repo, say) and asserts it exits 0.</summary>
    public static async Task GitIn(string directory, params string[] args)
    {
        var (exit, _, error) = await RunIn(directory, args);
        Assert.True(exit == 0, $"git {string.Join(' ', args)}: {error}");
    }

    /// <summary><see cref="GitIn"/> with a test author, for a command that commits.</summary>
    public static Task GitAs(string directory, params string[] args) => GitIn(directory, ["-c", "user.email=test@example.invalid", "-c", "user.name=test", .. args]);

    /// <summary>Runs git in <paramref name="directory"/>, asserts it exits 0 and returns its trimmed output.</summary>
    public static async Task<string> GitOut(string directory, params string[] args)
    {
        var (exit, output, error) = await RunIn(directory, args);
        Assert.True(exit == 0, $"git {string.Join(' ', args)}: {error}");
        return output;
    }

    private static async Task<(int Exit, string Output, string Error)> RunIn(string directory, string[] args)
    {
        var start = new ProcessStartInfo("git", ["-C", directory, .. args]) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var name in start.Environment.Keys.Where(static k => k.StartsWith("GIT_", StringComparison.Ordinal)).ToList())
        {
            _ = start.Environment.Remove(name);
        }

        _ = start.Environment.Remove("EMAIL");
        start.Environment["GIT_CONFIG_GLOBAL"] = "/dev/null";
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        // why: maintenance.auto=false stops detached 'git maintenance run --auto' from blocking worktree remove (SND-WT-007);
        // user.useConfigOnly=true with a default test identity keeps commits independent of host OS GECOS (macOS vs Linux CI) without writing to .git/config
        start.Environment["GIT_CONFIG_COUNT"] = "5";
        start.Environment["GIT_CONFIG_KEY_0"] = "maintenance.auto";
        start.Environment["GIT_CONFIG_VALUE_0"] = "false";
        start.Environment["GIT_CONFIG_KEY_1"] = "user.useConfigOnly";
        start.Environment["GIT_CONFIG_VALUE_1"] = "true";
        start.Environment["GIT_CONFIG_KEY_2"] = "user.name";
        start.Environment["GIT_CONFIG_VALUE_2"] = "test";
        start.Environment["GIT_CONFIG_KEY_3"] = "user.email";
        start.Environment["GIT_CONFIG_VALUE_3"] = "test@example.invalid";
        start.Environment["GIT_CONFIG_KEY_4"] = "commit.gpgsign";
        start.Environment["GIT_CONFIG_VALUE_4"] = "false";
        using var git = Process.Start(start)!;   // why: Start returns a process for a command it found
        var output = git.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = git.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await git.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (git.ExitCode, (await output).Trim(), await error);
    }
}
