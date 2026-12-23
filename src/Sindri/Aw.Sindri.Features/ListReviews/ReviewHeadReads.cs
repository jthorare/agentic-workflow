using System.Threading.Channels;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.ListReviews;

/// <summary>
/// What the Reviews list leaves for serve's background loop (#5996): the PRs whose CI is running or unread. The list never waits for the forge; the loop reads these PRs, stores what it finds, and the next list shows it.
/// It takes one ask per <see cref="Every"/>, so an open Reviews page that reads its list after every event doesn't call the forge as often. An ask it turns down is lost: the next list asks again.
/// </summary>
/// <param name="clock">The time of the last ask taken.</param>
internal sealed class ReviewHeadReads(TimeProvider clock)
{
    /// <summary>The shortest time between two asks taken.</summary>
    internal static readonly TimeSpan Every = TimeSpan.FromSeconds(30);

    private readonly Channel<ReviewHeadAsk> _wanted = Channel.CreateBounded<ReviewHeadAsk>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
    private long _takenAt;

    /// <summary>Asks for the PRs' CI. It returns at once.</summary>
    /// <param name="pulls">The PRs; none asks nothing.</param>
    /// <param name="review">The profile's review block, or null.</param>
    internal void Ask(IReadOnlyList<ReviewPull> pulls, PrReviewSettings? review)
    {
        var now = clock.GetUtcNow().UtcTicks;
        var taken = Interlocked.Read(ref _takenAt);
        if (pulls.Count > 0 && now - taken >= Every.Ticks && Interlocked.CompareExchange(ref _takenAt, now, taken) == taken)
        {
            _ = _wanted.Writer.TryWrite(new ReviewHeadAsk(pulls, review));
        }
    }

    /// <summary>Waits for the next ask.</summary>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>The ask.</returns>
    internal ValueTask<ReviewHeadAsk> Next(CancellationToken cancellationToken) => _wanted.Reader.ReadAsync(cancellationToken);
}
