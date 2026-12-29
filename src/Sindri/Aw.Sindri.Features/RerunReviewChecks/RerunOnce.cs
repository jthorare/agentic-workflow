using System.Collections.Concurrent;

namespace Aw.Sindri.Features.RerunReviewChecks;

/// <summary>
/// One re-run per commit at a time, and its answer for a short while: a double press, or a press again after a lost answer, asks GitHub once. A refusal is not
/// kept, so the next press asks again.
/// </summary>
/// <param name="clock">The clock.</param>
internal sealed class RerunOnce(TimeProvider clock)
{
    private static readonly TimeSpan _kept = TimeSpan.FromSeconds(60);

    private readonly TimeProvider _clock = clock;
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    internal Entry Of(string key) => _entries.GetOrAdd(key, static _ => new Entry());

    internal sealed class Entry
    {
        private (RerunReviewChecksResponse Answer, DateTimeOffset At)? _said;

        internal SemaphoreSlim Turn { get; } = new(1, 1);

        internal RerunReviewChecksResponse? Said(DateTimeOffset now) => _said is var (answer, at) && now - at < _kept ? answer : null;

        internal void Keep(RerunReviewChecksResponse answer, DateTimeOffset now) => _said = (answer, now);
    }

    internal DateTimeOffset Now => _clock.GetUtcNow();
}
