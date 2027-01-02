using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Core.Boards;

/// <summary>The open-PR radar's pure decisions (D14): a PR's review state and which radar bucket, if any, it falls in.</summary>
public static class BoardRadarRules
{
    /// <summary>How long a conflict, a failing check or a waiting review may sit before the PR counts as left behind.</summary>
    public static TimeSpan Idle { get; } = TimeSpan.FromHours(1);

    private const string Approved = "APPROVED";
    private const string ChangesRequested = "CHANGES_REQUESTED";

    /// <summary>The PR's review state from each reviewer's latest verdict.</summary>
    /// <param name="pull">The PR.</param>
    /// <returns>Changes requested wins over approved; a requested review with no verdict is waiting.</returns>
    public static BoardReview Review(ReviewPull pull)
    {
        ArgumentNullException.ThrowIfNull(pull);
        return pull.Reviews.Any(static r => string.Equals(r.State, ChangesRequested, StringComparison.Ordinal)) ? BoardReview.ChangesRequested
            : pull.Reviews.Any(static r => string.Equals(r.State, Approved, StringComparison.Ordinal)) ? BoardReview.Approved
            : pull.RequestedReviewers.Count > 0 ? BoardReview.Waiting
            : BoardReview.None;
    }

    /// <summary>The radar bucket of an open PR, or null when it isn't left behind. A draft is parked on purpose and never is.</summary>
    /// <param name="pull">The PR.</param>
    /// <param name="ci">The head's CI roll-up from the cached summary, or null when unknown (no summary for the head: 'CI unknown').</param>
    /// <param name="stale">How long without activity before a PR is stale.</param>
    /// <param name="now">The read time.</param>
    /// <returns>The first bucket that holds, in <see cref="BoardRadar"/>'s order.</returns>
    public static BoardRadar? Bucket(ReviewPull pull, ReviewCi? ci, TimeSpan stale, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(pull);
        if (pull.Draft)
        {
            return null;
        }

        var idle = now - pull.UpdatedAt;
        var review = Review(pull);
        return (pull.Mergeable, ci, review) switch
        {
            (false, _, _) when idle >= Idle => BoardRadar.ConflictsIdle,
            (_, ReviewCi.Fail, _) when idle >= Idle => BoardRadar.CiFailingIdle,
            (not false, not (ReviewCi.Fail or ReviewCi.Running or ReviewCi.Cancelled), BoardReview.Approved) => BoardRadar.ReadyMerge,
            (_, _, BoardReview.Waiting) when idle >= Idle => BoardRadar.ReviewWaiting,
            _ when idle >= stale => BoardRadar.StaleIdle,
            _ => null,
        };
    }
}
