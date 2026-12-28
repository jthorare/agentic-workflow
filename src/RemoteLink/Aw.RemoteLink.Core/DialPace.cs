namespace Aw.RemoteLink.Core;

/// <summary>
/// When a dial that no person asked for last began, shared by the reconnect and the dial after a return, so however often returns and network changes come, no such
/// dial begins sooner than <see cref="LinkRules.DialGap"/> after the last one.
/// </summary>
/// <param name="clock">The clock the gap runs on.</param>
internal sealed class DialPace(TimeProvider clock)
{
    private readonly Lock _lock = new();
    private long? _began;

    /// <summary>A dial begins now.</summary>
    internal void Began()
    {
        lock (_lock)
        {
            _began = clock.GetTimestamp();
        }
    }

    /// <summary>Waits out what is left of the gap; after a quiet time there is no wait.</summary>
    /// <param name="stop">Ends the wait.</param>
    /// <returns>A task that completes when a dial may begin.</returns>
    internal Task Wait(CancellationToken stop)
    {
        lock (_lock)
        {
            return _began is { } last && LinkRules.DialGap - clock.GetElapsedTime(last) is var rest && rest > TimeSpan.Zero
                ? Task.Delay(rest, clock, stop)
                : Task.CompletedTask;
        }
    }
}
