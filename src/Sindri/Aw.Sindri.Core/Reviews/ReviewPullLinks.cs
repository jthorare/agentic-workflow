using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Core.Reviews;

/// <summary>The pull request a write on a review names: 'review.login' is set, the repo is synced (SND-REVIEW-004) and Context holds the PR (SND-REVIEW-404).</summary>
/// <param name="approvals">The approved profile.</param>
/// <param name="repos">The synced repos.</param>
/// <param name="facts">The stored PR records.</param>
public sealed class ReviewPullLinks(IApprovedProfile approvals, IReviewRepos repos, IReviewFacts facts)
{
    /// <summary>Finds the pull request a write names.</summary>
    /// <param name="owner">The repo's owner.</param>
    /// <param name="repo">The repo's name.</param>
    /// <param name="number">Its number.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The pull request, or why it can't be written on.</returns>
    public async ValueTask<Result<ReviewPullFound>> Find(string owner, string repo, int number, CancellationToken cancellationToken)
    {
        var slug = $"{owner}/{repo}";
        var approved = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        if (approved.IsError)
        {
            return approved.Error;
        }

        var profile = approved.Value?.Profile;
        if (profile?.Review?.Login is not { Length: > 0 } login)
        {
            return SindriErrors.ReviewNoLogin.With("Set your GitHub login on the Reviews tab first.");
        }

        var synced = await repos.Synced(cancellationToken).ConfigureAwait(false);
        if (synced.IsError)
        {
            return synced.Error;
        }

        return synced.Value.Contains(slug, StringComparer.OrdinalIgnoreCase)
            ? await Stored(slug, number, login, profile, cancellationToken).ConfigureAwait(false)
            : SindriErrors.ReviewNotSynced.With($"Sindri doesn't sync {slug}. Add it to context.sources.github.repos.");
    }

    /// <summary>SND-REVIEW-404: no such pull request.</summary>
    /// <param name="slug">"owner/name".</param>
    /// <param name="number">Its number.</param>
    /// <returns>The error.</returns>
    public static Error NotFound(string slug, int number) => SindriErrors.ReviewPrNotFound.With($"{slug}#{number.ToString(CultureInfo.InvariantCulture)}: PR not found");

    private async ValueTask<Result<ReviewPullFound>> Stored(string slug, int number, string login, SindriProfile profile, CancellationToken cancellationToken)
    {
        var read = await facts.Read(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var record = read.Value.Pulls.FirstOrDefault(p => string.Equals(p.Repo, slug, StringComparison.OrdinalIgnoreCase) && p.Number == number);
        return record?.Url is { } link ? new ReviewPullFound(slug, link, record.Author, login, profile) : NotFound(slug, number);
    }
}
