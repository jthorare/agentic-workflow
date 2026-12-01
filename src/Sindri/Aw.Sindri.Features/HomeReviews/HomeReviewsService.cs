using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.ListReviews;

namespace Aw.Sindri.Features.HomeReviews;

/// <summary>The 'home-reviews' collector (home spec §3.2 'review-requested' and 'review-new-commits'; A1). Stub: raises and clears nothing yet.</summary>
/// <param name="reviews">The Reviews list.</param>
/// <param name="view">The Home rows this collector raised before.</param>
/// <param name="writer">Appends the pass's events.</param>
/// <param name="scrubber">Scrubs the PR's title and author before they reach a row.</param>
/// <param name="clock">The read time each row's source carries.</param>
internal sealed class HomeReviewsService(IService<ListReviewsRequest, ListReviewsResponse> reviews, IHomeViewReader view, HomeRowWriter writer, ITextScrubber scrubber, TimeProvider clock) : IScheduledService
{
    /// <summary>What the service does, as GET /sindri/services says it.</summary>
    public const string Description = "Puts pull requests that wait on the owner's review on Home, and takes them off once reviewed.";

    internal static ServiceName ServiceId { get; } = ServiceName.From(HomeReviewRows.SourceName);

    /// <summary>Runs without a profile entry, every minute.</summary>
    internal static BuiltInService BuiltIn { get; } = new(ServiceId, new Cadence(TimeSpan.FromMinutes(1)), Description);

    public ServiceName Identity() => ServiceId;

    public ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        _ = (reviews, view, writer, scrubber, clock);   // why: the red commit's stub reads nothing yet
        return ValueTask.FromResult(Results.Success(ScheduledResult.Quiet));
    }
}
