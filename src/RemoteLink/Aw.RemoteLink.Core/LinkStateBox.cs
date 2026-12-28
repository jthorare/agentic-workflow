namespace Aw.RemoteLink.Core;

/// <summary>
/// The one place a link's state lives. It tells the observer of each change, in order, while it holds the lock, so the observer sees no state out of turn.
/// It also decides when a link may read connected: a proof (a dial or a probe) counts only when the app has not slept since the proof began. iOS freezes the app
/// between two instructions, so an answer read after the return may be from before it.
/// </summary>
internal sealed class LinkStateBox(ComputerId computer, ILinkObserver observer)
{
    private readonly Lock _lock = new();
    private LinkState _state = LinkState.Idle;
    private bool _suspended;
    private int _round;
    private int _told;

    /// <summary>Gets the state now.</summary>
    internal LinkState Current
    {
        get
        {
            lock (_lock)
            {
                return _state;
            }
        }
    }

    /// <summary>Gets how many states were told: a call remembers it when it begins, to know later that it has said something.</summary>
    internal int Told
    {
        get
        {
            lock (_lock)
            {
                return _told;
            }
        }
    }

    /// <summary>Gets a value indicating whether a call that began at <paramref name="told"/> has said how it ended.</summary>
    /// <param name="told">The <see cref="Told"/> the call began with.</param>
    /// <returns>True when a state was told since, and it is one a call ends in.</returns>
    internal bool EndedSince(int told)
    {
        lock (_lock)
        {
            return _told != told && _state.Phase is LinkPhase.Idle or LinkPhase.CheckingHostKey or LinkPhase.Failed or LinkPhase.Connected;
        }
    }

    /// <summary>Gets the number a proof remembers when it begins and hands to <see cref="Prove"/> when it ends; every resume and every changed network makes a new one.</summary>
    internal int Round
    {
        get
        {
            lock (_lock)
            {
                return _round;
            }
        }
    }

    /// <summary>Gets a value indicating whether the app is off the screen.</summary>
    internal bool Suspended
    {
        get
        {
            lock (_lock)
            {
                return _suspended;
            }
        }
    }

    /// <summary>Gets a value indicating whether the app is on the screen and waits for a proof.</summary>
    internal bool WantsProof
    {
        get
        {
            lock (_lock)
            {
                return !_suspended && _state.Phase == LinkPhase.CheckingLink;
            }
        }
    }

    /// <summary>Sets the state; the same state again tells nobody.</summary>
    /// <param name="next">The new state.</param>
    internal void Set(LinkState next)
    {
        lock (_lock)
        {
            Tell(next);
        }
    }

    /// <summary>The link just worked: connected, or still being checked when the app sleeps or slept since the proof began.</summary>
    /// <param name="localPort">The loopback port of the forward.</param>
    /// <param name="round">The <see cref="Round"/> the proof began in.</param>
    internal void Prove(int localPort, int round)
    {
        lock (_lock)
        {
            Tell(_suspended || round != _round ? LinkState.CheckingLink : LinkState.Connected(localPort));
        }
    }

    /// <summary>The app leaves the screen: a connected link is in doubt from here on.</summary>
    internal void Suspend()
    {
        lock (_lock)
        {
            _suspended = true;
            Doubt();
        }
    }

    /// <summary>The app is back: what was proven before now is old.</summary>
    internal void Resume()
    {
        lock (_lock)
        {
            _suspended = false;
            _round++;
            Doubt();
        }
    }

    /// <summary>The phone has another network: what was proven before now is old. With the app off the screen nothing changes.</summary>
    /// <returns>True when the app is on the screen.</returns>
    internal bool Moved()
    {
        lock (_lock)
        {
            if (_suspended)
            {
                return false;
            }

            _round++;
            Doubt();
            return true;
        }
    }

    private void Doubt()
    {
        if (_state.Phase == LinkPhase.Connected)
        {
            Tell(LinkState.CheckingLink);
        }
    }

    private void Tell(LinkState next)
    {
        if (_state == next)
        {
            return;
        }

        _state = next;
        _told++;
        observer.Changed(computer, next);
    }
}
