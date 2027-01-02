namespace Aw.Sindri.Features.Boards;

/// <summary>What the checks say about one worktree under '.claude/worktrees'.</summary>
/// <param name="Reason">Why it stays, or null when nothing speaks for it.</param>
/// <param name="MergedHead">Its HEAD when that is the head of a merged pull request, so its commits are safe; else null.</param>
/// <param name="Finished">Whether its work is over and nobody is in it, so its build output may go although the tree stays.</param>
internal sealed record TreeVerdict(string? Reason, string? MergedHead, bool Finished)
{
    /// <summary>A tree that is left exactly as it is.</summary>
    /// <param name="reason">Why.</param>
    /// <returns>The verdict.</returns>
    internal static TreeVerdict Untouched(string reason) => new(reason, MergedHead: null, Finished: false);
}
