namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>One entry of 'git worktree list --porcelain'.</summary>
/// <param name="Path">The worktree folder.</param>
/// <param name="Head">The commit it is at.</param>
/// <param name="Branch">The full ref it has checked out; null for a detached HEAD.</param>
/// <param name="Locked">Why it is locked, empty when no reason was given; null when it is not locked.</param>
internal sealed record ListedWorktree(string Path, string Head, string? Branch, string? Locked)
{
    /// <summary>Reads the list: blocks of 'worktree', 'HEAD', 'branch' (or 'detached') and 'locked' lines separated by blank lines.</summary>
    /// <param name="porcelain">What git printed.</param>
    /// <returns>The entries, in git's order.</returns>
    internal static List<ListedWorktree> Parse(string porcelain)
    {
        var entries = new List<ListedWorktree>();
        foreach (var block in porcelain.Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            var lines = block.Split('\n');
            if (Value(lines, "worktree") is { } path)
            {
                entries.Add(new ListedWorktree(path, Value(lines, "HEAD") ?? string.Empty, Value(lines, "branch"), Value(lines, "locked")));
            }
        }

        return entries;
    }

    private static string? Value(string[] lines, string key) =>
        lines.FirstOrDefault(l => l == key || l.StartsWith(key + " ", StringComparison.Ordinal)) is { } line ? line[key.Length..].TrimStart(' ') : null;
}
