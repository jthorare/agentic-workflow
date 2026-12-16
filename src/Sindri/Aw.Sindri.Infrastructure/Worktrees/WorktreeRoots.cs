using Aw.Kernel;
using Aw.Sindri.Core;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// The one worktree root of a repo, resolved on the host the way skills/_shared/worktree-path.sh does: '$AW_WORKTREE_ROOT' as it is, else '&lt;worktrees.root&gt;/&lt;repo&gt;' from the profile,
/// else '~/repos/aw-wt/&lt;repo&gt;'. A repo's own '.agentic-workflow/worktrees.json' is never read: a file in the repo can't move the folder the sandbox trusts.
/// </summary>
internal static class WorktreeRoots
{
    /// <summary>The environment variable the root is read from first.</summary>
    internal const string Variable = "AW_WORKTREE_ROOT";

    /// <summary>Resolves the root of the repo at <paramref name="repoRoot"/>.</summary>
    /// <param name="repoRoot">The repo's main checkout, an absolute path.</param>
    /// <param name="environmentRoot">'$AW_WORKTREE_ROOT', or null when unset.</param>
    /// <param name="profileRoot">The profile's 'worktrees.root', or null.</param>
    /// <param name="home">The user's home folder.</param>
    /// <returns>The root, absolute and normalized; SND-WT-001 when it is inside the repo or the repo path is not absolute.</returns>
    internal static Result<string> Resolve(string repoRoot, string? environmentRoot, string? profileRoot, string home)
    {
        if (!Path.IsPathRooted(repoRoot))
        {
            return SindriErrors.WorktreeInvalid.With("the repo path must be absolute");
        }

        var repo = Normalize(repoRoot);
        var name = Path.GetFileName(repo);
        var root = environmentRoot is { Length: > 0 } env ? env
            : profileRoot is { Length: > 0 } profile ? Expand(profile, home).TrimEnd('/') + "/" + name
            : $"{home.TrimEnd('/')}/repos/aw-wt/{name}";
        root = Expand(root, home);
        root = Normalize(Path.IsPathRooted(root) ? root : Path.Combine(repo, root));   // why: the script reads a relative root from the main checkout
        return string.Equals(root, repo, StringComparison.Ordinal) || root.StartsWith(repo + "/", StringComparison.Ordinal)
            ? SindriErrors.WorktreeInvalid.With($"the worktree root {root} is inside the repo {repo}: git would see its worktrees as untracked files")
            : root;
    }

    private static string Expand(string path, string home) =>
        string.Equals(path, "~", StringComparison.Ordinal) ? home : path.StartsWith("~/", StringComparison.Ordinal) ? home.TrimEnd('/') + path[1..] : path;

    private static string Normalize(string path) => Path.GetFullPath(path).TrimEnd('/') is { Length: > 0 } full ? full : "/";
}
