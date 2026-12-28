#pragma warning disable MA0182 // see TerminalViewViewModel.cs
namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The terminal view (continued): the Connection rules (agents spec §15.3 "Connection"): retries, the 30 s rule, a second view, keys before `ready`.</summary>
internal sealed partial class TerminalViewViewModel
{
    private static readonly TimeSpan[] _retryDelays = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(15)];

    private static readonly TimeSpan _lostAfter = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan _keyWait = TimeSpan.FromSeconds(1);

    private readonly List<(string Key, DateTimeOffset At)> _queued = [];
    private bool _agentReported;
    private DateTimeOffset? _lostAt;
    private DateTimeOffset? _retryAt;
    private int _attempt;
    private bool _refused;
    private TerminalSide? _sideBeforeGone;
    private DateTimeOffset? _cantTellSince;   // the first 4017 since the terminal was last anything else
    private string NotReached { get; set; } = string.Empty;
    private static readonly TimeSpan _stuckAfter = TimeSpan.FromMinutes(1);

    // why: past a minute "trying again" says nothing, so the pane names what was not reached and offers the ways out (#6394)
    private bool IsStuck => State == TerminalState.CantTell && _cantTellSince is { } since && Clock.GetUtcNow() - since >= _stuckAfter;

    /// <summary>How many times the header word flashed because a key was dropped.</summary>
    public int FlashCount { get; private set; }

    /// <summary>The wait before the next retry; null when none is pending.</summary>
    public TimeSpan? RetryIn => _retryAt is { } at && State is TerminalState.Reconnecting or TerminalState.CantReachSindri
        ? TimeSpan.FromTicks(Math.Max(0, (at - Clock.GetUtcNow()).Ticks))
        : null;

    /// <summary>True from a lost connection until the next `ready`: a socket that opens then is a redial.</summary>
    public bool WasLost => _lostAt is not null;

    public bool ShowRetryNow => State == TerminalState.CantReachSindri;

    public bool ShowTakeItBack => State == TerminalState.TakenOver;

    /// <summary>The socket is opening.</summary>
    public void SocketOpening()
    {
        if (State is not (TerminalState.Starting or TerminalState.Attached or TerminalState.CantReachSindri or TerminalState.TakenOver) && !IsStuck)
        {
            State = TerminalState.Connecting;
        }

        Refresh();
    }

    /// <summary>The socket was let go while the pane is off screen: keys wait for the next one instead of going nowhere.</summary>
    public void SocketReleased()
    {
        if (State is TerminalState.Attached or TerminalState.Starting)
        {
            State = TerminalState.Connecting;
            Refresh();
        }
    }

    /// <summary>The `ready` message arrived.</summary>
    /// <returns>The keys that waited for it and are still fresh, in order.</returns>
    public IReadOnlyList<string> Ready()
    {
        var now = Clock.GetUtcNow();
        var fresh = _queued.Where(q => now - q.At <= _keyWait).Select(q => q.Key).ToList();
        if (fresh.Count < _queued.Count)
        {
            FlashCount++;
        }

        _queued.Clear();
        _refused = false;
        // why: a session that was not there yet is here after all, so the keys go where they went before it said gone
        (Side, _sideBeforeGone) = (_sideBeforeGone ?? Side, null);
        (_lostAt, _retryAt, _attempt, _cantTellSince) = (null, null, 0, null);
        ActNote = string.Empty;
        State = Target is { IsStarting: true } && !_agentReported ? TerminalState.Starting : TerminalState.Attached;
        Refresh();
        return fresh;
    }

    /// <summary>The agent wrote its first hook state: Starting ends.</summary>
    public void AgentReportedState()
    {
        _agentReported = true;
        if (State == TerminalState.Starting)
        {
            State = TerminalState.Attached;
        }

        Refresh();
    }

    /// <summary>The socket dropped (no close code, a ping that went unanswered): focus goes back to the list at once.</summary>
    public void SocketDropped()
    {
        var now = Clock.GetUtcNow();
        _lostAt ??= now;
        _cantTellSince = null;
        _queued.Clear();
        Side = TerminalSide.List;
        IsDimmed = true;
        _retryAt = now + _retryDelays[Math.Min(_attempt, _retryDelays.Length - 1)];
        State = LostState(now);
        Refresh();
    }

    /// <summary>The server closed the socket with a code.</summary>
    /// <param name="code">4001 replaced, 4015 no pane, 4016 gone, 4017 Sindri can't tell yet; any other code retries like a drop.</param>
    /// <param name="reason">The close reason: the error code, and for 4017 what could not be asked.</param>
    public void SocketClosed(int code, string? reason = null)
    {
        _refused = false;
        switch (code)
        {
            case 4001:
                _cantTellSince = null;
                (State, Side, _retryAt, _lostAt) = (TerminalState.TakenOver, TerminalSide.List, null, null);
                IsDimmed = true;
                _queued.Clear();
                Refresh();
                break;
            case 1008:
                (State, Side, _retryAt, _lostAt) = (TerminalState.CantReachSindri, TerminalSide.List, null, null);
                IsDimmed = true;
                _refused = true;
                _queued.Clear();
                Refresh();
                break;
            case 4015:
                (State, Side, _retryAt) = (TerminalState.CantAttach, TerminalSide.List, null);
                Refresh();
                break;
            case 4016:
                _sideBeforeGone ??= Side;
                (State, Side, _retryAt) = (TerminalState.Gone, TerminalSide.List, null);
                IsDimmed = true;
                Refresh();
                break;
            case 4017:
                CantTellYet(reason);
                break;
            default:
                SocketDropped();
                break;
        }
    }

    // 4017: the server answered but couldn't ask what holds the session
    private void CantTellYet(string? reason)
    {
        var since = _cantTellSince ?? Clock.GetUtcNow();
        var onCard = Side == TerminalSide.Card;   // a retry's answer must not take the focus off a button
        _lostAt = null;   // Sindri answered, so the 30 s rule for "can't reach Sindri" starts over
        SocketDropped();
        _cantTellSince = since;
        NotReached = reason?.IndexOf(": ", StringComparison.Ordinal) is { } at and >= 0 ? reason[(at + 2)..] : string.Empty;
        State = TerminalState.CantTell;
        Side = onCard ? TerminalSide.Card : TerminalSide.List;
        Refresh();
    }

    /// <summary>A key the person typed with focus in the pane.</summary>
    /// <param name="key">The key name or text.</param>
    /// <returns>Sent now, queued until `ready`, or dropped.</returns>
    public TerminalKeyFate SendKey(string key)
    {
        ForgetAttachLine();
        switch (State)
        {
            case TerminalState.Attached or TerminalState.Starting:
                return TerminalKeyFate.Sent;
            case TerminalState.Connecting:
                _queued.Add((key, Clock.GetUtcNow()));
                return TerminalKeyFate.Queued;
            case TerminalState.Reconnecting or TerminalState.CantReachSindri or TerminalState.TakenOver or TerminalState.CantAttach or TerminalState.Gone or TerminalState.Ended or TerminalState.CantTell:
            default:
                FlashCount++;
                Refresh();
                return TerminalKeyFate.Dropped;
        }
    }

    private bool WaitsOnClock => _queued.Count > 0 || _retryAt is not null || _lostAt is not null || _armedUntil is not null;

    /// <summary>Moves the clock-driven rules: due retries, the 30 s rule, keys that waited too long.</summary>
    public void Tick()
    {
        if (!WaitsOnClock)
        {
            return;
        }

        ForgetStopAsk();
        var now = Clock.GetUtcNow();
        if (_queued.RemoveAll(q => now - q.At > _keyWait) > 0)
        {
            FlashCount++;
        }

        if (_retryAt is { } due && due <= now && State is TerminalState.Starting or TerminalState.Reconnecting or TerminalState.CantReachSindri or TerminalState.CantTell)
        {
            _attempt++;
            var stuck = IsStuck;
            _retryAt = null;
            State = stuck ? State : TerminalState.Connecting;
            Raise(SocketRequested);
        }

        if (_lostAt is not null && State is TerminalState.Reconnecting or TerminalState.Connecting or TerminalState.CantReachSindri)
        {
            State = LostState(now) == TerminalState.CantReachSindri ? TerminalState.CantReachSindri : State;
        }

        Refresh();
    }

    /// <summary>The session a start named is not there yet: it shows as starting, and with <paramref name="again"/> a new socket is asked after the next retry delay.</summary>
    /// <param name="again">Whether to dial again.</param>
    internal void NotThereYet(bool again)
    {
        _retryAt = again ? Clock.GetUtcNow() + _retryDelays[Math.Min(_attempt, _retryDelays.Length - 1)] : null;
        (State, IsDimmed) = (TerminalState.Starting, false);
        Refresh();
    }

    /// <summary>Retry now: asks for a socket at once.</summary>
    public void RetryNow()
    {
        _refused = false;
        _attempt++;
        _retryAt = null;
        State = IsStuck ? State : TerminalState.Connecting;
        Refresh();
        Raise(SocketRequested);
    }

    /// <summary>Take it back: opens a new socket, which closes the other window's view with 4001.</summary>
    public void TakeItBack()
    {
        State = TerminalState.Connecting;
        Refresh();
        Raise(SocketRequested);
    }

    private TerminalState LostState(DateTimeOffset now) => _lostAt is { } at && now - at >= _lostAfter ? TerminalState.CantReachSindri : TerminalState.Reconnecting;
}
