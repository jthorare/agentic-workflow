using Aw.Kernel;

namespace Aw.Sindri.Core.Reviews;

/// <summary>
/// The per-head summary cache under <c language="text">$AW_SINDRI_HOME/reviews/cache/&lt;owner&gt;/&lt;repo&gt;/&lt;number&gt;/&lt;sha&gt;/summary.json</c> (owner-only; PR review page spec §6.2 "Cache"). A reference or sha that
/// fails GitHub's name rules is refused before it builds a path.
/// </summary>
public interface IReviewSummaries
{
    /// <summary>Reads the summary of one head.</summary>
    /// <param name="pull">The PR.</param>
    /// <param name="sha">The head commit.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The summary, null when none is stored for that head, or the error for a bad name.</returns>
    public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken);

    /// <summary>Reads the newest summary of the PR, of whatever head.</summary>
    /// <param name="pull">The PR.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The newest by <see cref="ReviewSummary.At"/>, null when none, or the error for a bad name.</returns>
    public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken);

    /// <summary>Reads the stored summary of each requested head in one call.</summary>
    /// <param name="heads">The PRs and head commits to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The summaries found, keyed by PR; a head with no stored summary or an invalid name is left out.</returns>
    public async ValueTask<Result<IReadOnlyDictionary<ReviewPullRef, ReviewSummary>>> ReadMany(IReadOnlyDictionary<ReviewPullRef, string> heads, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(heads);
        var found = new Dictionary<ReviewPullRef, ReviewSummary>();
        foreach (var (pull, sha) in heads)
        {
            if (await Read(pull, sha, cancellationToken).ConfigureAwait(false) is { IsSuccess: true, Value: { } summary })
            {
                found[pull] = summary;
            }
        }

        return Results.Success<IReadOnlyDictionary<ReviewPullRef, ReviewSummary>>(found);
    }

    /// <summary>Writes the summary of its head, replacing one already there.</summary>
    /// <param name="pull">The PR.</param>
    /// <param name="summary">The summary.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success, or the error.</returns>
    public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken);
}
