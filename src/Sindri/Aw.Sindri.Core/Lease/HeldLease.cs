namespace Aw.Sindri.Core.Lease;

/// <summary>
/// The grant this process holds, if any: set when the control plane starts, updated on renewal, cleared on stop or loss. A grant that ran out
/// while the ledger was busy pauses the writes (issue 7057): there is no grant, and the ledger refuses every write until a new epoch is held.
/// </summary>
public sealed class HeldLease
{
    private readonly Lock _gate = new();
    private LeaseGrant? _grant;
    private LeasePause? _pause;
    private bool _letGo;   // the process gave the lease up or lost it: a pause that still stands is not its own any more
    private TaskCompletionSource _resumed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The current grant, or null.</summary>
    public LeaseGrant? Current => Volatile.Read(ref _grant);

    /// <summary>The last pause: the one that lasts now (no end), or the last one that ended; null when there was none.</summary>
    public LeasePause? Pause => Volatile.Read(ref _pause);

    /// <summary>True while the writes are paused.</summary>
    public bool IsPaused => Pause is { Until: null };

    /// <summary>
    /// The grant this process answers for: the current one, or in a pause the one that ran out, because the process still owns what it started. Null once it let go
    /// (<see cref="Clear"/>), also when the pause stands. Never write under it: a write needs <see cref="Current"/>.
    /// </summary>
    public LeaseGrant? Owned
    {
        get
        {
            lock (_gate)
            {
                return _grant ?? (IsPaused && !_letGo ? _pause?.Expired : null);
            }
        }
    }

    /// <summary>Waits until the writes are open again; it returns at once when they are not paused.</summary>
    /// <param name="cancellationToken">Ends the wait (a stop): a process that is stopping never opens its writes again.</param>
    /// <returns>A task that completes when a pause ended.</returns>
    public Task WhenResumed(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return IsPaused ? _resumed.Task.WaitAsync(cancellationToken) : Task.CompletedTask;
        }
    }

    /// <summary>Records <paramref name="grant"/> as held.</summary>
    /// <param name="grant">The grant.</param>
    public void Hold(LeaseGrant grant)
    {
        lock (_gate)
        {
            _letGo = false;
            Volatile.Write(ref _grant, grant);
        }
    }

    /// <summary>
    /// Holds <paramref name="next"/> only if the current grant is still <paramref name="expected"/>, so a renewal that
    /// finishes after a stop cleared the grant doesn't bring it back.
    /// </summary>
    /// <param name="expected">The grant the caller read.</param>
    /// <param name="next">The grant to hold instead.</param>
    /// <returns>True when it was replaced.</returns>
    public bool Replace(LeaseGrant expected, LeaseGrant next)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_grant, expected))
            {
                return false;
            }

            Volatile.Write(ref _grant, next);
            return true;
        }
    }

    /// <summary>Forgets <paramref name="expired"/> and pauses the writes, only if it is still the current grant.</summary>
    /// <param name="expired">The grant that ran out.</param>
    /// <param name="at">The current time.</param>
    /// <returns>True when the writes are paused now; false when a stop cleared the grant first.</returns>
    public bool PauseWrites(LeaseGrant expired, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(expired);
        lock (_gate)
        {
            if (!ReferenceEquals(_grant, expired))
            {
                return false;
            }

            _resumed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Volatile.Write(ref _pause, new LeasePause(expired, at, until: null));   // before the grant goes: a write that still read it is refused by the ledger
            Volatile.Write(ref _grant, value: null);
            return true;
        }
    }

    /// <summary>Holds <paramref name="next"/>, a grant with a new epoch, and ends the pause.</summary>
    /// <param name="next">The new grant.</param>
    /// <param name="at">The current time.</param>
    /// <returns>True when a pause ended; false when there was none, or a stop let go of the lease first.</returns>
    public bool ResumeWrites(LeaseGrant next, DateTimeOffset at)
    {
        lock (_gate)
        {
            if (_letGo || _pause is not { Until: null } pause)
            {
                return false;
            }

            Volatile.Write(ref _grant, next);
            Volatile.Write(ref _pause, new LeasePause(pause.Expired, pause.From, at));
            _ = _resumed.TrySetResult();
            return true;
        }
    }

    /// <summary>Forgets the grant (released or lost). A pause stays: a process that lost its lease in one writes nothing more.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _letGo = true;
            Volatile.Write(ref _grant, value: null);
        }
    }
}
