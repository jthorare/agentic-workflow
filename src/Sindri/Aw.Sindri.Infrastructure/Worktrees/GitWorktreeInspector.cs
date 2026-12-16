using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// Reads worktrees through git and the folder, and never changes one. A status that can't be read counts as dirty and a branch that can't be read as not merged, so a doubt keeps a tree. 'Merged' means the
/// branch moved off its base and its tip is in origin/main, origin/master, main or master (so every commit is pushed); a branch still at its base is not merged, whatever main did since.
/// </summary>
internal sealed class GitWorktreeInspector : IWorktreeInspector
{
    private static readonly string[] _mains = ["refs/remotes/origin/main", "refs/remotes/origin/master", "refs/heads/main", "refs/heads/master"];

    public async ValueTask<bool> IsBranchName(string repoRoot, string branch, CancellationToken cancellationToken)
    {
        if (branch.StartsWith('-'))
        {
            return false;
        }

        return (await GitProcess.Run(repoRoot, ["check-ref-format", "--branch", branch], cancellationToken).ConfigureAwait(false)).Exit == 0;
    }

    public bool IsContained(string root, string path)
    {
        var realRoot = RealPath.Of(root);
        var real = RealPath.Of(path);
        if (realRoot is null || real is null)
        {
            return false;
        }

        var prefix = realRoot.TrimEnd('/') + "/";
        return real.StartsWith(prefix, StringComparison.Ordinal) && real.Length > prefix.Length && !real[prefix.Length..].Contains('/', StringComparison.Ordinal);
    }

    public async ValueTask<WorktreeState> Inspect(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        if (!Directory.Exists(worktree.Path))
        {
            return new WorktreeState(Exists: false, Dirty: false, Merged: false);
        }

        var status = await GitProcess.Run(worktree.Path, ["status", "--porcelain", "--untracked-files=all"], cancellationToken).ConfigureAwait(false);
        var dirty = status.Exit != 0 || status.Output.Trim().Length > 0;
        return new WorktreeState(Exists: true, dirty, await Merged(worktree, cancellationToken).ConfigureAwait(false));
    }

    private static async ValueTask<bool> Merged(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        var tip = await GitProcess.Run(worktree.RepoRoot, ["rev-parse", "--verify", "--quiet", "refs/heads/" + worktree.Branch + "^{commit}"], cancellationToken).ConfigureAwait(false);
        var sha = tip.Output.Trim();
        if (tip.Exit != 0 || sha.Length != 40 || string.Equals(sha, worktree.BaseCommit, StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var main in _mains)
        {
            var inside = await GitProcess.Run(worktree.RepoRoot, ["merge-base", "--is-ancestor", sha, main], cancellationToken).ConfigureAwait(false);
            if (inside.Exit == 0)
            {
                return true;
            }
        }

        return false;
    }

    public ValueTask<string?> HeldBy(string path, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsLinux() || !Directory.Exists("/proc"))
        {
            return ValueTask.FromResult<string?>(null);
        }

        var prefix = Path.GetFullPath(path).TrimEnd('/');
        foreach (var process in Directory.EnumerateDirectories("/proc"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = Path.GetFileName(process);
            if (name.Length == 0 || !name.All(char.IsAsciiDigit))
            {
                continue;
            }

            var cwd = Cwd(process);
            if (cwd is not null && (string.Equals(cwd, prefix, StringComparison.Ordinal) || cwd.StartsWith(prefix + "/", StringComparison.Ordinal)))
            {
                return ValueTask.FromResult<string?>($"process {name} ({Comm(process)})");
            }
        }

        return ValueTask.FromResult<string?>(null);
    }

    private static string? Cwd(string process)
    {
        try
        {
            return new DirectoryInfo(process + "/cwd").LinkTarget;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;   // boundary: another user's process, or one that just ended
        }
    }

    private static string Comm(string process)
    {
        try
        {
            return File.ReadAllText(process + "/comm").Trim();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "?";   // boundary: the process ended between the two reads
        }
    }

    public async ValueTask<IReadOnlyList<UntrackedWorktree>> Untracked(string repoRoot, IReadOnlySet<string> tracked, CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        var listed = await GitProcess.Run(repoRoot, ["worktree", "list", "--porcelain"], cancellationToken).ConfigureAwait(false);
        if (listed.Exit == 0)
        {
            Listed(listed.Output, tracked, found);
        }

        var claude = Path.Combine(repoRoot, ".claude", "worktrees");
        if (Directory.Exists(claude))
        {
            foreach (var folder in Directory.EnumerateDirectories(claude).Select(static d => d.TrimEnd('/')).Where(d => !tracked.Contains(d)))
            {
                _ = found.TryAdd(folder, string.Empty);
            }
        }

        return [.. found.OrderBy(static f => f.Key, StringComparer.Ordinal).Select(static f => new UntrackedWorktree(f.Key, f.Value))];
    }

    /// <summary>Reads 'git worktree list --porcelain': the first entry is the main checkout and is left out, so are tracked ones.</summary>
    private static void Listed(string output, IReadOnlySet<string> tracked, Dictionary<string, string> found)
    {
        string? current = null;
        var first = true;
        foreach (var line in output.Split('\n'))
        {
            if (line.StartsWith("worktree ", StringComparison.Ordinal))
            {
                current = line["worktree ".Length..].TrimEnd('/');
                if (!first && !tracked.Contains(current))
                {
                    found[current] = string.Empty;
                }

                first = false;
            }
            else if (current is not null && line.StartsWith("branch refs/heads/", StringComparison.Ordinal) && found.ContainsKey(current))
            {
                found[current] = line["branch refs/heads/".Length..];
            }
        }
    }

    public async ValueTask<string> StatusSummary(string path, CancellationToken cancellationToken)
    {
        var status = await GitProcess.Run(path, ["status", "--short", "--untracked-files=all"], cancellationToken).ConfigureAwait(false);
        return status.Exit == 0 ? string.Join('\n', status.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(10)) : string.Empty;
    }
}
