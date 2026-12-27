using System.Collections.Concurrent;
using System.Threading.Channels;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.ListReviews;

/// <summary>
/// What the Reviews list leaves for serve's background loop (#5996): the PRs whose CI is running or unread, and every few minutes those whose checks failed or were cancelled. The list never waits for the forge; the loop reads these PRs, stores what it finds, and the next list shows it.
/// It hands out one ask per <see cref="Every"/>, so an open Reviews page that reads its list after every event doesn't call the forge as often. An ask made earlier waits, and a newer one takes its place.
/// </summary>
/// <param name="clock">Times the wait between two asks.</param>
internal sealed class ReviewHeadReads(TimeProvider clock)
{
    /// <summary>The shortest time between two asks handed out.</summary>
    internal static readonly TimeSpan Every = TimeSpan.FromSeconds(30);

    /// <summary>How long a head whose checks failed or were cancelled keeps its answer: a check can run again on the same commit, and nothing tells Sindri (#6883).</summary>
    internal static readonly TimeSpan RerunEvery = TimeSpan.FromMinutes(5);

    private readonly Channel<ReviewHeadAsk> _wanted = Channel.CreateBounded<ReviewHeadAsk>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
    private readonly ConcurrentDictionary<(string Repo, int Number, string? Head), DateTimeOffset> _answered = new();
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

    /// <summary>Notes that the forge was asked about these PRs.</summary>
    /// <param name="pulls">The PRs of an ask that is done.</param>
    internal void Answered(IReadOnlyList<ReviewPull> pulls)
    {
        var now = clock.GetUtcNow();
        foreach (var old in _answered.Where(a => now - a.Value >= RerunEvery))
        {
            _ = _answered.TryRemove(old);
        }

        foreach (var pull in pulls)
        {
            _answered[(pull.Repo, pull.Number, pull.HeadSha)] = now;
        }
    }

    /// <summary>Whether the forge was asked about this PR's head within <see cref="RerunEvery"/>.</summary>
    /// <param name="pull">The PR.</param>
    /// <returns>True when its stored answer is still fresh enough for a finished head.</returns>
    internal bool AnsweredLately(ReviewPull pull) => _answered.TryGetValue((pull.Repo, pull.Number, pull.HeadSha), out var at) && clock.GetUtcNow() - at < RerunEvery;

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
