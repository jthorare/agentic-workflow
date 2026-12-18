namespace Aw.Sindri.Core.Worktrees;

/// <summary>Checks whether a worktree's HEAD sits on the exact commit of its merged PR (issue 5336), so clean squash-merged trees can go without dropping post-merge commits.</summary>
public static class WorktreeMergedHead
{
    /// <summary>Whether <paramref name="sha"/> is a full 40-digit hexadecimal commit sha.</summary>
    /// <param name="sha">The text to check.</param>
    /// <returns>True when it is 40 ASCII hex digits.</returns>
    public static bool IsFullSha(string? sha) => sha is { Length: 40 } && sha.All(char.IsAsciiHexDigit);

    /// <summary>Whether the worktree at <paramref name="path"/> sits on <paramref name="mergedHead"/>.</summary>
    /// <param name="inspector">Reads HEAD without changing the tree.</param>
    /// <param name="path">The worktree's folder.</param>
    /// <param name="mergedHead">The merged PR's head commit sha, or null when none is known.</param>
    /// <param name="cancellationToken">Cancels the git call.</param>
    /// <returns>True only when both shas are full 40-digit hex strings and equal.</returns>
    public static async ValueTask<bool> Matches(IWorktreeInspector inspector, string path, string? mergedHead, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inspector);
        ArgumentNullException.ThrowIfNull(path);
        return IsFullSha(mergedHead)
            && await inspector.HeadCommit(path, cancellationToken).ConfigureAwait(false) is { } head
            && IsFullSha(head)
            && string.Equals(head, mergedHead, StringComparison.OrdinalIgnoreCase);
    }
}
