namespace Aw.Sindri.Infrastructure.Meta;

/// <summary>
/// Serializes mutating aw-meta runs ('gate-run' and 'merge-run') per (team, pr) so overlapping workflow runs
/// never clobber the team's shared gates/&lt;pr&gt;/tree worktree; disposes each slot once its last waiter leaves.
/// </summary>
internal sealed class MetaGateKeyedLock
{
    private readonly Lock _lock = new();
    private readonly Dictionary<(string Team, int Pr), Slot> _slots = [];

    internal async Task<T> Run<T>((string Team, int Pr) key, Func<Task<T>> work, CancellationToken cancellationToken)
    {
        var slot = Acquire(key);
        var entered = false;
        try
        {
            await slot.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            entered = true;
            return await work().ConfigureAwait(false);
        }
        finally
        {
            if (entered)
            {
                _ = slot.Gate.Release();
            }

            Release(key, slot);
        }
    }

    private Slot Acquire((string Team, int Pr) key)
    {
        lock (_lock)
        {
            if (!_slots.TryGetValue(key, out var slot))
            {
                slot = new Slot();
                _slots[key] = slot;
            }

            slot.Users++;
            return slot;
        }
    }

    private void Release((string Team, int Pr) key, Slot slot)
    {
        var dispose = false;
        lock (_lock)
        {
            slot.Users--;
            if (slot.Users == 0)
            {
                _ = _slots.Remove(key);
                dispose = true;
            }
        }

        if (dispose)
        {
            slot.Gate.Dispose();
        }
    }

    private sealed class Slot
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);

        public int Users { get; set; }
    }
}
