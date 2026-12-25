using System.ComponentModel;
using System.Diagnostics;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Workflow;

/// <summary>Runs git for the engine's adapters (the claim ref, the run diff): an argument list, never a shell string, each call bounded to 30 s and never left running.</summary>
internal static class GitProcess
{
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _endBudget = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Runs git in <paramref name="repository"/>. <paramref name="hardened"/> is for a folder the owner just picked and Sindri has not trusted: no fsmonitor and no hooks path ('-c core.fsmonitor= -c core.hooksPath=/dev/null') and no
    /// system config, so reading it runs nothing the folder brings. <paramref name="budget"/> replaces the 30 s bound (<see cref="Timeout.InfiniteTimeSpan"/> for a checkout that must never be cut off half-made).
    /// </summary>
    internal static Task<GitRun> Run(string repository, string[] args, CancellationToken cancellationToken, bool hardened = false, TimeSpan? budget = null) =>
        Execute(Start(repository, args, guarded: hardened, systemConfig: !hardened), budget ?? _budget, cancellationToken);

    /// <summary>A hardened <see cref="Run"/> that keeps the system config, for a read that must apply its content filters and ignore rules.</summary>
    internal static Task<GitRun> RunKeepingSystemConfig(string repository, string[] args, CancellationToken cancellationToken, TimeSpan? budget = null) =>
        Execute(Start(repository, args, guarded: true, systemConfig: true), budget ?? _budget, cancellationToken);

    private static ProcessStartInfo Start(string repository, string[] args, bool guarded, bool systemConfig)
    {
        string[] guard = guarded ? ["-c", "core.fsmonitor=", "-c", "core.hooksPath=/dev/null"] : [];
        var start = ChildEnvironment.Start("git", ["-C", repository, .. guard, .. args]);
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.Environment["LC_ALL"] = "C";   // git's messages are matched in English
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";   // never wait for a credential
        if (!systemConfig)
        {
            start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        }

        return start;
    }

    private static async Task<GitRun> Execute(ProcessStartInfo start, TimeSpan budget, CancellationToken cancellationToken)
    {
        Process? git;
        try
        {
            git = Process.Start(start);
        }
        catch (Win32Exception e) // boundary: no git on PATH is an expected failure the activity retries
        {
            return new GitRun(-1, string.Empty, $"git can't run: {e.Message}");
        }

        using (git)
        {
            return git is null ? new GitRun(-1, string.Empty, "git didn't start") : await Answer(git, budget, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<GitRun> Answer(Process git, TimeSpan budget, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(budget);
        var output = git.StandardOutput.ReadToEndAsync(CancellationToken.None);   // why: no token, they end when git and its children have closed them, which End waits for
        var error = git.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            await git.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            return new GitRun(git.ExitCode, (await output.WaitAsync(deadline.Token).ConfigureAwait(false)).Trim(), await error.WaitAsync(deadline.Token).ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            await End(git, output, error).ConfigureAwait(false);   // the budget or the caller's cancellation: never leave git running
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return new GitRun(-1, string.Empty, "git didn't answer within 30 s");
        }
    }

    /// <summary>Ends git and the processes it started ('git worktree add' writes the files in a child), and waits until they are gone: they write no file after this.</summary>
    private static async Task End(Process git, Task output, Task error)
    {
        git.Kill(entireProcessTree: true);
        try
        {
            await Task.WhenAll(git.WaitForExitAsync(CancellationToken.None), output, error).WaitAsync(_endBudget).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // a daemon that git left behind can hold its output open: it is not part of this call
        }
    }
}
