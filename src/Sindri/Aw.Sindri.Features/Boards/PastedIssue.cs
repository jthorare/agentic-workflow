using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The issue a title typed into a board's add box names, when the title is nothing but a key or a link (issue 5952): 'AW-12' or a Linear issue link, and '#34', 'GH-34' or a
/// GitHub issue link of the board's repository. A card that has the key already stands as it is, so pasting twice changes nothing.
/// </summary>
/// <param name="views">The board and the cards it has.</param>
/// <param name="linear">Linear's stored issue titles.</param>
/// <param name="github">GitHub's issue titles.</param>
internal sealed partial class PastedIssue(IViewReader views, IIssueTitleLookup? linear = null, IGitHubIssueTitleReader? github = null)
{
    private const string GitHubPrefix = "GH-";

    /// <summary>The issue the title names, or null for a plain title.</summary>
    /// <param name="board">The board the card goes on.</param>
    /// <param name="title">What was typed.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The card it stands for, null, or the error of a read.</returns>
    internal async ValueTask<Result<Named?>> Read(BoardId board, string title, CancellationToken cancellationToken)
    {
        var typed = title.Trim();
        var row = await views.Get<BoardRow>(ViewNames.Boards, board.Value, cancellationToken).ConfigureAwait(false);
        if (row.IsError)
        {
            return row.Error;
        }

        if (Reference(typed, row.Value?.Repo) is not { } issue)
        {
            return (Named?)null;
        }

        var cards = await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        if (cards.IsError)
        {
            return cards.Error;
        }

        var held = cards.Value.OrderBy(static c => c.Removed).FirstOrDefault(c => c.Board == board && (c.Removed || !c.Archived) && c.Source is not null && string.Equals(c.IssueKey, issue.Key, StringComparison.OrdinalIgnoreCase));
        return held is { Source: { } source }
            ? new Named(held.Title, issue.Key, source)
            : await Look(issue, typed, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Named> Look(Issue issue, string typed, CancellationToken cancellationToken)
    {
        var local = BoardCardIds.Local("issue:" + issue.Key);
        if (issue.Key.StartsWith(GitHubPrefix, StringComparison.Ordinal))
        {
            var title = issue.Repo is { } repo && github is not null
                ? await github.Title(new BoardIssueRef(issue.Key, repo), cancellationToken).ConfigureAwait(false)
                : null;
            return new Named(Line(title) ?? Line(typed) ?? issue.Key, issue.Key, local);   // why: a card needs a title, so what was pasted stands until GitHub gives one
        }

        return linear is not null && await linear.Find(issue.Key, cancellationToken).ConfigureAwait(false) is { } found
            ? new Named(Line(found.Title) ?? issue.Key, issue.Key, found.Source)
            : new Named(issue.Key, issue.Key, local);
    }

    // A tracker's title as a card's: one line, no longer than a card holds.
    private static string? Line(string? title)
    {
        var line = title?.ReplaceLineEndings(" ").Trim();
        return string.IsNullOrEmpty(line) ? null : line[..Math.Min(line.Length, BoardCardRules.MaxTitle)];
    }

    private static Issue? Reference(string typed, string? boardRepo)
    {
        if (LinearLink.Match(typed) is { Success: true } link)
        {
            return new Issue(link.Groups["key"].Value.ToUpperInvariant(), Repo: null);
        }

        if (Key.IsMatch(typed))
        {
            return new Issue(typed, typed.StartsWith(GitHubPrefix, StringComparison.Ordinal) ? boardRepo : null);
        }

        if (boardRepo is not null && Number.Match(typed) is { Success: true } number)
        {
            return new Issue(GitHubPrefix + number.Groups["number"].Value, boardRepo);
        }

        return GitHubIssueKey.OfUrl(typed, boardRepo) is { } key ? new Issue(key, boardRepo ?? GitHubIssueKey.RepoOfUrl(typed)) : null;
    }

    [GeneratedRegex(@"^[A-Z][A-Z0-9]{1,9}-\d{1,9}$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Key { get; }

    [GeneratedRegex(@"^#(?<number>\d{1,9})$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Number { get; }

    [GeneratedRegex(@"^https://linear\.app/[\w-]+/issue/(?<key>[A-Za-z][A-Za-z0-9]{1,9}-\d{1,9})(/\S*)?$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LinearLink { get; }

    /// <summary>The card the pasted text stands for.</summary>
    /// <param name="Title">The issue's title, or what was pasted or the key when no tracker gives one.</param>
    /// <param name="IssueKey">'AW-12' or 'GH-34'.</param>
    /// <param name="Source">The work the card stands for.</param>
    internal sealed record Named(string Title, string IssueKey, BoardCardSource Source);

    private sealed record Issue(string Key, string? Repo);
}
