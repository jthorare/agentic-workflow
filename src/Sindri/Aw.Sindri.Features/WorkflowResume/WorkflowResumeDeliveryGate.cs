using System.Collections.Concurrent;

namespace Aw.Sindri.Features.WorkflowResume;

/// <summary>
/// In-process single-flight gate keyed by resume intent idempotency key (issue 5252).
/// Prevents a live Phase 2 delivery in <see cref="ResumeWorkflowService"/> and a background pass in <see cref="WorkflowResumeReconciler"/> from delivering the same intent concurrently in the same process.
/// </summary>
internal sealed class WorkflowResumeDeliveryGate
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.Ordinal);

    /// <summary>Acquires exclusive in-process delivery ownership for <paramref name="intentKey"/>.</summary>
    /// <param name="intentKey">The intent's idempotency key.</param>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>A handle that releases the gate on dispose.</returns>
    public async ValueTask<IDisposable> Acquire(string intentKey, CancellationToken cancellationToken)
    {
        var sem = _locks.GetOrAdd(intentKey, static _ => new SemaphoreSlim(1, 1));
        await sem.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new Release(sem);
    }

    /// <summary>Attempts to acquire exclusive in-process delivery ownership immediately without blocking (used by the background reconciler so it defers any intent actively delivering live).</summary>
    /// <param name="intentKey">The intent's idempotency key.</param>
    /// <returns>A release handle if acquired, or null if another caller in this process currently holds it.</returns>
    public IDisposable? TryAcquire(string intentKey)
    {
        var sem = _locks.GetOrAdd(intentKey, static _ => new SemaphoreSlim(1, 1));
        return sem.Wait(0) ? new Release(sem) : null;
    }

    private sealed class Release(SemaphoreSlim sem) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                _ = sem.Release();
            }
        }
    }
}
