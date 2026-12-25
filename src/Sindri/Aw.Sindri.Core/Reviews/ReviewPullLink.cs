using System.Globalization;
using Aw.Kernel;

namespace Aw.Sindri.Core.Reviews;

/// <summary>The forge link of a PR that the Reviews page acts on: the repo is one Sindri syncs, and the PR has a stored record.</summary>
public static class ReviewPullLink
{
    /// <summary>Finds the link.</summary>
    /// <param name="repos">The synced repos.</param>
    /// <param name="facts">The stored PR records.</param>
    /// <param name="slug">owner/name.</param>
    /// <param name="number">The PR number.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The link, SND-REVIEW-004 (not synced) or SND-REVIEW-404.</returns>
    public static async ValueTask<Result<string>> Find(IReviewRepos repos, IReviewFacts facts, string slug, int number, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repos);
        ArgumentNullException.ThrowIfNull(facts);
        var synced = await repos.Synced(cancellationToken).ConfigureAwait(false);
        if (synced.IsError)
        {
            return synced.Error;
        }

        if (!synced.Value.Contains(slug, StringComparer.OrdinalIgnoreCase))
        {
            return SindriErrors.ReviewNotSynced.With($"Sindri doesn't sync {slug}. Add it to context.sources.github.repos.");
        }

        var read = await facts.ReadPulls(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var record = read.Value.Pulls.FirstOrDefault(p => string.Equals(p.Repo, slug, StringComparison.OrdinalIgnoreCase) && p.Number == number);
        return record?.Url is { } link ? link : SindriErrors.ReviewPrNotFound.With($"{slug}#{number.ToString(CultureInfo.InvariantCulture)}: PR not found");
    }
}
