namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>A card's worktrees for "Try it" (<see cref="BoardCardViewModel"/>, continued; issue 7050).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>The ids of the card's worktrees.</summary>
    internal IReadOnlyList<string> WorktreeIds => [.. _worktrees];
}
