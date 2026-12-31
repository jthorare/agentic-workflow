using Aw.Sindri.Contracts.Reviews.Http;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>An open PR's live state on a board, read from Context's stored record and the cached review summary.</summary>
/// <param name="Pr">'owner/name#42'.</param>
/// <param name="Title">The title.</param>
/// <param name="Author">The author's login.</param>
/// <param name="Url">The PR's link, or null.</param>
/// <param name="Draft">Whether it is a draft.</param>
/// <param name="Review">The review state.</param>
/// <param name="Ci">The head's CI roll-up, or null for "CI unknown" (no cached summary for the head).</param>
/// <param name="Conflict">True when GitHub says it can't merge; null when unknown.</param>
/// <param name="UpdatedAt">Its newest activity.</param>
/// <param name="Radar">Its radar bucket, or null when it isn't left behind.</param>
/// <param name="NotRun">The cancelled check when <paramref name="Ci"/> is cancelled ("Bash tests"); else null.</param>
public sealed record BoardPrStatus(
    string Pr,
    string Title,
    string Author,
    string? Url,
    bool Draft,
    BoardReview Review,
    ReviewCi? Ci,
    bool? Conflict,
    DateTimeOffset UpdatedAt,
    BoardRadar? Radar,
    string? NotRun = null);
