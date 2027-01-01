using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Infrastructure.Worktrees;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// Worktrees through the clove CLI (a copy-on-write clone of a repo clove manages). Create runs 'clove new --no-fetch --no-cd --no-setup --json' at the caller's path, starting a new branch at
/// the 40-hex base; the clone it reports must be at that path and that commit, or it is SND-WT-002 and left as it is. Remove refuses a clone with uncommitted, untracked or unpushed work
/// (SND-WT-004) before clove sees it, then runs 'clove remove --keep-branch --keep-forks', so a branch and a fork are never dropped and clove never asks. Every argument list ends its options
/// with '--'. Resolve is git's: clove has no lookup of its own.
/// </summary>
/// <param name="git">The git worktrees Resolve goes to.</param>
/// <param name="clove">The clove executable (a path or a name on PATH).</param>
/// <param name="trust">The agent CLI's trust list, which a removed clone leaves; null leaves it alone.</param>
internal sealed class CloveWorktrees(IWorktrees git, string clove = "clove", IAgentTrust? trust = null) : IWorktrees
{
    // A clone is a copy, not a checkout, but setup off and no fetch still leave clove a disk copy to make: it ends with the caller's cancellation, never cut off half-made.
    private static readonly TimeSpan _budget = Timeout.InfiniteTimeSpan;

    public async ValueTask<Result<WorktreeCheckout>> Create(WorktreeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Validate() is { } invalid)
        {
            return invalid;
        }

        var made = await Run(request.RepoRoot, ["new", "--no-fetch", "--no-cd", "--no-setup", "--json", "--path", request.Path, "--base", request.BaseCommit, "--", request.Branch], cancellationToken).ConfigureAwait(false);
        if (made.Exit != 0)
        {
            return SindriErrors.WorktreeGitFailed.With($"clove new {request.Branch} failed in {request.RepoRoot}: {Reason(made)}");
        }

        if (ClonePath(made.Output) is not { } path)
        {
            return SindriErrors.WorktreeGitFailed.With($"clove new {request.Branch} printed no clone path: {Shown(made.Output)}");
        }

        if (!string.Equals(Normal(path), Normal(request.Path), StringComparison.Ordinal))
        {
            return SindriErrors.WorktreeConflict.With($"clove made the clone at {path}, not at {request.Path}; it was left as it is (clove places a clone at a given folder on macOS only)");
        }

        var head = await GitProcess.Run(request.Path, ["rev-parse", "--verify", "--quiet", "HEAD^{commit}"], cancellationToken, hardened: true).ConfigureAwait(false);
        var branch = await GitProcess.Run(request.Path, ["symbolic-ref", "--quiet", "--short", "HEAD"], cancellationToken, hardened: true).ConfigureAwait(false);
        return head.Exit == 0 && string.Equals(head.Output, request.BaseCommit, StringComparison.Ordinal) && string.Equals(branch.Output, request.Branch, StringComparison.Ordinal)
            ? new WorktreeCheckout(request.Path, request.BaseCommit, request.Branch)
            : SindriErrors.WorktreeConflict.With($"{request.Path} is a clone of {(branch.Output.Length > 0 ? branch.Output : "a detached HEAD")} at {(head.Output.Length > 0 ? head.Output : "no commit")}, not of {request.Branch} at {request.BaseCommit}; nothing is reset");
    }

    public ValueTask<Result<string>> Resolve(string repoRoot, string branch, CancellationToken cancellationToken) => git.Resolve(repoRoot, branch, cancellationToken);

    public ValueTask<Result<Unit>> Remove(string path, CancellationToken cancellationToken) =>
        Remove(path, allowUnpushed: false, cancellationToken);

    public async ValueTask<Result<Unit>> Remove(string path, bool allowUnpushed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!Path.IsPathRooted(path))
        {
            return SindriErrors.WorktreeInvalid.With("Path must be an absolute path");
        }

        if (!Directory.Exists(path))
        {
            if (trust is not null)
            {
                _ = await trust.Untrust(path, CancellationToken.None).ConfigureAwait(false);
            }

            return Results.Ok();
        }

        if (await Unsafe(path, allowUnpushed, cancellationToken).ConfigureAwait(false) is { } kept)
        {
            return kept;
        }

        var removed = await Run(path, ["remove", "--keep-branch", "--keep-forks", "--json", "--", path], cancellationToken).ConfigureAwait(false);
        if (removed.Exit == 0)
        {
            if (trust is not null)
            {
                _ = await trust.Untrust(path, CancellationToken.None).ConfigureAwait(false);
            }

            return Results.Ok();
        }

        return removed.Error.Contains("uncommitted", StringComparison.OrdinalIgnoreCase) || removed.Error.Contains("unpushed", StringComparison.OrdinalIgnoreCase)
            ? Dirty(path, "clove kept it: " + Reason(removed))
            : SindriErrors.WorktreeGitFailed.With($"clove remove {path} failed: {Reason(removed)}");
    }

    /// <summary>Why the clone must stay: uncommitted or untracked files, or (unless <paramref name="allowUnpushed"/> is true because HEAD matched a merged PR's head commit) commits no remote branch has. Null when it can go.</summary>
    private static async Task<Error?> Unsafe(string path, bool allowUnpushed, CancellationToken cancellationToken)
    {
        var status = await GitProcess.RunKeepingSystemConfig(path, ["--no-optional-locks", "status", "--porcelain", "--untracked-files=all"], cancellationToken).ConfigureAwait(false);
        if (status.Exit != 0)
        {
            return SindriErrors.WorktreeGitFailed.With($"{path} is not a git worktree, or its status can't be read: {Reason(status)}");
        }

        var dirty = status.Output.Length > 0 ? Dirty(path, "it has uncommitted or untracked files") : null;
        if (await WorktreeUnfinished.Judge(path, dirty, cancellationToken).ConfigureAwait(false) is { } kept)
        {
            return kept;
        }

        if (allowUnpushed)
        {
            return null;
        }

        var unpushed = await GitProcess.Run(path, ["rev-list", "--count", "HEAD", "--not", "--remotes"], cancellationToken, hardened: true).ConfigureAwait(false);
        if (unpushed.Exit != 0 || !int.TryParse(unpushed.Output, NumberStyles.None, CultureInfo.InvariantCulture, out var commits))
        {
            return SindriErrors.WorktreeGitFailed.With($"the unpushed commits of {path} can't be counted: {Reason(unpushed)}");
        }

        return commits > 0 ? Dirty(path, string.Create(CultureInfo.InvariantCulture, $"it has {commits} commit{(commits == 1 ? string.Empty : "s")} no remote branch holds; push them first")) : null;
    }

    private static Error Dirty(string path, string why) => SindriErrors.WorktreeDirty.With($"{path} was left as it is: {why}");

    /// <summary>The 'path' of clove's JSON answer, or null when it has none.</summary>
    internal static string? ClonePath(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("path", out var path) && path.ValueKind == JsonValueKind.String && path.GetString() is { Length: > 0 } value
                ? value
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task<GitRun> Run(string directory, string[] args, CancellationToken cancellationToken)
    {
        var start = ChildEnvironment.Start(clove, ["-C", directory, .. args], new Dictionary<string, string?>(StringComparer.Ordinal) { ["LC_ALL"] = "C", ["GIT_TERMINAL_PROMPT"] = "0" });
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.RedirectStandardInput = true;   // why: clove asks at a terminal; with no terminal it refuses instead of waiting
        Process? process;
        try
        {
            process = Process.Start(start);
        }
        catch (Win32Exception e) // boundary: no clove on PATH is an expected failure the caller reports
        {
            return new GitRun(-1, string.Empty, $"clove can't run: {e.Message}");
        }

        using (process)
        {
            if (process is null)
            {
                return new GitRun(-1, string.Empty, "clove didn't start");
            }

            process.StandardInput.Close();
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(_budget);
            try
            {
                var output = process.StandardOutput.ReadToEndAsync(deadline.Token);
                var error = process.StandardError.ReadToEndAsync(deadline.Token);
                await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
                return new GitRun(process.ExitCode, (await output.ConfigureAwait(false)).Trim(), await error.ConfigureAwait(false));
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);   // never leave clove running
                throw;
            }
        }
    }

    private static string Reason(GitRun run) => run.Error.Trim().Length > 0 ? run.Error.Trim() : "exit " + run.Exit.ToString(CultureInfo.InvariantCulture);

    private static string Shown(string output) => output.Length > 200 ? output[..200] + "…" : output;

    private static string Normal(string path) => (RealPath.Of(path) ?? path).TrimEnd('/');
}
