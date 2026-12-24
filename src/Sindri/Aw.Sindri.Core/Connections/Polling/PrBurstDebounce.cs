namespace Aw.Sindri.Core.Connections.Polling;

/// <summary>
/// The burst rule of a pull request's events (#5511 PR 1): a push, the inline review threads and the checks that follow arrive within seconds, and one wake per event
/// would start one model turn per event. A pull request's events of the burst kinds go out only once that pull request has been quiet for the window (90 seconds by default).
/// The hold is per pull request and per event kind: the poller polls one kind at a time, so a push and a comment on one PR can go out one poll apart. A merge or a close is never a burst kind, so it goes out at once. A held event is not lost: the poller re-reads the feed's overlap on each poll and a repeated delivery key is
/// harmless, so the event goes out on the first poll after the quiet period. The 'updated' events of one head collapse to the newest, since only the head matters.
/// </summary>
public static class PrBurstDebounce
{
    /// <summary>The default quiet period.</summary>
    public static readonly TimeSpan DefaultWindow = TimeSpan.FromSeconds(90);

    /// <summary>Whether a kind belongs to a burst. A merge, a close, an opening and anything off a pull request go out at once.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>True for updated, review submitted, review requested and comment.</returns>
    public static bool IsBurstKind(EventKind kind) =>
        kind == EventKind.GitHubPrUpdated || kind == EventKind.GitHubPrReviewSubmitted || kind == EventKind.GitHubPrReviewRequested || kind == EventKind.GitHubPrComment;

    /// <summary>Picks what goes out now.</summary>
    /// <param name="events">One poll's events.</param>
    /// <param name="now">The time now.</param>
    /// <param name="window">The quiet period; zero or less delivers everything.</param>
    /// <returns>The events to deliver now, in their original order.</returns>
    public static IReadOnlyList<PolledEvent> Settle(IReadOnlyList<PolledEvent> events, DateTimeOffset now, TimeSpan window)
    {
        ArgumentNullException.ThrowIfNull(events);
        if (window <= TimeSpan.Zero || events.Count == 0)
        {
            return events;
        }

        var busy = events.Where(static e => IsBurstKind(e.Kind)).GroupBy(PullKey, StringComparer.Ordinal)
            .Where(g => g.Max(static e => e.OccurredAt) > now - window).Select(static g => g.Key).ToHashSet(StringComparer.Ordinal);   // why: still busy, so nothing of this pull request goes out yet
        var newestUpdate = events.Where(static e => e.Kind == EventKind.GitHubPrUpdated).GroupBy(HeadKey, StringComparer.Ordinal)
            .Select(static g => g.OrderByDescending(static e => e.OccurredAt).First().DeliveryKey).ToHashSet(StringComparer.Ordinal);
        return [.. events.Where(e => !IsBurstKind(e.Kind) || (!busy.Contains(PullKey(e)) && (e.Kind != EventKind.GitHubPrUpdated || newestUpdate.Contains(e.DeliveryKey))))];
    }

    private static string PullKey(PolledEvent e) => e.Fields.GetValueOrDefault("repo") + "#" + e.Fields.GetValueOrDefault("number");

    private static string HeadKey(PolledEvent e) => PullKey(e) + "@" + e.Fields.GetValueOrDefault("headSha");
}
