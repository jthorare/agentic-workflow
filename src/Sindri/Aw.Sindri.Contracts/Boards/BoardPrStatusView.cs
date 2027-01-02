namespace Aw.Sindri.Contracts.Boards;

/// <summary>An open PR's live state on a board. Review, CI and the radar bucket are read as strings, so a word this build doesn't know renders as itself instead of failing the read.</summary>
/// <param name="Pr">'owner/name#42'.</param>
/// <param name="Title">The title, as served (the app strips control and direction characters before it draws it).</param>
/// <param name="Author">The author's login.</param>
/// <param name="Url">The PR's link, or null. The app opens it only when it is https.</param>
/// <param name="Draft">Whether it is a draft.</param>
/// <param name="Review">none, waiting, changes_requested or approved.</param>
/// <param name="Ci">none, pass, fail, running or cancelled; null for "CI unknown".</param>
/// <param name="Conflict">True when GitHub says it can't merge; null when unknown.</param>
/// <param name="UpdatedAt">Its newest activity.</param>
/// <param name="Radar">conflicts_idle, ci_failing_idle, ready_merge, review_waiting or stale_idle; null when it isn't left behind.</param>
/// <param name="Additions">Lines added in the PR, when served.</param>
/// <param name="Deletions">Lines deleted in the PR, when served.</param>
/// <param name="NotRun">The check that was cancelled ("Bash tests") when <paramref name="Ci"/> is cancelled; else null.</param>
public sealed record BoardPrStatusView(
    string Pr,
    string Title,
    string? Author,
    string? Url,
    bool Draft,
    string? Review,
    string? Ci,
    bool? Conflict,
    DateTimeOffset UpdatedAt,
    string? Radar = null,
    int? Additions = null,
    int? Deletions = null,
    string? NotRun = null);
