using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// The worktree of a one-off session (agents spec §15.4). The folder comes from the toolkit's 'skills/_shared/worktree-path.sh' (one root per repo), the base is the repo's remote default branch (the local copy of origin/HEAD, no fetch, so as fresh as the last fetch; then origin/main, origin/master, local main, master, and only then HEAD: a main checkout parked on someone's feature branch or a stale commit must not seed a new session, #5511 PR 3), and the checkout is made by
/// <see cref="IWorktrees"/>, which forces only the remove of a half-written tree of its own. A name whose folder or branch exists gets '-2', '-3'. Makes in one repo run one at a time (#3472): the lock is keyed by the repo's git common dir,
/// which git gives as a real path, so two starts with the same name at once, through a symlink, or from a linked worktree of the same repo, can't both pass the name check and share one checkout.
/// 'rev-parse --path-format=absolute' needs git 2.31 or later. A make is given up when, from the 'worktree add' on, git wrote nothing for <paramref name="quiet"/>, or when it is not finished after <paramref name="ceiling"/> (the git folder's downloads are shared by the repo, so other git work there counts as writing). Then the half-made tree and its branch are removed.
/// </summary>
/// <param name="worktrees">Makes and removes the checkout.</param>
/// <param name="environment">Reads one environment variable (AW_TOOLKIT, HOME).</param>
/// <param name="quiet">How long a make may go on without writing a file; null for 60 s.</param>
/// <param name="ceiling">How long the checkout may take in all, looked at once per quiet time; null for 30 min.</param>
internal sealed class OneOffWorktrees(IWorktrees worktrees, Func<string, string?> environment, TimeSpan? quiet = null, TimeSpan? ceiling = null) : IOneOffWorktrees
{
    private const int Attempts = 20;
    private static readonly string[] _baseRefs = ["refs/remotes/origin/HEAD", "refs/remotes/origin/main", "refs/remotes/origin/master", "refs/heads/main", "refs/heads/master"];
    private static readonly TimeSpan _scriptBudget = TimeSpan.FromSeconds(10);
    private readonly TimeSpan _quiet = quiet ?? TimeSpan.FromSeconds(60);
    private readonly TimeSpan _ceiling = ceiling ?? TimeSpan.FromMinutes(30);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _repoLocks = new(StringComparer.Ordinal);

    public async ValueTask<Result<OneOffWorktree>> Make(string repoPath, string name, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var written = new StrongBox<Watched?>();
        var making = MakeOne(repoPath, name, written, limit.Token);
        var stopped = string.Empty;
        try
        {
            stopped = await StopWhenQuiet(making, written, limit).ConfigureAwait(false);
            var made = await making.ConfigureAwait(false);
            if (made.IsError && stopped.Length > 0)
            {
                return SindriErrors.WorktreeGitFailed.With($"{stopped}; {made.Error.Message}{Clearing(written.Value)} (fix: clear that, then start it again)");   // the tree had to stay
            }

            return made;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return SindriErrors.WorktreeGitFailed.With($"{stopped}, so it was stopped and nothing was left behind (fix: start it again)");
        }
    }

    // why: a one-off start never comes to this path again (it takes the next name), so the steps of the later refusal have to be said now
    private static string Clearing(Watched? watched) =>
        watched is not null && HalfMadeWorktree.Why(watched.Folders[0]) is { } why ? $". {why}" : string.Empty;

    /// <summary>
    /// Waits for the make, and cancels it once the folders git writes in hold as many bytes as a <see cref="_quiet"/> ago, or the <see cref="_ceiling"/> has passed. One walk of them per <see cref="_quiet"/>. Both count from the 'worktree add' on, also while the tree's
    /// folder is still missing, as an add can hang before it makes one. Before that the make waits for another one in the repo, or runs git calls that have their own limit.
    /// </summary>
    /// <returns>Why it cancelled the make; empty when it did not.</returns>
    private async Task<string> StopWhenQuiet(Task making, StrongBox<Watched?> written, CancellationTokenSource limit)
    {
        long? before = null;
        while (await Task.WhenAny(making, Task.Delay(_quiet, limit.Token)).ConfigureAwait(false) != making)
        {
            if (limit.IsCancellationRequested)
            {
                break;   // the caller left: the make ends by itself
            }

            var watched = written.Value;
            var now = Written(watched);
            var over = watched is not null && Stopwatch.GetElapsedTime(watched.Since) >= _ceiling;
            if (over || (now is not null && now == before))
            {
                await limit.CancelAsync().ConfigureAwait(false);
                return over
                    ? string.Create(CultureInfo.InvariantCulture, $"the checkout was not finished in {_ceiling.TotalSeconds} s (what git-lfs downloaded is kept, so the next start has less to do)")
                    : string.Create(CultureInfo.InvariantCulture, $"no file was written for {_quiet.TotalSeconds} s");
            }

            before = now;
        }

        return string.Empty;
    }

    /// <summary>The bytes in the folders a running add writes in; null before it began.</summary>
    private static long? Written(Watched? watched) => watched is null
        ? null
        : watched.Folders.Sum(static f => WorktreeSizeCache.Walk(f, CancellationToken.None) ?? 0) + (Directory.Exists(watched.Folders[0]) ? 1 : 0);   // 0: not there, or files went away under the walk; 1: the tree's new folder counts as written

    private async Task<Result<OneOffWorktree>> MakeOne(string repoPath, string name, StrongBox<Watched?> written, CancellationToken cancellationToken)
    {
        var repo = await GitProcess.Run(repoPath, ["rev-parse", "--path-format=absolute", "--git-common-dir", "HEAD"], cancellationToken).ConfigureAwait(false);
        var lines = repo.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (repo.Exit != 0 || lines.Length != 2)
        {
            return SindriErrors.WorktreeGitFailed.With($"git rev-parse HEAD failed in {repoPath}: {repo.Error.Trim()}");
        }

        var gate = _repoLocks.GetOrAdd(lines[0], _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await MakeLocked((repoPath, lines[0]), await BaseFor(repoPath, lines[1], cancellationToken).ConfigureAwait(false), name, written, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = gate.Release();
        }
    }

    // why: the repo's HEAD is whatever the main checkout happens to sit on (a feature branch, a stale commit); a one-off session starts from the remote default, with HEAD only as the last resort
    private static async ValueTask<string> BaseFor(string repoPath, string head, CancellationToken cancellationToken)
    {
        foreach (var candidate in _baseRefs)
        {
            var found = await GitProcess.Run(repoPath, ["rev-parse", "--verify", "--quiet", candidate + "^{commit}"], cancellationToken).ConfigureAwait(false);
            if (found.Exit == 0 && found.Output.Trim() is { Length: > 0 } sha)
            {
                return sha;
            }
        }

        return head;
    }

    private async ValueTask<Result<OneOffWorktree>> MakeLocked((string Path, string GitFolder) repo, string head, string name, StrongBox<Watched?> written, CancellationToken cancellationToken)
    {
        var repoPath = repo.Path;
        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            var candidate = attempt == 1 ? name : string.Create(CultureInfo.InvariantCulture, $"{name}-{attempt}");
            var path = await PathFor(repoPath, candidate, cancellationToken).ConfigureAwait(false);
            if (path.IsError)
            {
                return path.Error;
            }

            var branch = await GitProcess.Run(repoPath, ["rev-parse", "--verify", "--quiet", "refs/heads/" + candidate], cancellationToken).ConfigureAwait(false);
            if (branch.Exit == 0 || Directory.Exists(path.Value))
            {
                continue;
            }

            string[] folders = [path.Value, Path.Combine(repo.GitFolder, "lfs"), Path.Combine(repo.GitFolder, "objects", "pack")];   // why: git-lfs and a partial clone download into the git folder before a file reaches the tree
            var request = new WorktreeRequest(repoPath, head, candidate, path.Value) { Adding = () => written.Value = new Watched(folders, Stopwatch.GetTimestamp()) };
            var made = await worktrees.Create(request, cancellationToken).ConfigureAwait(false);
            return made.IsError ? made.Error : new OneOffWorktree(made.Value.Path, made.Value.Branch);
        }

        return SindriErrors.WorktreeConflict.With($"{name} and its {Attempts} numbered forms all exist in {repoPath}");
    }

    /// <summary>The folders a running 'worktree add' writes in, and when it began.</summary>
    private sealed record Watched(string[] Folders, long Since);

    public ValueTask<Result<Unit>> Remove(string path, CancellationToken cancellationToken) => worktrees.Remove(path, cancellationToken);

    public async ValueTask<string> StatusSummary(string path, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(path))
        {
            return string.Empty;
        }

        var status = await GitProcess.RunKeepingSystemConfig(path, ["--no-optional-locks", "status", "--short", "--untracked-files=all"], cancellationToken).ConfigureAwait(false);
        return status.Exit == 0 ? string.Join('\n', status.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(10)) : string.Empty;
    }

    private async ValueTask<Result<string>> PathFor(string repoPath, string name, CancellationToken cancellationToken)
    {
        var toolkit = environment("AW_TOOLKIT") is { Length: > 0 } set ? set : Path.Combine(environment("HOME") ?? string.Empty, ".agentic-workflow", "toolkit");
        var script = Path.Combine(toolkit, "skills", "_shared", "worktree-path.sh");
        if (!File.Exists(script))
        {
            return SindriErrors.WorktreeInvalid.With($"{script} is missing (fix: ./setup.sh)");
        }

        var start = ChildEnvironment.Start("bash", [script, name]);
        start.WorkingDirectory = repoPath;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        try
        {
            using var process = Process.Start(start) ?? throw new Win32Exception("bash did not start");
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(_scriptBudget);
            return await ScriptAnswer(process, deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return SindriErrors.WorktreeInvalid.With($"{script} didn't answer within 10 s (fix: start it again)");
        }
        catch (Win32Exception e)
        {
            return SindriErrors.WorktreeInvalid.With($"bash can't run: {e.Message}");
        }
    }

    /// <summary>The path the script prints, or its refusal. A script that is cut off is ended with everything it started.</summary>
    private static async Task<Result<string>> ScriptAnswer(Process process, CancellationToken cancellationToken)
    {
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            var path = (await output.ConfigureAwait(false)).Trim();
            return process.ExitCode == 0 && path.StartsWith('/')
                ? path
                : SindriErrors.WorktreeInvalid.With($"worktree-path.sh refused: {(await error.ConfigureAwait(false)).Trim()}");
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }
    }
}
