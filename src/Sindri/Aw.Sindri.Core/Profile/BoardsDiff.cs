using System.Globalization;

namespace Aw.Sindri.Core.Profile;

/// <summary>The 'boards:' key paths a profile sets, for 'profile approve' to compare. An absent key has no path, so adding one shows as a change.</summary>
internal static class BoardsDiff
{
    internal static IEnumerable<(string Key, string Value)> Keys(BoardSettings? boards)
    {
        if (boards?.PrSync is { } sync)
        {
            if (sync.Filter is { } filter)
            {
                yield return ("boards.prSync.filter", filter == BoardPrFilter.All ? "all" : "mine");
            }

            if (sync.Authors is { } authors)
            {
                yield return ("boards.prSync.authors", string.Join(',', authors));
            }

            if (sync.StaleHours is { } hours)
            {
                yield return ("boards.prSync.staleHours", hours.ToString(CultureInfo.InvariantCulture));
            }
        }

        if (boards?.Babysitter?.AllowedReviewers is { } reviewers)
        {
            yield return ("boards.babysitter.allowedReviewers", string.Join(',', reviewers));
        }
    }
}
