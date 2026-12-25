using System.Globalization;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// Reads worktrees through git and the folder, and never changes one. A status that can't be read counts as dirty, a HEAD that can't be read as not merged and commits that can't be counted as unpushed, so a
/// doubt keeps a tree. 'Merged' means the tree's checked-out commit (HEAD) has commits of its own and came into origin/main, origin/master, main or master through a merge commit: HEAD is in that branch and is not on any main branch's
/// first-parent chain. A tree still at its base, reset behind it, detached with unmerged commits, switched to an unmerged branch, or moved onto a newer commit of main (a fast-forward, 'git pull', a rebase with no work), is not merged, whatever main did since.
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

    public bool FolderExists(string path) => Directory.Exists(path);

    public string? HalfMade(string path) => HalfMadeWorktree.Why(path);

    public async ValueTask<WorktreeState> Inspect(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        if (!Directory.Exists(worktree.Path))
        {
            return new WorktreeState(Exists: false, Dirty: false, Merged: false);
        }

        // why no optional locks: a plain 'git status' locks the index to save what it refreshed; one that is cut off leaves 'index.lock' behind, and the next commit in that tree is refused
        var status = await GitProcess.RunKeepingSystemConfig(worktree.Path, ["--no-optional-locks", "status", "--porcelain", "--untracked-files=all"], cancellationToken).ConfigureAwait(false);
        var dirty = status.Exit != 0 || status.Output.Trim().Length > 0;
        return new WorktreeState(Exists: true, dirty, await Merged(worktree, cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<bool> Merged(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        // why HEAD in worktree.Path: a tree switched to another branch or detached with commits must be judged by what is checked out, not only by its recorded branch (issue 5027)
        if (await HeadCommit(worktree.Path, cancellationToken).ConfigureAwait(false) is not { } sha || string.Equals(sha, worktree.BaseCommit, StringComparison.Ordinal))
        {
            return false;
        }

        // A tip the base is not in (the branch was reset behind its base, or moved to another line) is not work on top of the base, however old a commit of main it is.
        var grew = await GitProcess.Run(worktree.RepoRoot, ["merge-base", "--is-ancestor", worktree.BaseCommit, sha], cancellationToken).ConfigureAwait(false);
        return grew.Exit == 0 && await MergedIntoAnyMain(worktree, sha, cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask<bool> MergedIntoAnyMain(ManagedWorktree worktree, string sha, CancellationToken cancellationToken)
    {
        var merged = false;
        foreach (var main in _mains)
        {
            var inside = await GitProcess.Run(worktree.RepoRoot, ["merge-base", "--is-ancestor", sha, main], cancellationToken).ConfigureAwait(false);
            // why: a git that gave no answer for a main branch is a doubt, and a doubt keeps the tree
            if (inside.Exit < 0 || (inside.Exit == 0 && await OnFirstParentChain(worktree, sha, main, cancellationToken).ConfigureAwait(false)))
            {
                return false;
            }

            merged |= inside.Exit == 0;
        }

        return merged;
    }

    /// <summary>
    /// Whether <paramref name="sha"/> is one of <paramref name="main"/>'s own commits since the worktree's base: a tip there is main itself (the branch was fast-forwarded or rebased onto it), not work
    /// that was merged. A list that can't be read counts as on the chain, so the tree is kept.
    /// </summary>
    private static async ValueTask<bool> OnFirstParentChain(ManagedWorktree worktree, string sha, string main, CancellationToken cancellationToken)
    {
        var chain = await GitProcess.Run(worktree.RepoRoot, ["rev-list", "--first-parent", main, "--not", worktree.BaseCommit], cancellationToken).ConfigureAwait(false);
        return chain.Exit != 0 || chain.Output.Split('\n').Any(line => string.Equals(line.Trim(), sha, StringComparison.Ordinal));
    }

    public async ValueTask<string?> Unpushed(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        if (string.Equals(worktree.Strategy, WorktreeSettings.Clove, StringComparison.Ordinal) || !Directory.Exists(worktree.Path))
        {
            return null;   // why: clove's own remove counts a clone's unpushed commits (CloveWorktrees.Unsafe), and a folder that is gone holds none
        }

        if (!Path.Exists(Path.Combine(worktree.Path, ".git")))
        {
            // why: 'git worktree remove' deletes '.git' first, so this is what one that was killed part-way leaves (issue 5497). Git can't check what is in it, so Sindri never deletes it.
            return $"it is no longer a git worktree: its '.git' is gone, as a remove that was cut off part-way leaves it. {await BranchFacts(worktree, cancellationToken).ConfigureAwait(false)} The files left in the folder can't be checked: whether they hold uncommitted work is unknown (fix: look at what is left, delete the folder yourself, then run sindri worktree remove {worktree.Ref} again)";
        }

        var upstream = await GitProcess.Run(worktree.Path, ["rev-parse", "--verify", "--quiet", "@{u}^{commit}"], cancellationToken).ConfigureAwait(false);
        string[] count = upstream.Exit == 0
            ? ["rev-list", "--count", "@{u}..HEAD"]
            : ["rev-list", "--count", "--ignore-missing", "HEAD", "--not", .. _mains, "--remotes"];   // why: 'git push origin <branch>' without -u sets no upstream, and the remote branch holds the commits all the same
        var counted = await GitProcess.Run(worktree.Path, count, cancellationToken).ConfigureAwait(false);
        if (counted.Exit != 0 || !int.TryParse(counted.Output.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var commits))
        {
            return "its unpushed commits can't be counted";
        }

        if (commits == 0)
        {
            return null;
        }

        var where = upstream.Exit == 0 ? "its upstream branch does not hold" : "no remote branch and no main branch holds";
        return string.Create(CultureInfo.InvariantCulture, $"it has {commits} commit{(commits == 1 ? string.Empty : "s")} {where}; push them first") + await WorktreeUnfinished.Line(worktree.Path, cancellationToken).ConfigureAwait(false);
    }

    // what the repo still knows of a leftover's branch; a fact git can't give is said as unknown, never as zero
    private static async ValueTask<string> BranchFacts(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        var tip = await GitProcess.Run(worktree.RepoRoot, ["rev-parse", "--verify", "--quiet", "refs/heads/" + worktree.Branch + "^{commit}"], cancellationToken).ConfigureAwait(false);
        var sha = tip.Output.Trim();
        if (tip.Exit != 0 || sha.Length != 40)
        {
            return tip.Exit == 1
                ? $"The branch {worktree.Branch} is gone from the repo, so its commits can't be looked up."
                : $"Whether the branch {worktree.Branch} still exists is unknown: git did not say.";
        }

        var counted = await GitProcess.Run(worktree.RepoRoot, ["rev-list", "--count", "--ignore-missing", sha, "--not", .. _mains, "--remotes"], cancellationToken).ConfigureAwait(false);
        return counted.Exit == 0 && int.TryParse(counted.Output.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var commits)
            ? string.Create(CultureInfo.InvariantCulture, $"The branch {worktree.Branch} still exists at {sha}, with {commits} commit{(commits == 1 ? string.Empty : "s")} that no remote branch and no main branch holds.")
            : $"The branch {worktree.Branch} still exists at {sha}; how many of its commits no remote holds is unknown: git could not count them.";
    }

    public bool HasGit(string path) => Path.Exists(Path.Combine(path, ".git"));

    public bool IsLeftover(string path)
    {
        try
        {
            return Directory.Exists(path) && !Path.Exists(Path.Combine(path, ".git")) && Directory.EnumerateFileSystemEntries(path).Any();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;   // boundary: a folder that can't be read is not called a leftover; git answers for it
        }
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
            // why: git lists a worktree by its real path, so a folder is keyed by its real path too; read through a checkout the profile names by a link, it would be listed a second time (issue 5446)
            foreach (var folder in Directory.EnumerateDirectories(claude).Select(RealPath.Normal).Where(d => !IsTracked(d, tracked)))
            {
                _ = found.TryAdd(folder, string.Empty);
            }
        }

        return [.. found.OrderBy(static f => f.Key, StringComparer.Ordinal).Select(static f => new UntrackedWorktree(f.Key, f.Value))];
    }

    // git prints real paths and a folder may be reached through a link: the path counts as written or as it really is
    private static bool IsTracked(string path, IReadOnlySet<string> tracked) => tracked.Contains(path) || tracked.Contains(RealPath.Of(path) ?? path);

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
                if (!first && !IsTracked(current, tracked))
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

    public ValueTask<IReadOnlyList<string>?> Ignored(string path, CancellationToken cancellationToken) => WorktreeIgnored.List(path, cancellationToken);

    public async ValueTask<string> StatusSummary(string path, CancellationToken cancellationToken)
    {
        var status = await GitProcess.RunKeepingSystemConfig(path, ["--no-optional-locks", "status", "--short", "--untracked-files=all"], cancellationToken).ConfigureAwait(false);
        return status.Exit == 0 ? string.Join('\n', status.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(10)) : string.Empty;
    }

    public async ValueTask<string?> CurrentBranch(string path, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(path))
        {
            return null;
        }

        var head = await GitProcess.Run(path, ["symbolic-ref", "--short", "--quiet", "HEAD"], cancellationToken).ConfigureAwait(false);
        return head.Exit == 0 && head.Output.Trim().Length > 0 ? head.Output.Trim() : null;
    }

    public async ValueTask<string?> HeadCommit(string path, CancellationToken cancellationToken)
    {
        if (!HasGit(path))
        {
            return null;
        }

        var head = await GitProcess.Run(path, ["rev-parse", "--verify", "--quiet", "HEAD^{commit}"], cancellationToken).ConfigureAwait(false);
        var sha = head.Output.Trim();
        return head.Exit == 0 && WorktreeMergedHead.IsFullSha(sha) ? sha : null;
    }
}
