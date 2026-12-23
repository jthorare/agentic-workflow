using System.Threading.Channels;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.ListReviews;

/// <summary>
/// What the Reviews list leaves for serve's background loop (#5996): the PRs whose CI is running or unread. The list never waits for the forge; the loop reads these PRs, stores what it finds, and the next list shows it.
/// It hands out one ask per <see cref="Every"/>, so an open Reviews page that reads its list after every event doesn't call the forge as often. An ask made earlier waits, and a newer one takes its place.
/// </summary>
/// <param name="clock">Times the wait between two asks.</param>
internal sealed class ReviewHeadReads(TimeProvider clock)
{
    /// <summary>The shortest time between two asks handed out.</summary>
    internal static readonly TimeSpan Every = TimeSpan.FromSeconds(30);

    private readonly Channel<ReviewHeadAsk> _wanted = Channel.CreateBounded<ReviewHeadAsk>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
    private DateTimeOffset _next = DateTimeOffset.MinValue;   // only the one reader reads and writes it

    /// <summary>Asks for the PRs' CI. It returns at once.</summary>
    /// <param name="pulls">The PRs; none asks nothing.</param>
    /// <param name="review">The profile's review block, or null.</param>
    internal void Ask(IReadOnlyList<ReviewPull> pulls, PrReviewSettings? review)
    {
        if (pulls.Count > 0)
        {
            _ = _wanted.Writer.TryWrite(new ReviewHeadAsk(pulls, review));
        }
    }

    /// <summary>Waits for the next ask, and until <see cref="Every"/> has passed since the last one. One caller at a time.</summary>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>The ask.</returns>
    internal async ValueTask<ReviewHeadAsk> Next(CancellationToken cancellationToken)
    {
        _ = await _wanted.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false);
        if (_next - clock.GetUtcNow() is { Ticks: > 0 } early)
        {
            await Task.Delay(early, clock, cancellationToken).ConfigureAwait(false);
        }

        var ask = await _wanted.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        _next = clock.GetUtcNow() + Every;
        return ask;
    }
}
