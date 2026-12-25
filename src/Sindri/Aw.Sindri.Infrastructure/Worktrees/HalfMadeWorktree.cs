namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// Whether a linked worktree is one 'git worktree add' never finished (issue 6016). Git locks the tree with the reason 'initializing' while it checks out, and a git killed there leaves the lock:
/// the tree is then on the right branch and commit, with an empty or partial index.
/// </summary>
internal static class HalfMadeWorktree
{
    private const string Pointer = "gitdir: ";

    /// <summary>Why the tree must not be handed out, or null when git finished it (or it is not a linked worktree).</summary>
    /// <param name="worktree">The worktree's folder.</param>
    /// <returns>The reason with its fix, or null.</returns>
    internal static string? Why(string worktree)
    {
        var file = Path.Combine(worktree, ".git");
        var text = File.Exists(file) ? File.ReadAllText(file).Trim() : string.Empty;
        if (!text.StartsWith(Pointer, StringComparison.Ordinal))
        {
            return null;
        }

        var locked = Path.Combine(Path.GetFullPath(text[Pointer.Length..], worktree), "locked");
        return string.Equals(Reason(locked), "initializing", StringComparison.Ordinal)
            ? $"{worktree} is half made, so it is not used. A git may still be making this tree, so try again in a minute. If it stays half made, first see that no git is still working on it: ps -axww -o pid,args | grep -E '[w]orktree add|[r]eset --hard' (then read its lines). While a line names this folder, or shows a reset you can't place, wait until it has ended: git removes whatever is at this path when it fails. Only then: look into the folder, unlock the tree (git -C {worktree} worktree unlock {worktree}), move the folder aside, then run git worktree prune in the repo"
            : null;
    }

    private static string? Reason(string locked)
    {
        try
        {
            return File.ReadAllText(locked).Trim();
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;   // no lock, also when git finished a moment ago
        }
    }
}
