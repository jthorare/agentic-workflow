namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>A tracked file git was told not to look at.</summary>
/// <param name="Name">Its path relative to the worktree.</param>
/// <param name="Mode">The mode in the index.</param>
/// <param name="ObjectId">The blob the index holds.</param>
/// <param name="SkipWorktree">True for skip-worktree, false for assume-unchanged alone.</param>
internal sealed record MarkedFile(string Name, string Mode, string ObjectId, bool SkipWorktree)
{
    /// <summary>Whether the index holds a symbolic link.</summary>
    internal bool IsLink => string.Equals(Mode, "120000", StringComparison.Ordinal);

    /// <summary>One entry of 'git ls-files -v --stage -z': tag, mode, object id and stage, a tab, the path. A lower-case tag is assume-unchanged, 'S' skip-worktree.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The file when it is marked; null for an unmarked one and for a submodule, which git's own remove refuses.</returns>
    internal static MarkedFile? Parse(string entry)
    {
        var tab = entry.IndexOf('\t', StringComparison.Ordinal);
        var fields = tab < 0 ? [] : entry[..tab].Split(' ');
        if (fields.Length != 4 || !(char.IsAsciiLetterLower(entry[0]) || entry[0] == 'S') || string.Equals(fields[1], "160000", StringComparison.Ordinal))
        {
            return null;
        }

        return new MarkedFile(entry[(tab + 1)..], fields[1], fields[2], entry[0] is 'S' or 's');
    }
}
