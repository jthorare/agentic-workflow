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
        return File.Exists(locked) && string.Equals(File.ReadAllText(locked).Trim(), "initializing", StringComparison.Ordinal)
            ? $"{worktree} is half made: a 'git worktree add' was cut off in its checkout, or one is still running. It is not used (fix: when no git is working on it, git worktree remove --force --force {worktree}, then try again)"
            : null;
    }
}
