using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The load of this computer, read again at most every <see cref="_current"/>: many waiting cards ask in the same pass.</summary>
/// <param name="counters">Reads the computer's counters.</param>
/// <param name="heavyWaiting">How many builds and tests wait for a slot.</param>
/// <param name="time">The clock.</param>
internal sealed class HostLoadReader(Func<CancellationToken, ValueTask<HostCounters>> counters, Func<int> heavyWaiting, TimeProvider time)
    : IHostLoad, IDisposable
{
    private static readonly TimeSpan _current = TimeSpan.FromSeconds(5);

    // why: the swap counter only grows, so a rate needs two readings. An old first one would spread a burst of now over the quiet time before it
    private static readonly TimeSpan _comparable = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _apart = TimeSpan.FromSeconds(1);

    private readonly SemaphoreSlim _turn = new(1, 1);
    private (HostCounters Counters, DateTimeOffset At)? _last;
    private HostLoad _load = new();

    public async ValueTask<HostLoad> Read(CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_last is { } last && time.GetUtcNow() - last.At < _current)
            {
                return _load;
            }

            if (_last is not { } first || time.GetUtcNow() - first.At > _comparable)
            {
                first = (await counters(cancellationToken).ConfigureAwait(false), time.GetUtcNow());
                await Task.Delay(_apart, time, cancellationToken).ConfigureAwait(false);
            }

            var now = (Counters: await counters(cancellationToken).ConfigureAwait(false), At: time.GetUtcNow());
            _load = new HostLoad(now.Counters.FreeMemory, Rate(first, now), (int?)(now.Counters.Load * 100 / Environment.ProcessorCount), heavyWaiting());
            _last = now;
            return _load;
        }
        finally
        {
            _ = _turn.Release();
        }
    }

    public void Dispose() => _turn.Dispose();

    private static long? Rate((HostCounters Counters, DateTimeOffset At) from, (HostCounters Counters, DateTimeOffset At) to) =>
        to.Counters.SwappedOut - from.Counters.SwappedOut is { } bytes && to.At > from.At ? (long)(Math.Max(0, bytes) / (to.At - from.At).TotalSeconds) : null;
}
