namespace Aw.Sindri.Infrastructure.Worktrees;

internal sealed partial class GitWorktrees
{
    /// <summary>The entries of 'git worktree list --porcelain': blocks of 'worktree', 'HEAD' and 'branch' (or 'detached'), 'locked' and 'prunable' lines separated by blank lines.</summary>
    internal static List<Listed> Parse(string porcelain)
    {
        var entries = new List<Listed>();
        foreach (var block in porcelain.Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            string? path = null, head = null, branch = null, locked = null;
            foreach (var line in block.Split('\n'))
            {
                if (line.StartsWith("worktree ", StringComparison.Ordinal))
                {
                    path = line["worktree ".Length..];
                }
                else if (line.StartsWith("HEAD ", StringComparison.Ordinal))
                {
                    head = line["HEAD ".Length..];
                }
                else if (line.StartsWith("branch ", StringComparison.Ordinal))
                {
                    branch = line["branch ".Length..];
                }
                else if (line.StartsWith("locked", StringComparison.Ordinal))
                {
                    locked = line["locked".Length..].TrimStart();
                }
            }

            if (path is not null)
            {
                entries.Add(new Listed(path, head ?? string.Empty, branch, locked, block.Contains("\nprunable", StringComparison.Ordinal)));
            }
        }

        return entries;
    }

    /// <summary>One entry; Locked is git's reason, empty when it has none, null for a tree that is not locked. Prunable: git would drop the entry, as its folder is gone.</summary>
    internal sealed record Listed(string Path, string Head, string? Branch, string? Locked, bool Prunable);
}
