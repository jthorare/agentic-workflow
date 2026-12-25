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

    /// <summary>The rows of the screen as drawn.</summary>
    public IReadOnlyList<string> Rows { get; private set; } = [];

    public int CachedScreenCount => _cache.Count;

    /// <summary>"Ended 14:02" on an ended pane; empty otherwise.</summary>
    public string EndedText => _endedAt is { } at ? Labels.TerminalEndedAt(at) : string.Empty;

    public bool CanRemoveWorktree => State == TerminalState.Ended && Target is { Kind: TerminalKind.OneOff, WorktreePath.Length: > 0 };

    public bool CanDiscardSession => State == TerminalState.Ended && Target is { Kind: TerminalKind.OneOff };

    public bool CanCopyResume => (State is TerminalState.Ended or TerminalState.CantAttach or TerminalState.Gone || IsStuck) && Resume.Length > 0;

    private string Resume => Target is not { } t ? string.Empty : t.ResumeCommand.Length > 0 ? t.ResumeCommand : Acts?.ResumeOf?.Invoke(t.Key) ?? string.Empty;

    public bool CanJump => State == TerminalState.CantAttach || IsStuck;

    /// <summary>The card's reason: why a terminal can't attach, or that tmux is gone.</summary>
    public string CardReason =>
        State == TerminalState.CantAttach
            ? Target is { CantAttachReason.Length: > 0 } t ? t.CantAttachReason : Labels.TerminalNoPane
            : State == TerminalState.Gone ? Labels.TerminalSessionGone
            : IsStuck ? Labels.TerminalStillCantTell(_notReached)
            : State == TerminalState.CantTell ? Labels.TerminalCantTellReason : string.Empty;

    /// <summary>The card's last screen: the transcript's tail.</summary>
    public string CardTail => State == TerminalState.CantAttach ? Target?.TailText ?? string.Empty : string.Empty;

    /// <summary>The buttons of the card or banner in this state, in Tab order; empty when the state has none.</summary>
    public IReadOnlyList<TerminalCardButton> CardButtons => State switch
    {
        TerminalState.CantReachSindri => [TerminalCardButton.RetryNow],
        TerminalState.CantTell => [TerminalCardButton.RetryNow, .. If(CanJump, TerminalCardButton.Jump), .. If(CanCopyResume, TerminalCardButton.CopyResume)],
        TerminalState.TakenOver => [TerminalCardButton.TakeItBack],
        TerminalState.CantAttach => [TerminalCardButton.Jump, .. If(CanCopyResume, TerminalCardButton.CopyResume)],
        TerminalState.Gone => [.. If(CanCopyResume, TerminalCardButton.CopyResume)],
        TerminalState.Ended => [.. If(CanCopyResume, TerminalCardButton.CopyResume), .. If(CanRemoveWorktree, TerminalCardButton.RemoveWorktree), .. If(CanDiscardSession, TerminalCardButton.DiscardSession)],
        TerminalState.Connecting or TerminalState.Reconnecting or TerminalState.Starting or TerminalState.Attached => [],
        _ => [],
    };

    /// <summary>The card as the view draws it, buttons with their focus ring.</summary>
    public IReadOnlyList<TerminalCardButtonItem> CardButtonItems => [.. CardButtons.Select((b, i) => new TerminalCardButtonItem(b, ButtonLabel(b), Side == TerminalSide.Card && i == FocusedButton))];

    /// <summary>True when a card sits over the pane (Can't reach, open in another window, Can't attach, Gone).</summary>
    public bool HasCard => State is TerminalState.CantTell or TerminalState.CantReachSindri or TerminalState.TakenOver or TerminalState.CantAttach or TerminalState.Gone;

    /// <summary>True when the ended banner sits under the frozen screen.</summary>
    public bool HasBanner => State == TerminalState.Ended;

    /// <summary>The card's heading: the state word.</summary>
    public string CardTitle => HasCard ? StateWord : string.Empty;

    /// <summary>The card's sentence under the heading.</summary>
    public string CardBody => State == TerminalState.CantReachSindri ? (_refused ? Labels.TerminalTokenRefused + " " : string.Empty) + Labels.TerminalEscCloses + "." : CardReason;

    /// <summary>The index in <see cref="CardButtons"/> that has focus while <see cref="TerminalSide.Card"/> does.</summary>
    public int FocusedButton { get; private set; }

    /// <summary>The label of a card button.</summary>
    /// <param name="button">The button.</param>
    /// <returns>Its words.</returns>
    public static string ButtonLabel(TerminalCardButton button) => button switch
    {
        TerminalCardButton.RetryNow => Labels.TerminalRetryNow,
        TerminalCardButton.TakeItBack => Labels.TerminalTakeItBack,
        TerminalCardButton.Jump => Labels.TerminalJump,
        TerminalCardButton.CopyResume => Labels.TerminalCopyResume,
        TerminalCardButton.RemoveWorktree => Labels.TerminalRemoveWorktree,
        TerminalCardButton.DiscardSession => Labels.TerminalDiscardSession,
        _ => string.Empty,
    };

    /// <summary>Presses a card button (a click, or Enter on the focused one).</summary>
    /// <param name="button">The button.</param>
    public void Press(TerminalCardButton button)
    {
        switch (button)
        {
            case TerminalCardButton.RetryNow:
                RetryNow();
                break;
            case TerminalCardButton.TakeItBack:
                TakeItBack();
                break;
            case TerminalCardButton.Jump:
                _ = Jump(CancellationToken.None);
                break;
            case TerminalCardButton.CopyResume:
                _ = CopyResume(CancellationToken.None);
                break;
            case TerminalCardButton.RemoveWorktree:
                RemoveWorktree();
                break;
            case TerminalCardButton.DiscardSession:
                DiscardSession();
                break;
            default:
                break;
        }
    }

    // why: the answer is about the target the button was on; a pane that moved on meanwhile says nothing of it
    private async Task Jump(CancellationToken cancellationToken)
    {
        if (Target is not { } target)
        {
            return;
        }

        var version = TargetVersion;
        ActNote = Labels.RexOpening;
        var why = Acts is null ? Labels.TerminalNoJump : await Acts.Jump(target, cancellationToken).ConfigureAwait(true);
        if (version == TargetVersion)
        {
            ActNote = why ?? string.Empty;
        }
    }

    private async Task CopyResume(CancellationToken cancellationToken)
    {
        var command = Resume;
        var version = TargetVersion;
        var copied = command.Length > 0 && Acts?.Clipboard is { } clipboard && await clipboard.SetText(command, cancellationToken).ConfigureAwait(true);
        if (version == TargetVersion)
        {
            ActNote = copied ? Labels.Copied : Labels.TerminalCopyFailed;
        }
    }

    /// <summary>The page learned more about the shown session (how to resume it): the buttons are drawn again.</summary>
    internal void ActsChanged() => Refresh();

    private static TerminalCardButton[] If(bool can, TerminalCardButton button) => can ? [button] : [];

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
            OnChanged(nameof(Rows));   // the screen was live already, so a frame changes nothing else (issue 5997)
            return;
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
        Target = target;
        (_armedUntil, ControlLine, ActNote) = (null, string.Empty, string.Empty);
        State = target is null || target.CanAttach ? TerminalState.Connecting : TerminalState.CantAttach;
        Side = TerminalSide.List;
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
