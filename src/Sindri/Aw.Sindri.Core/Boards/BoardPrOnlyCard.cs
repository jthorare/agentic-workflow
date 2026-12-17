namespace Aw.Sindri.Core.Boards;

/// <summary>An open PR no card is bound to, shown on a board in <see cref="Column"/>.</summary>
/// <param name="Pr">The PR's live state.</param>
/// <param name="Column">"In Review", or "Drafts" for a draft.</param>
/// <param name="Worktrees">The tracked worktrees bound to the PR.</param>
/// <param name="Sessions">The sessions linked to the PR.</param>
public sealed record BoardPrOnlyCard(BoardPrStatus Pr, string Column, IReadOnlyList<string> Worktrees, IReadOnlyList<string> Sessions)
{
    /// <summary>The column of an open PR that isn't a draft.</summary>
    public const string InReview = "In Review";

    /// <summary>The column of a draft PR.</summary>
    public const string Drafts = "Drafts";
}
