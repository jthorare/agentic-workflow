using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>A settled card.</summary>
/// <param name="Card">The card.</param>
/// <param name="Column">The column it is in now.</param>
/// <param name="Removed">The worktrees this call removed: a tracked one by its id, one a workflow run made by its folder. None when they were gone already.</param>
/// <param name="Changed">Whether this call moved the card; false when it was there already.</param>
public sealed record BoardSettled(BoardCardId Card, string Column, IReadOnlyList<string> Removed, bool Changed)
{
    /// <summary>The worktrees that stay, each a line with the folder and the reason: changes, commits that are not pushed, an agent in it, a lock.</summary>
    public IReadOnlyList<string> Kept { get; init; } = [];
}
