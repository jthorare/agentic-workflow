using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.ListReviews;

/// <summary>
/// The CI and open required checks the Reviews list shows, from the stored summaries only (#5996). A PR whose head has no finished summary shows its newest stored one, even of an older head, or none,
/// and goes to <see cref="ReviewHeadReads"/>, so the forge is read behind the list (<see cref="ReviewSummaryReader"/>).
/// </summary>
/// <param name="cache">The stored summaries.</param>
/// <param name="behind">Takes the PRs the forge still has to answer.</param>
internal sealed class StoredReviewSummaries(IReviewSummaries cache, ReviewHeadReads behind)
{
    /// <summary>Reads the stored summary of each PR.</summary>
    /// <param name="pulls">The PRs the list shows.</param>
    /// <param name="review">The profile's review block, or null.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The summary by repo and number; a PR with none is left out.</returns>
    internal async Task<IReadOnlyDictionary<(string Repo, int Number), ReviewSummary>> Read(IReadOnlyList<ReviewPull> pulls, PrReviewSettings? review, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pulls);
        var found = new Dictionary<(string Repo, int Number), ReviewSummary>();
        var unread = new List<ReviewPull>();
        foreach (var pull in pulls)
        {
            if (ReviewPullRef.TryParse(pull.Repo, pull.Number) is not { } reference)
            {
                continue;
            }

            var summary = await Finished(pull, reference, cancellationToken).ConfigureAwait(false);
            if (summary is null)
            {
                if (pull is { Url: not null, HeadSha: not null })
                {
                    unread.Add(pull);
                }

                var newest = await cache.Newest(reference, cancellationToken).ConfigureAwait(false);
                summary = newest.IsError ? null : newest.Value;
            }

            if (summary is not null)
            {
                found[(pull.Repo, pull.Number)] = summary;
            }
        }

        behind.Ask(unread, review);
        return found;
    }

    private async ValueTask<ReviewSummary?> Finished(ReviewPull pull, ReviewPullRef reference, CancellationToken cancellationToken)
    {
        if (pull.HeadSha is not { } head || !ReviewPullRef.IsSha(head))
        {
            return null;
        }

        var stored = await cache.Read(reference, head, cancellationToken).ConfigureAwait(false);
        return stored.IsError ? null : ReviewSummaryReader.Settled(stored.Value);
    }
}
