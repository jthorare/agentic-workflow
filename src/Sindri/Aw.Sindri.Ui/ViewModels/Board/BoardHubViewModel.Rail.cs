using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What the side rail offers where no agent runs (<see cref="BoardHubViewModel"/>, continued; issue 6774): Start in an empty terminal, or Resume under the last screen.</summary>
internal sealed partial class BoardHubViewModel
{
    // the session a wake named, shown until the board's read says another one than it did at that moment
    private readonly Dictionary<string, (string Session, string? Before)> _woken = new(StringComparer.Ordinal);

    // the session each card showed last, so an ended one keeps its screen
    private readonly Dictionary<string, string> _railSessions = new(StringComparer.Ordinal);

    /// <summary>Raised when the rail attached to a session that a Start or a Resume named: the view gives the terminal the keys.</summary>
    internal event EventHandler? RailTakesKeys;

    /// <summary>Raised when Start, Resume or Try again is pressed, wherever the press was.</summary>
    internal event EventHandler? RailPressed;

    /// <summary>Raised when a press started no agent and Start stays.</summary>
    internal event EventHandler? RailRefused;

    // why: until the replies of a newly opened card are asked for, the ones held are the last card's
    private CardReplyDetailView? Seat => string.Equals(_replyCard, SelectedCard?.Id, StringComparison.Ordinal) ? _replyDetail : null;

    private string? SeatState => Seat?.Agent?.State;

    private bool RailScreenEnded => DetailTerminal is { Target: not null, State: TerminalState.Ended };

    // a read that failed, or an answer without a seat: nothing says whether an agent runs
    private bool SeatUnread => Seat is null ? ReplyNote.StartsWith(LoadFailed, StringComparison.Ordinal) : Seat.Agent is null;

    // a seat that was not read offers the button too: Sindri decides then whether it starts, resumes or shows the running agent
    private bool SeatFree => Seat is null ? SeatUnread : IsFree(SeatState);

    // Sindri would refuse a press, and says why on the seat
    private CardSeatRefusalView? Refused => Seat?.Agent is { Route: not "wake" } seat ? seat.Refusal : null;

    // why the last start failed; a press still works. Not beside a press on its way, nor beside a note over a failure that was there before
    private CardSeatRefusalView? StartFailure =>
        SeatFree && !Awaits && SelectedCard is { IsStarting: false } card && Seat?.Agent?.LastFailure is { } failure && !NoteHides(card, failure) ? failure : null;

    private string RefusedText => BoardText.Clean(Refused?.Detail) is { Length: > 0 } detail ? detail : Labels.RailAgentElsewhere;

    /// <summary>True when the rail has a terminal's screen, so it takes the wide side rail; an empty terminal fits the narrow one.</summary>
    public bool HasRailScreen => DetailTerminal.Target is not null;

    /// <summary>True when the rail shows an empty terminal: no screen is known.</summary>
    public bool ShowRailEmpty => IsStoredCard && DetailTerminal.Target is null;

    /// <summary>True when the empty terminal has its button: no agent runs, and no Start of this card waits.</summary>
    public bool ShowRailButton => SeatFree && Refused is null && SelectedCard is { HasStartResult: false };

    /// <summary>True when the bar under an ended screen has its button.</summary>
    public bool ShowRailResume => Refused is null;

    /// <summary>True when a line shows under the heading of the empty terminal.</summary>
    public bool ShowRailBody => RailBody.Length > 0 && (Refused is not null || ShowRailButton);

    /// <summary>True when the last screen of an ended agent shows with Resume under it.</summary>
    public bool ShowRailBar => IsStoredCard && (RailScreenEnded || RailStuck);

    /// <summary>True when the agent of the card ended and can be brought back.</summary>
    public bool RailResumes => !ConversationLost && (RailScreenEnded || string.Equals(SeatState, "ended", StringComparison.Ordinal));

    /// <summary>The one line under an ended screen: when it ended, and what the button does.</summary>
    public string RailBarText
    {
        get
        {
            if (Refused is not null)
            {
                return $"{RefusedText} {BoardText.Clean(Refused.Fix)}".TrimEnd();
            }

            if (RailStuck)
            {
                return Labels.RailNoTerminal;
            }

            if (StartFailure is { } failed)
            {
                return $"{BoardText.Clean(failed.Detail)} {BoardText.Clean(failed.Fix)}".TrimEnd();
            }

            var does = ConversationLost ? Labels.RailLostBody : Labels.RailResumeBody;
            return DetailTerminal.EndedText.Length > 0 ? $"{DetailTerminal.EndedText}. {does}" : does;
        }
    }

    // its agent ended and nothing of the conversation is left: a wake begins a new one
    private bool ConversationLost => Seat?.Agent is { Resumable: false } seat && string.Equals(seat.State, "ended", StringComparison.Ordinal);

    /// <summary>"Resume" for an ended agent, else "Start"; "Try again" while a started session doesn't appear.</summary>
    public string RailButtonText => RailStuck ? Labels.RailTryAgain : RailResumes ? Labels.RailResume : Labels.RailStart;

    /// <summary>The heading of the empty terminal.</summary>
    public string RailTitle
    {
        get
        {
            if (Refused is not null)
            {
                return RefusedText;
            }

            if (StartFailure is { } failed)
            {
                return BoardText.Clean(failed.Detail);
            }

            if (SeatUnread)
            {
                return Labels.RailUnknownTitle;
            }

            if (SeatFree)
            {
                return RailResumes || ConversationLost ? Labels.RailEndedTitle : Labels.RailNoAgentTitle;
            }

            return Seat is null ? Labels.RailLooking : Labels.RailAgentElsewhere;
        }
    }

    /// <summary>What the button does, under the heading; how to put a refusal right.</summary>
    public string RailBody
    {
        get
        {
            if (Refused is not null)
            {
                return BoardText.Clean(Refused.Fix);
            }

            if (StartFailure is { } failed)
            {
                return BoardText.Clean(failed.Fix);
            }

            if (!SeatFree)
            {
                return string.Empty;
            }

            if (SeatUnread)
            {
                return Labels.RailUnknownBody;
            }

            return ConversationLost ? Labels.RailLostBody : RailResumes ? Labels.RailResumeBody : Labels.RailStartBody;
        }
    }

#pragma warning disable CA1822, MA0041 // fixed words are a property because the view binds them
    /// <summary>Above the list of repositories.</summary>
    public string RailRepoTitle => Labels.RailRepoTitle;
#pragma warning restore CA1822, MA0041

    private static bool IsFree(string? state) =>
        string.IsNullOrEmpty(state) || string.Equals(state, "none", StringComparison.Ordinal) || string.Equals(state, "ended", StringComparison.Ordinal);

    // the target of the rail's terminal is the session asked for, which the card may not list yet
    private static TerminalTarget BuildRailTarget(BoardCardViewModel card, string session, bool canStream) =>
        BuildPeekTarget(card, canStream) with { Key = session, SocketKind = "tmux" };

    // a wake that named its session: the rail attaches at once, without waiting for the board's next read
    private void AttachWoken(BoardCardViewModel card, string? session, bool tabAtPress)
    {
        if (string.IsNullOrWhiteSpace(session))
        {
            return;
        }

        _woken[card.Id] = (session, card.PrimarySessionId);
        _ = _neverRan.Remove(card.Id);
        Await(card.Id, session);
        if (!ReferenceEquals(SelectedCard, card))
        {
            return;
        }

        _detailChatKey = null;
        // why: a tab the person changed while the call ran stays
        if (_showDetailProperties == tabAtPress)
        {
            _showDetailProperties = false;
        }

        SyncDetailChat(card);
        if (!_showDetailProperties)
        {
            RailTakesKeys?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ShowTerminalForPress()
    {
        ShowDetailChatTab();
        RailPressed?.Invoke(this, EventArgs.Empty);
    }

    // an agent that runs on the seat and that the card does not list yet: the rail shows it, and takes no keys on its own
    private void AttachSeated()
    {
        AwaitListedStart();
        // why: after a resume the card lists the old session first, so the seat's word wins
        if (SelectedCard is { } card
            && Seat?.Agent is { Session.Length: > 0 } seat && !IsFree(seat.State)
            && (!string.Equals(SessionOf(card), seat.Session, StringComparison.Ordinal) || string.Equals(_endedBySeat, $"{card.Id}|{seat.Session}", StringComparison.Ordinal)))
        {
            _woken[card.Id] = (seat.Session, card.PrimarySessionId);
            _ = _neverRan.Remove(card.Id);
            if (string.Equals(seat.State, "starting", StringComparison.Ordinal))
            {
                Await(card.Id, seat.Session);
            }

            (_endedBySeat, _detailChatKey) = (null, null);
            SyncDetailChat(card);
            if (PressedLately)
            {
                RailTakesKeys?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>Starts or resumes the selected card's agent: one call, and one press at a time.</summary>
    internal Task PressRail(CancellationToken cancellationToken)
    {
        if (RailStuck)
        {
            TryRailAgain();
            return Task.CompletedTask;
        }

        return SelectedCard is { } card && ((ShowRailEmpty && ShowRailButton) || ShowRailBar) ? card.Start(cancellationToken, RailResumes) : Task.CompletedTask;
    }

    // what the rail learnt goes to the card, so the board says it too; a card nobody opened says what the board's read says
    private void TellCard()
    {
        if (SelectedCard is not { } card)
        {
            return;
        }

        card.RailSession = _railSessions.GetValueOrDefault(card.Id);
        var seated = card.SeatSession;
        card.SeatSession = Seat?.Agent is { Session.Length: > 0 } seat && !IsFree(seat.State) ? seat.Session : null;
        card.ConversationLost = ConversationLost;
        var known = KnownEnded(card);
        if (known == true)
        {
            card.StartResult = string.Empty;   // "Agent started." was about the one that ended
        }

        var endedChanged = known is { } ended && card.AgentEnded != ended;
        if (endedChanged)
        {
            card.AgentEnded = known == true;
        }

        if (endedChanged || !string.Equals(seated, card.SeatSession, StringComparison.Ordinal))
        {
            ListAgentsAgain();
        }
    }

    // null while neither the seat nor the rail's own terminal can say
    private bool? KnownEnded(BoardCardViewModel card)
    {
        if (Awaits)
        {
            return false;
        }

        var own = _detailChatKey?.StartsWith(card.Id + "|", StringComparison.Ordinal) == true;
        // why: the terminal's own end is newer than a held seat that still says idle; a seat that names another session moves the rail first
        if (own && RailScreenEnded)
        {
            return true;
        }

        if ((SeatState is not null && !IsFree(SeatState)) || (own && DetailTerminal.State == TerminalState.Attached))
        {
            return false;
        }

        return string.Equals(SeatState, "ended", StringComparison.Ordinal) ? true : null;
    }

    private void RailChanged()
    {
        TellCard();
        SyncAgents();
        Changed(nameof(ShowRailAgent), nameof(RailAgent), nameof(RailAgentNote), nameof(ShowRailAgentNote), nameof(HasRailScreen), nameof(ShowRailEmpty), nameof(ShowRailButton), nameof(ShowRailResume), nameof(ShowRailBody), nameof(ShowRailBar), nameof(RailResumes), nameof(RailButtonText), nameof(RailTitle), nameof(RailBody), nameof(RailBarText), nameof(ShowRailRepo), nameof(RailRepo));
    }
}
