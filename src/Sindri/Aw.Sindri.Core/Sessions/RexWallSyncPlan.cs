namespace Aw.Sindri.Core.Sessions;

/// <summary>The direct horizontal Rex Wall sync plan built from a board's live panes (boards spec PR 12).</summary>
/// <param name="SessionName">Validated Rex session name (typically <c lang="text">&lt;board&gt;-wall</c>).</param>
/// <param name="Cwd">Default working directory passed to <c lang="text">rex new</c> / <c lang="text">rex split</c>.</param>
/// <param name="Rebuild">True when <c lang="text">--rebuild</c> was requested to replace an existing wall session.</param>
/// <param name="TmuxPanes">Tmux-backed panes to tile horizontally.</param>
/// <param name="ExternalRexPanes">External non-tmux Rex blocks to focus/list separately (partial sync SND-BOARD-006).</param>
public sealed record RexWallSyncPlan(
    string SessionName,
    string Cwd,
    bool Rebuild,
    IReadOnlyList<RexWallPane> TmuxPanes,
    IReadOnlyList<RexWallPane> ExternalRexPanes);
