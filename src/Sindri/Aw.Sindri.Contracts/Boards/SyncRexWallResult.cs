namespace Aw.Sindri.Contracts.Boards;

/// <summary>Response of POST /sindri/boards/{board}/wall (boards spec PR 12).</summary>
/// <param name="Board">The synced board id.</param>
/// <param name="SessionName">The dedicated Rex Wall session name.</param>
/// <param name="TiledTargets">Tmux-backed pane targets tiled horizontally.</param>
/// <param name="ExternalRexBlocks">External non-tmux Rex block ids listed/focused separately.</param>
/// <param name="SplitRatios">Horizontal right-split percentages used.</param>
/// <param name="WarningCode">Optional warning code (e.g. SND-BOARD-006 on partial sync).</param>
/// <param name="WarningDetail">Human-readable warning detail, or null.</param>
public sealed record SyncRexWallResult(
    string Board,
    string SessionName,
    IReadOnlyList<string>? TiledTargets = null,
    IReadOnlyList<string>? ExternalRexBlocks = null,
    IReadOnlyList<int>? SplitRatios = null,
    string? WarningCode = null,
    string? WarningDetail = null)
{
    /// <inheritdoc />
    public override string ToString() => "SyncRexWallResult(hidden)";
}
