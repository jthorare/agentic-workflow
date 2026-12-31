namespace Aw.Sindri.Contracts.Boards;

/// <summary>A live agent session working on a board's repo that is not linked to any stored card or open PR, shown in <see cref="Column"/>.</summary>
/// <param name="Id">Stable read-side id ('sess:&lt;provider&gt;/&lt;session-id&gt;').</param>
/// <param name="Column">The column it lands in ("In Progress", or the board's first column).</param>
/// <param name="Title">Human-readable title from the session.</param>
/// <param name="IssueKey">Tracker issue key parsed from the session, or null.</param>
/// <param name="Provider">Provider id ('claude-code', 'antigravity', 'codex', 'cursor').</param>
/// <param name="State">Live state ('running', 'asking', 'idle', 'unknown').</param>
/// <param name="Sessions">Session refs.</param>
/// <param name="RexBlocks">Rex blocks the session runs in.</param>
/// <param name="TmuxBacked">True when the session has a tmux host and can stream an inline Peek terminal.</param>
/// <param name="Worktree">Worktree folder name when known.</param>
/// <param name="Status">The status line; null until the server fills it.</param>
public sealed record BoardSessionOnlyCardView(
    string Id,
    string Column,
    string Title,
    string? IssueKey = null,
    string? Provider = null,
    string? State = null,
    IReadOnlyList<string>? Sessions = null,
    IReadOnlyList<string>? RexBlocks = null,
    bool TmuxBacked = false,
    string? Worktree = null,
    CardStatusView? Status = null)
{
    /// <inheritdoc />
    public override string ToString() => "BoardSessionOnlyCardView(hidden)";
}
