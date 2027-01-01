using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>A settled card.</summary>
/// <param name="Card">The card.</param>
/// <param name="Column">The column it is in now.</param>
/// <param name="Removed">The worktrees this call removed: a tracked one by its id, one a workflow run made by its folder. None when they were gone already.</param>
/// <param name="Changed">Whether this call moved the card; false when it was there already.</param>
public sealed record BoardSettled(BoardCardId Card, string Column, IReadOnlyList<string> Removed, bool Changed)
{
    /// <summary>The field that names the removed worktrees: in the step's output, in what a failed step leaves, and on an error that came after the removal (an array of texts).</summary>
    public const string RemovedField = "removedWorktrees";

    /// <summary>The worktrees that stay, each a line with the folder and the reason: changes, commits that are not pushed, an agent in it, a lock, ignored files a remove would delete.</summary>
    public IReadOnlyList<string> Kept { get; init; } = [];

    /// <summary>Why the card stayed, when it was not settled; empty otherwise.</summary>
    public string Note { get; init; } = string.Empty;
}
