using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Testing;

/// <summary>Keeps every state change in order.</summary>
public sealed class RecordingLinkObserver(TimeProvider? clock = null) : ILinkObserver
{
    private readonly Lock _lock = new();
    private readonly List<LinkState> _states = [];
    private readonly List<DateTimeOffset> _times = [];

    /// <summary>Gets every state told, in order.</summary>
    public IReadOnlyList<LinkState> States
    {
        get
        {
            lock (_lock)
            {
                return [.. _states];
            }
        }
    }

    /// <summary>Gets when each state was told, by the clock the observer was given (the epoch of the unix clock when it was given none).</summary>
    public IReadOnlyList<DateTimeOffset> Times
    {
        get
        {
            lock (_lock)
            {
                return [.. _times];
            }
        }
    }

    /// <summary>Gets the phase of every state told, in order.</summary>
    public IReadOnlyList<LinkPhase> Phases => [.. States.Select(static s => s.Phase)];

    /// <summary>Gets the state text of everything told, for a search for a secret.</summary>
    public string Text => string.Join('\n', States.Select(static s => s.ToString()));

    /// <inheritdoc />
    public void Changed(ComputerId computer, LinkState state)
    {
        lock (_lock)
        {
            _states.Add(state);
            _times.Add(clock?.GetUtcNow() ?? DateTimeOffset.UnixEpoch);
        }
    }
}
