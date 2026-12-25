namespace Aw.Sindri.Infrastructure.Worktrees;

internal sealed partial class GitWorktrees
{
    /// <summary>The entries of 'git worktree list --porcelain': blocks of 'worktree', 'HEAD' and 'branch' (or 'detached') lines separated by blank lines.</summary>
    private static List<Listed> Parse(string porcelain)
    {
        var entries = new List<Listed>();
        foreach (var block in porcelain.Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            string? path = null, head = null, branch = null;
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
            }

            if (path is not null)
            {
                entries.Add(new Listed(path, head ?? string.Empty, branch));
            }
        }

        return entries;
    }

    private sealed record Listed(string Path, string Head, string? Branch);
}
