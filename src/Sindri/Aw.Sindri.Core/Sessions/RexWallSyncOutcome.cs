namespace Aw.Sindri.Core.Sessions;

/// <summary>Outcome of a direct horizontal Rex Wall sync (boards spec PR 12).</summary>
/// <param name="SessionName">The Rex Wall session name that was synced.</param>
/// <param name="TiledTargets">Targets of tmux-backed panes tiled horizontally.</param>
/// <param name="ExternalRexBlocks">External non-tmux Rex block ids that were listed/focused outside the tiled wall.</param>
/// <param name="SplitRatios">The horizontal right-split percentages passed to <c lang="text">rex split --split=right --ratio</c>.</param>
/// <param name="WarningCode">Non-null (<c lang="text">SND-BOARD-006</c>) when partial sync left external non-tmux Rex blocks separate.</param>
/// <param name="WarningDetail">Human-readable explanation accompanying <paramref name="WarningCode"/>, or null.</param>
public sealed record RexWallSyncOutcome(
    string SessionName,
    IReadOnlyList<string> TiledTargets,
    IReadOnlyList<string> ExternalRexBlocks,
    IReadOnlyList<int> SplitRatios,
    string? WarningCode = null,
    string? WarningDetail = null)
{
    /// <summary>Gets the windows this sync moved out of other Rex sessions, with where each came from (issue 5537); null or empty when none moved.</summary>
    public IReadOnlyList<RexWallMove>? Moved { get; init; }
}
