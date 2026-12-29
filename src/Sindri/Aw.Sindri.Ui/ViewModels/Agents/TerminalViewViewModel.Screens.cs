#pragma warning disable MA0182 // see TerminalViewViewModel.cs
namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The terminal view (continued): the screen, the cache of the last 8, switching, the ended freeze and the can't-attach card (agents spec §15.3, §15.5).</summary>
internal sealed partial class TerminalViewViewModel
{
    private const int CacheSize = 8;

    private readonly List<(string Key, IReadOnlyList<string> Rows)> _cache = [];
    private DateTimeOffset? _endedAt;

    /// <summary>True while the screen is stale: after a drop, from the cache, or frozen after the end.</summary>
    public bool IsDimmed { get; private set; }

    /// <summary>Monotonic counter incremented whenever the pane opens or switches to a target: guards async clipboard pastes from landing in a later session (#5449).</summary>
    internal long TargetVersion { get; private set; }

    /// <summary>The rows of the screen as drawn. A frame on a live screen changes them without a change event: the pane is drawn by the session, not by a binding.</summary>
    public IReadOnlyList<string> Rows { get; private set; } = [];

    public int CachedScreenCount => _cache.Count;

    /// <summary>"Ended 14:02" on an ended pane; empty otherwise.</summary>
    public string EndedText => _endedAt is { } at ? Labels.TerminalEndedAt(at) : string.Empty;

    public bool CanRemoveWorktree => State == TerminalState.Ended && Target is { Kind: TerminalKind.OneOff, WorktreePath.Length: > 0 };

    public bool CanDiscardSession => State == TerminalState.Ended && Target is { Kind: TerminalKind.OneOff };

    /// <summary>A screen came from the socket.</summary>
    /// <param name="rows">The ANSI lines of the whole screen.</param>
    /// <param name="dead">True when the pane's process has exited.</param>
    public void FrameReceived(IReadOnlyList<string> rows, bool dead)
    {
        Rows = rows;
        if (dead)
        {
            Freeze();
            return;
        }

        if (!IsDimmed)
        {
            return;   // the screen was live already: nothing binds to Rows, and a change raised here made every listener work once a frame (issues 5997, 5742)
        }

        IsDimmed = false;
        Refresh();
    }

    /// <summary>The pane shows the session's last picture while its socket opens: dimmed until the first live frame.</summary>
    internal void ShowsLastPicture()
    {
        IsDimmed = true;
        Refresh();
    }

    /// <summary>The rows above the live screen's top the pane shows (#3730); 0 is live.</summary>
    public int ScrollBack { get; private set; }

    /// <summary>True while the pane shows history: the header shows <see cref="ScrollBackText"/>.</summary>
    public bool IsScrolledBack => ScrollBack > 0;

    /// <summary>"Scrolled back 35 rows · any key returns to live", or empty on the live screen.</summary>
    public string ScrollBackText => ScrollBack > 0 ? Labels.TerminalScrolledBack(ScrollBack) : string.Empty;

    /// <summary>The pane's offset changed: a scroll went out, a key put it back on live, or a frame named the offset it was drawn for.</summary>
    /// <param name="back">Rows above the live screen's top; 0 is live.</param>
    internal void ScrolledBack(int back)
    {
        if (back == ScrollBack)
        {
            return;
        }

        ScrollBack = back;
        OnChanged(nameof(ScrollBack));
        OnChanged(nameof(IsScrolledBack));
        OnChanged(nameof(ScrollBackText));
    }

    /// <summary>The session ended while the view shows it (the row moved to Recently ended).</summary>
    public void SessionEnded() => Freeze();

    /// <summary>Switches the pane to another row: focus stays in the list, the cached screen shows dimmed until a live frame lands.</summary>
    /// <param name="target">The new row's session.</param>
    public void SwitchTo(TerminalTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (Target is { } old && Rows.Count > 0)
        {
            Store(old.Key, Rows);
        }

        Begin(target);
        if (target.CanAttach)
        {
            var hit = _cache.FindIndex(c => string.Equals(c.Key, target.Key, StringComparison.Ordinal));
            if (hit >= 0)
            {
                (Rows, IsDimmed) = (_cache[hit].Rows, true);
            }
        }

        Side = TerminalSide.List;
        Refresh();
    }

    /// <summary>Remove worktree on an ended one-off banner.</summary>
    public void RemoveWorktree()
    {
        if (CanRemoveWorktree && Target is { } t)
        {
            RemoveWorktreeRequested?.Invoke(this, new TerminalActEventArgs(t.ActId));
        }
    }

    /// <summary>Discard session on an ended one-off banner: ends the tmux session.</summary>
    public void DiscardSession()
    {
        if (CanDiscardSession && Target is { } t)
        {
            DiscardRequested?.Invoke(this, new TerminalActEventArgs(t.ActId));
        }
    }

    /// <summary>Detaches the view from its current target and resets connection and screen state without raising <see cref="CloseRequested"/>.</summary>
    public void Detach()
    {
        if (Target is null && State == TerminalState.Connecting && Rows.Count == 0 && _retryAt is null && _lostAt is null)
        {
            return;
        }

        Begin(target: null);
        _modalOpen = false;
        ScrolledBack(0);
        Refresh();
    }

    // Resets the connection and the screen for a new target, or clears them when detaching.
    private void Begin(TerminalTarget? target)
    {
        TargetVersion++;
        AttachLine = string.Empty;
        Uploads = null;   // the next socket sets its own: a file never goes to the session shown before
        Target = target;
        ShowHeld();
        (_armedUntil, ControlLine, ActNote) = (null, string.Empty, string.Empty);
        State = target is null || target.CanAttach ? TerminalState.Connecting : TerminalState.CantAttach;
        (Side, _sideBeforeGone) = (TerminalSide.List, null);
        Rows = [];
        IsDimmed = false;
        IsReadOnly = false;
        _refused = false;
        _queued.Clear();
        (_agentReported, _lostAt, _retryAt, _attempt, _endedAt, _otherClients, _cantTellSince) = (false, null, null, 0, null, 0, null);
    }

    private void Freeze()
    {
        State = TerminalState.Ended;
        Side = TerminalSide.List;
        IsDimmed = true;
        _endedAt = Clock.GetLocalNow();
        _retryAt = null;
        Refresh();
    }

    private void Store(string key, IReadOnlyList<string> rows)
    {
        _ = _cache.RemoveAll(c => string.Equals(c.Key, key, StringComparison.Ordinal));
        _cache.Add((key, rows));
        if (_cache.Count > CacheSize)
        {
            _cache.RemoveAt(0);
        }
    }
}
