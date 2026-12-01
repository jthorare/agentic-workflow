using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.ListReviews;

namespace Aw.Sindri.Features.HomeReviews;

/// <summary>
/// The 'home-reviews' collector (home spec §3.2 'review-requested' and 'review-new-commits', §3.3; A1): each minute it reads the Waiting on you group of the Reviews list
/// (so the login rule lives in one place) and raises a Home row per PR in it, clears the row of a PR that left it (the owner reviewed, or the request went away), and changes
/// the why chip when new commits follow the owner's review. With no usable GitHub connection or no login it writes nothing and keeps its rows: the pass is ok and its
/// summary says 'reviews-unavailable'.
/// </summary>
/// <param name="reviews">The Reviews list.</param>
/// <param name="view">The Home rows this collector raised before.</param>
/// <param name="writer">Appends the pass's events.</param>
/// <param name="scrubber">Scrubs the PR's title and author before they reach a row.</param>
/// <param name="clock">The read time each row's source carries.</param>
internal sealed class HomeReviewsService(IService<ListReviewsRequest, ListReviewsResponse> reviews, IHomeViewReader view, HomeRowWriter writer, ITextScrubber scrubber, TimeProvider clock) : IScheduledService
{
    /// <summary>What the service does, as GET /sindri/services says it.</summary>
    public const string Description = "Puts pull requests that wait on the owner's review on Home, and takes them off once reviewed.";

    /// <summary>The summary of a pass that could not read the Reviews list (the 'reviews-unavailable' code).</summary>
    internal const string Unavailable = "reviews-unavailable";

    private static readonly HashSet<HomeKind> _kinds = [HomeKind.ReviewRequested, HomeKind.ReviewNewCommits];

    internal static ServiceName ServiceId { get; } = ServiceName.From(HomeReviewRows.SourceName);

    /// <summary>Runs without a profile entry, every minute.</summary>
    internal static BuiltInService BuiltIn { get; } = new(ServiceId, new Cadence(TimeSpan.FromMinutes(1)), Description);

    public ServiceName Identity() => ServiceId;

    public async ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var list = await reviews.Handle(new ListReviewsRequest(), cancellationToken).ConfigureAwait(false);
        if (list.IsError || list.Value.Connect is not null || list.Value.Login is null)
        {
            return new ScheduledResult(Idle: true, $"ok: {Unavailable}");
        }

        var held = await HomeHeldRows.Of(view, HomeReviewRows.SourceName, _kinds, cancellationToken).ConfigureAwait(false);
        if (held.IsError)
        {
            return held.Error;
        }

        var now = clock.GetUtcNow();
        var wanted = list.Value.Groups
            .Where(static g => g.Kind == ReviewGroupKind.Waiting)
            .SelectMany(static g => g.Sections)
            .SelectMany(static s => s.Rows)
            .Where(static r => r.Waiting is not null)
            .Select(r => HomeReviewRows.Waiting(r, now, scrubber))
            .ToList();
        var plan = HomeReconcile.Plan(wanted, held.Value);
        if (plan.IsEmpty)
        {
            return ScheduledResult.Quiet;
        }

        var written = await writer.Write(plan, run, cancellationToken).ConfigureAwait(false);
        return written.IsError
            ? written.Error
            : new ScheduledResult(Idle: false, string.Create(CultureInfo.InvariantCulture, $"ok: {plan.Raised.Count} raised, {plan.Changed.Count} changed, {plan.Cleared.Count} cleared"));
    }
}
