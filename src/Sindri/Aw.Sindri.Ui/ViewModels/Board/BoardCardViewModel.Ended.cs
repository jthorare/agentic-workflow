using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What a card says once its rail learnt where its agent stands (<see cref="BoardCardViewModel"/>, continued; issue 6774).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>True once the card's agent is known to have ended: the card says Ended and offers Resume.</summary>
    public bool AgentEnded
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            if (!value)
            {
                (ResumeRefusal, AgentStopped) = (null, false);
            }

            _endedWith = [.. _sessions, LatestRunLaunchSession, RailSession ?? string.Empty];
            OnChanged(nameof(StatusWord));
            OnChanged(nameof(CardLine));
            OnChanged(nameof(DetailAgentStatus));
            RefreshQuickAction();
        }
    }

    /// <summary>True when a person stopped the ended agent: the card says so, since "Ended" could be a crash (issue 7150).</summary>
    public bool AgentStopped
    {
        get;
        private set
        {
            if (field != value)
            {
                Set(ref field, value);
                OnChanged(nameof(StatusWord));
                OnChanged(nameof(CardLine));
                OnChanged(nameof(DetailAgentStatus));
            }
        }
    }

    private string EndedWord => AgentStopped ? Labels.BoardSessionStopped : Labels.BoardSessionEnded;

    /// <summary>Why Resume would be refused for the ended agent; null when nothing refuses it.</summary>
    internal CardSeatRefusalView? ResumeRefusal
    {
        get;
        set
        {
            if (!Equals(field, value))
            {
                field = value;
                OnChanged(nameof(ResumeRefusedText));
                OnChanged(nameof(ShowsResumeRefusal));
                RefreshQuickAction();
            }
        }
    }

    /// <summary>Why Resume would be refused, and where to go on: the opened card says what to do. Empty when nothing refuses it.</summary>
    public string ResumeRefusedText => ResumeRefusal is { } refusal ? $"{BoardText.RefusalReason(refusal)} {Labels.BoardResumeRefusedOpen}" : string.Empty;

    /// <summary>True when the card in its column says why: not while the panel beside it shows the same words.</summary>
    public bool ShowsResumeRefusal => ResumeRefusal is not null && !IsSelected;

    /// <summary>What the column's menu button shows: an arrow beside the primary action, the word where the action is refused, so no lone arrow stands for it.</summary>
    public string ColumnMenuText => ResumeRefusal is null || HasPrimaryQuickAction ? "▾" : Labels.BoardQuickActionMore;

    /// <summary>The session the card's rail showed last, which the card may not list yet.</summary>
    internal string? RailSession { get; set; }

    /// <summary>The session of the card's seat while its agent runs, which the open card's terminal shows; null for a card that is not open.</summary>
    internal string? SeatSession
    {
        get;
        set
        {
            if (!string.Equals(field, value, StringComparison.Ordinal))
            {
                Set(ref field, value);
                OnChanged(nameof(CanOpenInRex));
                OnChanged(nameof(RexTip));
                OnChanged(nameof(CanPeek));
                RefreshQuickAction();
            }
        }
    }

    /// <summary>The agent Open in Rex and Peek name: the seat's, else the card's <see cref="PrimarySessionId"/>.</summary>
    internal string? RunningSessionId => SeatSession ?? PrimarySessionId;

    // the sessions that were known when the agent ended
    private HashSet<string> _endedWith = new(StringComparer.Ordinal);

    // why: a card nobody has open learns from the board's read alone that an agent runs again
    private void ForgetEndOnceRunning()
    {
        if (AgentEnded && (IsAtWork || IsRunWaiting || !_endedWith.IsSupersetOf(_sessions)))
        {
            (AgentEnded, ConversationLost) = (false, false);
        }
    }

    // why: absent means unknown, so a read never takes Ended away; a start in flight is newer than a read that says ended
    private void ReadEnd(bool ended, CardSeatRefusalView? refusal, bool stopped)
    {
        if (ended && !IsStarting && !IsAtWork && !IsRunWaiting)
        {
            (AgentEnded, ResumeRefusal, AgentStopped) = (true, refusal, stopped);
        }
    }

    /// <summary>True when the ended agent's conversation is lost, so the card offers Start and not Resume.</summary>
    public bool ConversationLost
    {
        get;
        set
        {
            if (field != value)
            {
                Set(ref field, value);
                RefreshQuickAction();
            }
        }
    }

    /// <summary>True when the panel's header shows the primary Quick Action: never Start or Resume, which the rail has.</summary>
    public bool ShowPanelPrimary => HasPrimaryQuickAction && PrimaryQuickAction?.Kind != BoardCardQuickActionKind.Wake;

    /// <summary>What the panel's menu button shows: an arrow beside the primary action, else the word, so it never stands as a lone arrow.</summary>
    public string PanelMenuText => ShowPanelPrimary ? "▾" : Labels.BoardQuickActionMore;

    /// <summary>True while a session, a Rex block or a run's agent is on the card.</summary>
    internal bool HasAgent => SessionCount > 0 || CanOpenInRex || IsRunChipRunning || IsRunChipWaiting;

    /// <summary>True when the card in its column shows the note: not while the panel beside it shows the same words.</summary>
    public bool ShowsNoteOnBoard => HasNote && !IsSelected;

    /// <summary>Detail panel agent status pill word.</summary>
    public string DetailAgentStatus => SaysEnded ? EndedWord : LiveAgentStatus;

    // a question or a failure says more than the end does
    private bool SaysEnded => AgentEnded && !IsWaiting && !IsFailed && !IsStarting;

    // what the pill says while nothing is known to have ended
    private string LiveAgentStatus =>
        _status is not null ? AgentStatusText
        : IsFailed ? "Failed"
        : IsWaiting ? "Waiting"
        : IsSessionOnly ? (IsActive ? "Running" : "Idle")
        : IsActive ? "Working"
        : IsPrMerged ? "Merged"
        : IsDoneColumn ? "Done"
        : HasPr ? "PR open"
        : "Idle";
}
