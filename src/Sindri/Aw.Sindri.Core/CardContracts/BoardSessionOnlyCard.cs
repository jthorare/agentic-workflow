using System.Text.Json.Serialization;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>A live agent session working on a board's repo that is not linked to any stored card or open PR, shown on a board in <see cref="Column"/> (never stored; not draggable).</summary>
/// <param name="Key">Stable read-side key ('sess:&lt;provider&gt;/&lt;session-id&gt;'), serialized as JSON "id".</param>
/// <param name="Column">"In Progress", or the board's first column when it has none.</param>
/// <param name="Title">Human-readable title from the session's title, worktree, lane or ref.</param>
/// <param name="IssueKey">Tracker issue key parsed from the session's title or worktree (e.g. 'FRN-8943'), or null.</param>
/// <param name="Provider">The session's provider id (e.g. 'claude-code', 'antigravity', 'codex', 'cursor').</param>
/// <param name="State">What the session is doing ('running', 'asking', 'idle', 'unknown').</param>
/// <param name="Sessions">The session's ref ('&lt;provider&gt;/&lt;id&gt;').</param>
/// <param name="RexBlocks">The Rex block the session runs in, when running inside Rex; empty otherwise.</param>
/// <param name="TmuxBacked">True when the session has a tmux host and can stream an inline Peek terminal.</param>
/// <param name="Worktree">The session's repo-relative worktree or checkout folder name, when known; null otherwise.</param>
public sealed record BoardSessionOnlyCard(
    [property: JsonPropertyName("id")] string Key,
    string Column,
    string Title,
    string? IssueKey,
    string Provider,
    SessionState State,
    IReadOnlyList<string> Sessions,
    IReadOnlyList<string> RexBlocks,
    bool TmuxBacked = false,
    string? Worktree = null)
{
    /// <summary>The default column for a live session card.</summary>
    public const string InProgress = "In Progress";

    /// <summary>The key prefix of a synthesized live-session card.</summary>
    public const string KeyPrefix = "sess:";

    /// <summary>The card's status line (seam A); null, and left out, when none was made.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardStatus? Status { get; init; }
}
