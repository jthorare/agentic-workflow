using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Which open PRs a board shows as PR-only cards ('boards.prSync.filter', D14). 'all': every open PR. 'mine' (the default): a PR whose author is 'review.login' or one of
/// 'boards.prSync.authors', or one a tracked worktree, session or card is bound to. With no login and no authors, 'mine' is the locally bound PRs only.
/// </summary>
internal sealed class Mine
{
    private readonly bool _all;
    private readonly HashSet<string> _authors;
    private readonly IReadOnlySet<string> _bound;

    private Mine(bool all, HashSet<string> authors, IReadOnlySet<string> bound)
    {
        _all = all;
        _authors = authors;
        _bound = bound;
    }

    /// <summary>The filter the profile asks for.</summary>
    /// <param name="sync">'boards.prSync'.</param>
    /// <param name="login">'review.login', or null.</param>
    /// <param name="local">The local work, for the bound PRs.</param>
    /// <returns>The filter.</returns>
    public static Mine Of(BoardPrSyncSettings sync, string? login, LocalWork local)
    {
        var authors = new HashSet<string>(sync.Authors ?? [], StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(login))
        {
            _ = authors.Add(login);
        }

        return new Mine(sync.Filter == BoardPrFilter.All, authors, local.Bound);
    }

    /// <summary>Whether the board shows the PR.</summary>
    /// <param name="pull">The PR.</param>
    /// <param name="key">Its name ('owner/name#42').</param>
    /// <returns>True when it passes the filter.</returns>
    public bool Shows(ReviewPull pull, string key) => _all || _authors.Contains(pull.Author) || _bound.Contains(key);
}
