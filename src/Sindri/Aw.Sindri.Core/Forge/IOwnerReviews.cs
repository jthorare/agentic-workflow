using Aw.Kernel;

namespace Aw.Sindri.Core.Forge;

/// <summary>
/// The forge as the owner: a client built from 'review.credential' (PR review page spec §8.3), apart from the babysitter's. Only the reads and the one write a posted review needs.
/// </summary>
public interface IOwnerReviews
{
    /// <summary>Gets the login the owner's credential acts as.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The login, SND-REVIEW-012 when the profile sets no credential, or the forge's refusal.</returns>
    public ValueTask<Result<string>> Self(CancellationToken cancellationToken);

    /// <summary>Reads a pull request as the owner.</summary>
    /// <param name="link">The pull request's link.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The pull request, or the refusal.</returns>
    public ValueTask<Result<PullView>> Get(string link, CancellationToken cancellationToken);

    /// <summary>Posts one review as the owner.</summary>
    /// <param name="review">The review.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>How the post ended, or the refusal.</returns>
    public ValueTask<Result<PullReviewOutcome>> SubmitReview(PullReview review, CancellationToken cancellationToken);
}
