namespace Aw.Sindri.Core.Sessions;

/// <summary>One pane candidate for direct horizontal Rex Wall sync (boards spec PR 12).</summary>
/// <param name="Target">Human-readable session or lane target (e.g. "claude-code/sess-1").</param>
/// <param name="TmuxSocket">Tmux socket name or path when tmux-backed; null for external non-tmux Rex panes.</param>
/// <param name="TmuxSession">Tmux session name when tmux-backed; null for external non-tmux Rex panes.</param>
/// <param name="RexBlock">Validated REX_BLOCK identifier when the pane runs inside Rex; null otherwise.</param>
/// <param name="Cwd">Working directory for <c lang="text">rex new</c>/<c lang="text">rex split</c>; null to inherit the plan's Cwd.</param>
public sealed record RexWallPane(string Target, string? TmuxSocket, string? TmuxSession, string? RexBlock, string? Cwd = null)
{
    /// <summary>True when this pane is backed by tmux and can be tiled horizontally into the dedicated Rex Wall session.</summary>
    public bool IsTmuxBacked => !string.IsNullOrWhiteSpace(TmuxSession);

    /// <summary>True when this pane is an external non-tmux Rex block that cannot be attached via tmux and is listed/focused separately.</summary>
    public bool IsExternalRex => !IsTmuxBacked && !string.IsNullOrWhiteSpace(RexBlock);
}
