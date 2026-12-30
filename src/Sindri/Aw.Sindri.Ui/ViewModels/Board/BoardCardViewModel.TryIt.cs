namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>A card's worktrees and sessions for "Try it" (<see cref="BoardCardViewModel"/>, continued; issue 7050).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>The ids of the card's worktrees.</summary>
    internal IReadOnlyList<string> WorktreeIds => [.. _worktrees];

    /// <summary>The refs of the card's linked sessions, used when an agent runs in an untracked launch worktree.</summary>
    internal IReadOnlyList<string> SessionIds => [.. _sessions];
}
