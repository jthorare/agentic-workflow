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
            OnChanged(nameof(StatusWord));
            OnChanged(nameof(CardLine));
            OnChanged(nameof(DetailAgentStatus));
            RefreshQuickAction();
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

    /// <summary>True while the rail's empty terminal has its own Start, so the panel's header offers no second one.</summary>
    public bool RailOffersStart
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(ShowPanelPrimary));
        }
    }

    /// <summary>True when the panel's header shows the primary Quick Action.</summary>
    public bool ShowPanelPrimary => HasPrimaryQuickAction && !(RailOffersStart && PrimaryQuickAction?.Kind == BoardCardQuickActionKind.MoveToColumn);

    /// <summary>True when the card in its column shows the note: not while the panel beside it shows the same words.</summary>
    public bool ShowsNoteOnBoard => HasNote && !IsSelected;

    /// <summary>Detail panel agent status pill word.</summary>
    public string DetailAgentStatus => SaysEnded ? Labels.BoardSessionEnded : LiveAgentStatus;

    // a question or a failure says more than the end does
    private bool SaysEnded => AgentEnded && !IsWaiting && !IsFailed && !IsStarting;

    // what the pill says while nothing is known to have ended
    private string LiveAgentStatus =>
        _status is not null ? StatusWord
        : IsFailed ? "Failed"
        : IsWaiting ? "Waiting"
        : IsSessionOnly ? (IsActive ? "Running" : "Idle")
        : IsActive ? "Working"
        : IsPrMerged ? "Merged"
        : IsDoneColumn ? "Done"
        : HasPr ? "PR open"
        : "Idle";
}
