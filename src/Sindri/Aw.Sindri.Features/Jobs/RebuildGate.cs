using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Jobs;

/// <summary>One process-wide turn for costly builds. The scheduler returns before the job does, so the worker holds the turn.</summary>
internal sealed class RebuildGate(TimeProvider clock, Func<bool> underPressure) : IDisposable
{
    private readonly SemaphoreSlim _turn = new(1, 1);

    internal static bool HighMemoryLoad()
    {
        var info = GC.GetGCMemoryInfo();
        return info.HighMemoryLoadThresholdBytes > 0 && info.MemoryLoadBytes >= info.HighMemoryLoadThresholdBytes;
    }

    internal async ValueTask<IDisposable?> Enter(JobKind kind, bool automatic, Action<string> report, CancellationToken cancellationToken)
    {
        if (kind.Value is not ("BuildCodeIndex" or "RefreshContextMap" or "BuildContextMap" or "ScanContextConcepts" or "EmbedCodeIndex"))
        {
            return null;
        }

        if (_turn.CurrentCount == 0)
        {
            report("waiting for another index or map job");
        }

        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        var lease = new Lease(_turn);
        try
        {
            // The runtime samples load at GC time. Bound the wait so a stale sample cannot stop maintenance forever.
            for (var attempt = 0; automatic && attempt < 10 && underPressure(); attempt++)
            {
                report("high memory load, deferring rebuild for 30 seconds");
                await Task.Delay(TimeSpan.FromSeconds(30), clock, cancellationToken).ConfigureAwait(false);
            }

            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    public void Dispose() => _turn.Dispose();

    private sealed class Lease(SemaphoreSlim turn) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                _ = turn.Release();
            }
        }
    }
}
