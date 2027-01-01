using Aw.Kernel.Registration;

namespace Aw.Sindri.Features.Mate;

/// <summary>One watch at a time per home (issue 5730): one control plane serves a home, and the scan store and the progress file have one owner.</summary>
[AwService(AwServiceLifetime.Singleton)]
internal sealed class MateWatchGate
{
    private int _held;

    /// <summary>Takes the watch.</summary>
    /// <returns>A lease to dispose, or null when a watch is already running.</returns>
    internal IDisposable? TryEnter() => Interlocked.CompareExchange(ref _held, 1, 0) == 0 ? new Lease(this) : null;

    private sealed class Lease(MateWatchGate gate) : IDisposable
    {
        public void Dispose() => Interlocked.Exchange(ref gate._held, 0);
    }
}
