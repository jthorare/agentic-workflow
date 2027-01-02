namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Response of a direct horizontal Rex Wall sync (boards spec PR 12).</summary>
/// <param name="Board">The board identifier that was synced.</param>
/// <param name="SessionName">The dedicated Rex Wall session name (<c lang="text">&lt;board&gt;-wall</c>).</param>
/// <param name="TiledTargets">Targets of tmux-backed panes tiled horizontally.</param>
/// <param name="ExternalRexBlocks">External non-tmux Rex block identifiers that remain separate (partial sync).</param>
/// <param name="SplitRatios">Horizontal right-split percentages used (e.g. <c lang="text">[75, 67, 50]</c> for 4 equal columns).</param>
/// <param name="WarningCode">Optional warning code (<c lang="text">SND-BOARD-006</c>) on partial sync.</param>
/// <param name="WarningDetail">Human-readable detail for <paramref name="WarningCode"/>, or null.</param>
public sealed record SyncRexWallResponse(
    string Board,
    string SessionName,
    IReadOnlyList<string> TiledTargets,
    IReadOnlyList<string> ExternalRexBlocks,
    IReadOnlyList<int> SplitRatios,
    string? WarningCode = null,
    string? WarningDetail = null)
{
    /// <inheritdoc />
    public override string ToString() => "SyncRexWallResponse(hidden)";
}
