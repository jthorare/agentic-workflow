using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Core.Events;

/// <summary>Audit payload for <see cref="EventTypes.RexWallSynced"/>: records the target board, result code, and pane counts (boards spec PR 12).</summary>
/// <param name="Target">The board target requested for Rex wall sync.</param>
/// <param name="Code">Result code: "ok", "SND-BOARD-006", "SND-BOARD-005", "SND-AUTH-002", etc.</param>
/// <param name="TiledCount">How many tmux-backed panes were tiled horizontally.</param>
/// <param name="ExternalCount">How many external non-tmux Rex blocks were reported separately.</param>
public sealed record RexWallSynced(string Target, string Code, int TiledCount, int ExternalCount)
{
    /// <summary>Gets the native Rex windows this sync moved out of other sessions, each with its original session and window so a restore can undo it (issue 5537); null when none moved.</summary>
    public IReadOnlyList<RexWallMove>? Moved { get; init; }
}
