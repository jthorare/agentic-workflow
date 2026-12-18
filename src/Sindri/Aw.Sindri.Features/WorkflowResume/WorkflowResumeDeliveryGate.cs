namespace Aw.Sindri.Features.WorkflowResume;

/// <summary>
/// In-process single-flight gate keyed by question key (issue 5252), with reference-counted entry cleanup so completed keys
/// never leak <see cref="SemaphoreSlim"/> handles or dictionary entries for the lifetime of 'sindri serve'.
/// </summary>
internal sealed class WorkflowResumeDeliveryGate
{
    private readonly Lock _sync = new();
    private readonly Dictionary<string, GateEntry> _locks = new(StringComparer.Ordinal);

    /// <summary>Number of currently tracked keys (for tests verifying zero handle leaks).</summary>
    internal int ActiveCount
    {
        get
        {
            lock (_sync)
            {
                return _locks.Count;
            }
        }
    }

    /// <summary>Acquires exclusive in-process ownership for <paramref name="key"/>.</summary>
    /// <param name="key">The question gate key.</param>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>A handle that releases the gate on dispose.</returns>
    public async ValueTask<IDisposable> Acquire(string key, CancellationToken cancellationToken)
    {
        var entry = Rent(key);
        try
        {
            await entry.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
            return new Release(this, key, entry);
        }
        catch
        {
            ReturnWithoutRelease(key, entry);
            throw;
        }
    }

    /// <summary>Attempts to acquire exclusive in-process ownership immediately without blocking (used by the background reconciler so it defers any intent actively delivering live).</summary>
    /// <param name="key">The question gate key.</param>
    /// <returns>A release handle if acquired, or null if another caller in this process currently holds it.</returns>
    public IDisposable? TryAcquire(string key)
    {
        var entry = Rent(key);
        if (entry.Semaphore.Wait(0))
        {
            return new Release(this, key, entry);
        }

        ReturnWithoutRelease(key, entry);
        return null;
    }

    private GateEntry Rent(string key)
    {
        lock (_sync)
        {
            if (!_locks.TryGetValue(key, out var entry))
            {
                entry = new GateEntry();
                _locks[key] = entry;
            }

            entry.RefCount++;
            return entry;
        }
    }

    private void ReturnWithoutRelease(string key, GateEntry entry)
    {
        lock (_sync)
        {
            DecrementLocked(key, entry);
        }
    }

    private void ReleaseEntry(string key, GateEntry entry)
    {
        lock (_sync)
        {
            _ = entry.Semaphore.Release();
            DecrementLocked(key, entry);
        }
    }

    private void DecrementLocked(string key, GateEntry entry)
    {
        entry.RefCount--;
        if (entry.RefCount == 0 && _locks.TryGetValue(key, out var current) && ReferenceEquals(current, entry))
        {
            _ = _locks.Remove(key);
            entry.Semaphore.Dispose();
        }
    }

    private sealed class GateEntry
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);

        public int RefCount { get; set; }
    }

    private sealed class Release(WorkflowResumeDeliveryGate owner, string key, GateEntry entry) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                owner.ReleaseEntry(key, entry);
            }
        }
    }
}
