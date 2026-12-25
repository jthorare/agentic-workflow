namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// Whether a linked worktree must not be handed out. Either 'git worktree add' never finished it (issue 6016): git locks the tree with the reason 'initializing' while it checks out, and a git killed there leaves the lock,
/// with the tree on the right branch and commit and an empty or partial index. Or Sindri kept it after a checkout that was cut off or failed, and locked it with a reason that starts with <see cref="Kept"/>.
/// </summary>
internal static class HalfMadeWorktree
{
    /// <summary>How the lock reason of a tree that Sindri kept starts; what follows says why.</summary>
    internal const string Kept = "sindri kept this tree: ";

    private const string Pointer = "gitdir: ";

    /// <summary>Why the tree must not be handed out, or null when it may be (or it is not a linked worktree).</summary>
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
        var reason = Reason(locked);
        if (reason?.StartsWith(Kept, StringComparison.Ordinal) == true)
        {
            return $"{worktree} is not used: its checkout did not finish and Sindri kept this tree ({reason[Kept.Length..]}). Look into the folder, then remove it, or unlock it to use it as it is (git -C {worktree} worktree unlock {worktree})";
        }

        return string.Equals(reason, "initializing", StringComparison.Ordinal)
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
