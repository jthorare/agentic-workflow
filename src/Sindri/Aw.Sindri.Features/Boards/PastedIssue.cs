using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The issue a title typed into a board's add box names, when the title is nothing but a key or a link (issue 5952): 'AW-12' or a Linear issue link, and '#34', 'GH-34' or a
/// GitHub issue link of the board's repository. It asks GitHub, so it is read before any lock is taken, and it writes nothing.
/// </summary>
/// <param name="views">The board and the cards it has.</param>
/// <param name="issues">Which tracker issues are closed.</param>
/// <param name="linear">Linear's stored issue titles.</param>
/// <param name="github">GitHub's issue titles.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed partial class PastedIssue(IBoardViewReader views, IClosedIssueIndex issues,
    IIssueTitleLookup? linear = null, IGitHubIssueTitleReader? github = null)
{
    private const string GitHubPrefix = "GH-";

    /// <summary>The issue the title names, or null for a plain title.</summary>
    /// <param name="board">The board the card goes on.</param>
    /// <param name="title">What was typed.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The card it stands for, null, or the error of a read.</returns>
    internal async ValueTask<Result<Named?>> Read(BoardId board, string title, CancellationToken cancellationToken)
    {
        var row = await views.Get<BoardRow>(ViewNames.Boards, board.Value, cancellationToken).ConfigureAwait(false);
        if (row.IsError)
        {
            return row.Error;
        }

        var typed = title.Trim();
        var repo = row.Value?.Repo;
        if (KeyOf(typed, repo) is not { } key)
        {
            return Results.Success<Named?>(value: null);
        }

        var held = await Held(board, key, cancellationToken).ConfigureAwait(false);
        if (held.IsError)
        {
            return held.Error;
        }

        return held.Value is { } card
            ? new Named(card.Id, Add: null, card.HandsOff || Rank(card) == 0 ? null : await ClosedIssueHold.Reason(issues, key, repo, cancellationToken).ConfigureAwait(false))
            : await New(board, new BoardIssueRef(key, repo), typed, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Whether the title is nothing but an issue key or link on this board. It asks no tracker.</summary>
    /// <param name="board">The board.</param>
    /// <param name="title">What was typed.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when it names an issue, or the error of the read.</returns>
    internal async ValueTask<Result<bool>> Names(BoardId board, string title, CancellationToken cancellationToken)
    {
        var row = await views.Get<BoardRow>(ViewNames.Boards, board.Value, cancellationToken).ConfigureAwait(false);
        return row.IsError ? row.Error : KeyOf(title.Trim(), row.Value?.Repo) is not null;
    }

    /// <summary>The board's columns.</summary>
    /// <param name="board">The board.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The columns, none for no board, or the error of the read.</returns>
    internal async ValueTask<Result<IReadOnlyList<string>>> Columns(BoardId board, CancellationToken cancellationToken)
    {
        var row = await views.Get<BoardRow>(ViewNames.Boards, board.Value, cancellationToken).ConfigureAwait(false);
        return row.IsError ? row.Error : Results.Success(row.Value?.Columns ?? []);
    }

    // no card has the issue: the one to add
    private async ValueTask<Result<Named?>> New(BoardId board, BoardIssueRef issue, string typed, CancellationToken cancellationToken)
    {
        var add = await Look(board, issue, typed, cancellationToken).ConfigureAwait(false);
        var hold = await ClosedIssueHold.Reason(issues, issue.Key, issue.Repo, cancellationToken).ConfigureAwait(false);

        // why: the lookups can take seconds, and a sync may have put the issue on the board meanwhile
        var held = await Held(board, issue.Key, cancellationToken).ConfigureAwait(false);
        if (held.IsError)
        {
            return held.Error;
        }

        return held.Value is { } card ? new Named(card.Id, Add: null, hold) : new Named(BoardCardIds.For(board, add.Source), add, hold);
    }

    // the board's card of the issue: one that is on the board, else one a person removed, else one cleanup archived
    private async ValueTask<Result<BoardCardRow?>> Held(BoardId board, string key, CancellationToken cancellationToken)
    {
        var cards = await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        return cards.IsError
            ? cards.Error
            : Results.Success(cards.Value.Where(c => c.Board == board && string.Equals(c.IssueKey, key, StringComparison.OrdinalIgnoreCase)).MinBy(Rank));
    }

    internal static int Rank(BoardCardRow card) => card.Removed ? 1 : card.Archived ? 2 : 0;

    // a card needs a title, so what was pasted stands when no tracker gives one
    private async ValueTask<BoardCardUpsert> Look(BoardId board, BoardIssueRef issue, string typed, CancellationToken cancellationToken)
    {
        var local = BoardCardIds.OfIssueKey(issue.Key);
        var pasted = Line(typed) ?? issue.Key;
        if (issue.Key.StartsWith(GitHubPrefix, StringComparison.Ordinal))
        {
            var title = github is null ? null : await github.Title(issue, cancellationToken).ConfigureAwait(false);
            return new BoardCardUpsert(board, local, Line(title) ?? pasted, issue.Key);
        }

        var found = linear is null ? null : await linear.Find(issue.Key, cancellationToken).ConfigureAwait(false);
        return new BoardCardUpsert(board, found?.Source ?? local, Line(found?.Title) ?? pasted, issue.Key);
    }

    // a title as a card holds it: cut to length, or null when it is empty or holds a control character
    private static string? Line(string? title)
    {
        var line = title?.Trim();
        return BoardCardRules.Line(line?[..Math.Min(line.Length, BoardCardRules.MaxTitle)], BoardCardRules.MaxTitle);
    }

    private static string? KeyOf(string typed, string? boardRepo)
    {
        if (LinearLink.Match(typed) is { Success: true } link)
        {
            return link.Groups["key"].Value.ToUpperInvariant();
        }

        if (Key.IsMatch(typed) && !typed.StartsWith(GitHubPrefix, StringComparison.Ordinal))
        {
            return typed;
        }

        // why: a 'GH-34' key means issue 34 of the board's repository, so on a board without one it would stand for issue 34 of every repository
        return boardRepo is null ? null
            : Number.Match(typed) is { Success: true } number ? GitHubPrefix + number.Groups["number"].Value
            : GitHubIssueKey.OfUrl(typed, boardRepo);
    }

    [GeneratedRegex(@"^[A-Z][A-Z0-9]{1,9}-\d{1,9}$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Key { get; }

    [GeneratedRegex(@"^(#|GH-)(?<number>\d{1,9})$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Number { get; }

    [GeneratedRegex(@"^https://linear\.app/[\w-]+/issue/(?<key>[A-Za-z][A-Za-z0-9]{1,9}-\d{1,9})([/?#]\S*)?$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LinearLink { get; }

    /// <summary>The card the pasted text stands for.</summary>
    /// <param name="Card">The card the board has for the issue, or the id the new one gets.</param>
    /// <param name="Add">The card to add; null when the board has one.</param>
    /// <param name="Hold">Why the card goes hands-off when it is added or brought back, or null.</param>
    internal sealed record Named(BoardCardId Card, BoardCardUpsert? Add, string? Hold);
}
