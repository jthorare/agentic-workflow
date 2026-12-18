namespace Aw.Sindri.Core.Views;

/// <summary>
/// A column a view can be filtered by (a fixed set, like <see cref="ViewNames"/>): the request, decision, needs-you and jobs views index
/// the fields their projections and queries look rows up by.
/// </summary>
public enum ViewColumn
{
    /// <summary>The item id the row concerns.</summary>
    Item,

    /// <summary>The row's state, in its wire name ('pending', 'open').</summary>
    State,

    /// <summary>The repo the row belongs to.</summary>
    Repo,

    /// <summary>The row's kind, in its wire name ('failure').</summary>
    Kind,

    /// <summary>How a launch's session ended, in its wire name ('idle'); the launches view only (issue #2786).</summary>
    Reason,

    /// <summary>The workflow instance address of a launch's Step; the launches view only (issue #2786).</summary>
    Instance,

    /// <summary>The board a card sits on; the board-cards view only (views.db 0018).</summary>
    Board,

    /// <summary>Whether a card is out of automation, as 1 or 0; the board-cards view only (views.db 0018).</summary>
    HandsOff,

    /// <summary>The PR a card, session or worktree is bound to ('owner/name#42'); views.db 0018.</summary>
    PrimaryPr,

    /// <summary>The tracker issue a card or session stands for; views.db 0018.</summary>
    IssueKey,

    /// <summary>The project a session works for; the session-links view only (views.db 0018).</summary>
    ProjectId,

    /// <summary>Whether a worktree's PR closed, as 1 or 0; the worktrees view only (views.db 0018).</summary>
    Reclaimable,

    /// <summary>The card a history line belongs to; the board-card-history view only (views.db 0019).</summary>
    Card,

    /// <summary>What a history line's link names ('pr:owner/name#42'); the board-card-history view only (views.db 0019).</summary>
    Target,
}
