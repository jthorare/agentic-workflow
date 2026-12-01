using Aw.Kernel;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Host.Forge;

/// <summary>The owner's forge client: the approved profile's 'workflow.forge' adapter with 'review.credential' as its credential (PR review page spec §8.3).</summary>
internal sealed class OwnerReviews : IOwnerReviews
{
    internal OwnerReviews(IApprovedProfile approved, Func<string, string?> environment, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(approved);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(clock);
    }

    public ValueTask<Result<string>> Self(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<PullView>> Get(string link, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<PullReviewOutcome>> SubmitReview(PullReview review, CancellationToken cancellationToken) => throw new NotSupportedException();
}
