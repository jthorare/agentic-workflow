namespace Aw.RemoteLink.Core;

/// <summary>The one place a link's state lives. It tells the observer of each change, in order, while it holds the lock, so the observer sees no state out of turn.</summary>
internal sealed class LinkStateBox(ComputerId computer, ILinkObserver observer)
{
    private readonly Lock _lock = new();
    private LinkState _state = LinkState.Idle;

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

    /// <summary>Sets the state; the same state again tells nobody.</summary>
    /// <param name="next">The new state.</param>
    internal void Set(LinkState next)
    {
        lock (_lock)
        {
            if (_state == next)
            {
                return;
            }

            _state = next;
            observer.Changed(computer, next);
        }
    }
}
