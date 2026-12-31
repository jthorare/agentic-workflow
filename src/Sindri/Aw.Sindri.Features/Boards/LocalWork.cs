using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>What this box holds about its own work (views.db 0018): every card, tracked worktree and session link, and the PRs they are bound to.</summary>
internal sealed class LocalWork
{
    private LocalWork(IReadOnlyList<BoardCardRow> cards, IReadOnlyList<WorktreeRow> worktrees, IReadOnlyList<SessionLinkRow> links)
    {
        Cards = cards;
        Worktrees = worktrees;
        Links = links;
        // why: a removed card keeps its PR, so the PR doesn't come back as a PR-only card
        BoundByCard = cards.Where(static c => !c.Archived || c.Removed).Select(static c => c.PrimaryPr).OfType<string>().Select(Normal).ToHashSet(StringComparer.Ordinal);
        Bound = worktrees.Select(static w => w.PrimaryPr).Concat(links.Select(static l => l.PrimaryPr)).OfType<string>().Select(Normal).Concat(BoundByCard).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Every card on every board.</summary>
    public IReadOnlyList<BoardCardRow> Cards { get; }

    /// <summary>Every tracked worktree.</summary>
    public IReadOnlyList<WorktreeRow> Worktrees { get; }

    /// <summary>Every session link.</summary>
    public IReadOnlyList<SessionLinkRow> Links { get; }

    /// <summary>The PRs a card is bound to ('owner/name#42').</summary>
    public IReadOnlySet<string> BoundByCard { get; }

    /// <summary>The PRs a card, a tracked worktree or a session is bound to.</summary>
    public IReadOnlySet<string> Bound { get; }

    /// <summary>Reads the three views.</summary>
    /// <param name="views">The views.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The local work, or the error of a read.</returns>
    public static async ValueTask<Result<LocalWork>> Read(IBoardViewReader views, CancellationToken cancellationToken)
    {
        var cards = await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        if (cards.IsError)
        {
            return cards.Error;
        }

        var worktrees = await views.List<WorktreeRow>(ViewNames.Worktrees, cancellationToken).ConfigureAwait(false);
        if (worktrees.IsError)
        {
            return worktrees.Error;
        }

        var links = await views.List<SessionLinkRow>(ViewNames.SessionLinks, cancellationToken).ConfigureAwait(false);
        return links.IsError ? links.Error : new LocalWork(cards.Value, worktrees.Value, links.Value);
    }

    /// <summary>The tracked worktrees of a card or of its PR.</summary>
    /// <param name="card">The card, or null for a PR-only card.</param>
    /// <param name="pr">The PR, or null.</param>
    /// <returns>Their ids.</returns>
    public IReadOnlyList<string> WorktreesOf(BoardCardId? card, string? pr) =>
        [.. Worktrees.Where(w => (card is { } c && w.Card == c) || Same(w.PrimaryPr, pr)).Select(static w => w.Id.Value)];

    /// <summary>The sessions linked to a card, its PR, or its tracker issue key.</summary>
    /// <param name="card">The card, or null for a PR-only card.</param>
    /// <param name="pr">The PR, or null.</param>
    /// <param name="issueKey">The card's tracker issue key (e.g. 'GH-5430' or 'FRN-8949'), or null.</param>
    /// <returns>Their ids.</returns>
    public IReadOnlyList<string> SessionsOf(BoardCardId? card, string? pr, string? issueKey = null) =>
        [.. Links.Where(l =>
            (card is { } c && l.Card == c)
            || Same(l.PrimaryPr, pr)
            || SameIssue(l.IssueKey, issueKey))
            .Select(static l => l.Session.Value)];

    private static bool Same(string? a, string? b) => a is not null && b is not null && string.Equals(Normal(a), Normal(b), StringComparison.Ordinal);

    private static bool SameIssue(string? a, string? b) => !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string Normal(string pr) => BoardPr.TryParse(pr, out var repo, out var number) ? BoardPr.Format(repo, number) : pr;
}
