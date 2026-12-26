using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>A session that a start named and that may not be there yet (<see cref="BoardHubViewModel"/>, continued; issue 6774): the rail dials it again instead of calling it ended.</summary>
internal sealed partial class BoardHubViewModel
{
    private sealed record Awaited(string Session, DateTimeOffset Since, long ReadsBefore, long? ReadsAtRetry = null, bool Stuck = false);

    // by card: several can start at once, each from its own column card
    private readonly Dictionary<string, Awaited> _awaited = new(StringComparer.Ordinal);

    // by card: when its Start or Resume was last pressed
    private readonly Dictionary<string, DateTimeOffset> _pressedAt = new(StringComparer.Ordinal);

    // a session that a start named and that never ran, by card: the card may still list it
    private readonly Dictionary<string, string> _neverRan = new(StringComparer.Ordinal);

    // how many reads of a card's replies were asked for, and which one the held answer is from
    private long _replyReads;
    private long _replyDetailRead;

    /// <summary>How long a started session may take to appear before the rail says so.</summary>
    internal TimeSpan RailPatience { get; set; } = TimeSpan.FromSeconds(60);

    // what the selected card waits for, while its rail shows that session
    private Awaited? Waited =>
        SelectedCard is { } card && _awaited.TryGetValue(card.Id, out var awaited) && string.Equals(_detailChatKey, $"{card.Id}|{awaited.Session}", StringComparison.Ordinal)
            ? awaited
            : null;

    private bool Awaits => Waited is not null;

    private bool PressedLately => SelectedCard is { } card && _pressedAt.TryGetValue(card.Id, out var at) && _clock.GetUtcNow() - at <= RailPatience;

    private void NotePress(string card) => _pressedAt[card] = _clock.GetUtcNow();

    // why: one early or wrong read must not stay: while the open card's rail shows no running agent, the seat is read again
    private Task ReadSeatAgain() =>
        IsStoredCard && DetailTerminal.State != TerminalState.Attached ? LoadReplies(CancellationToken.None) : Task.CompletedTask;

    private bool RailStuck => Waited is { Stuck: true };

    private bool SeatEndedAwaited =>
        Waited is { } awaited && Seat?.Agent is { } seat && string.Equals(seat.State, "ended", StringComparison.Ordinal) && string.Equals(seat.Session, awaited.Session, StringComparison.Ordinal);

    private void Await(string card, string session)
    {
        if (!_awaited.TryGetValue(card, out var awaited) || !string.Equals(awaited.Session, session, StringComparison.Ordinal))
        {
            _awaited[card] = new Awaited(session, _clock.GetUtcNow(), _replyReads);
        }
    }

    // true when the terminal's new state is one of waiting, so it doesn't end
    private bool KeepsWaiting()
    {
        if (Waited is not { } awaited || SelectedCard is not { } card)
        {
            return false;
        }

        if (DetailTerminal.State == TerminalState.Attached)
        {
            _ = _awaited.Remove(card.Id);
            return false;
        }

        if (DetailTerminal.State != TerminalState.Gone || SeatEndedAwaited)
        {
            return false;
        }

        var stuck = _clock.GetUtcNow() - awaited.Since >= RailPatience;
        _awaited[card.Id] = awaited with { Stuck = stuck };
        DetailTerminal.NotThereYet(!stuck);
        if (stuck)
        {
            _ = LoadReplies(CancellationToken.None);   // the seat may say that nobody runs at all
        }

        return true;
    }

    // the rail's key when a read of the seat, not the terminal, ended it: a later read may take that back
    private string? _endedBySeat;

    // the seat's read says the session the rail waits for has ended
    private void StopWaitingIfEnded()
    {
        if (SelectedCard is { } card && SeatEndedAwaited)
        {
            _ = _awaited.Remove(card.Id);
            _endedBySeat = _detailChatKey;
            EndRailTerminal();
        }
    }

    // why: a launch that failed leaves a seat with nobody on it. Only a read asked for after the start was taken says so.
    private void GiveUpIfNobody()
    {
        if (Waited is not { } awaited || SelectedCard is not { } card || Seat?.Agent is not { } seat || !IsFree(seat.State) || _replyDetailRead <= awaited.ReadsBefore)
        {
            return;
        }

        // why: Sindri reads `starting` with the new session from the press until the agent runs, and `ended` only after a failure;
        // the app still waits for the first new dial before it believes `ended`
        if (string.Equals(seat.State, "ended", StringComparison.Ordinal) && !awaited.Stuck && !(_replyDetailRead > awaited.ReadsAtRetry))
        {
            return;
        }

        _neverRan[card.Id] = awaited.Session;
        _ = _awaited.Remove(card.Id);
        _ = _woken.Remove(card.Id);
        _ = _railSessions.Remove(card.Id);
        card.StartResult = string.Empty;
        DetachDetail();
        DetailChatChanged();
    }

    // why: a board may list a session while its launch is still starting, and the rail dials it before there is a terminal: it waits
    // as for a press of its own, and opens the terminal again when it already gave it up as ended
    private void AwaitListedStart()
    {
        if (SelectedCard is not { } card || Seat?.Agent is not { Session: { } session, State: "starting" }
            || DetailTerminal.State == TerminalState.Attached
            || string.Equals(Waited?.Session, session, StringComparison.Ordinal)
            || !string.Equals(SessionOf(card), session, StringComparison.Ordinal))
        {
            return;
        }

        Await(card.Id, session);
        if (RailScreenEnded)
        {
            _detailChatKey = null;
        }

        SyncDetailChat(card);
    }

    // the terminal dials the awaited session again: the reads from here on are late enough to trust
    private void NoteDialledAgain()
    {
        if (Waited is { ReadsAtRetry: null } awaited && SelectedCard is { } card)
        {
            _awaited[card.Id] = awaited with { ReadsAtRetry = _replyReads };
        }
    }

    private void TryRailAgain()
    {
        if (Waited is { } awaited && SelectedCard is { } card)
        {
            _awaited[card.Id] = awaited with { Since = _clock.GetUtcNow(), Stuck = false };
        }

        if (SelectedCard is { } pressed)
        {
            NotePress(pressed.Id);
        }

        DetailTerminal.RetryNow();
        RailChanged();
        RailPressed?.Invoke(this, EventArgs.Empty);
    }

    // whether the rail's terminal had ended at its last change, so the seat is read once per end
    private bool _screenEnded;

    private void OnDetailTerminalChanged()
    {
        var ended = DetailTerminal.State == TerminalState.Ended;
        if (ended && !_screenEnded)
        {
            _ = LoadReplies(CancellationToken.None);   // the seat held may still say that the agent works
        }

        _screenEnded = ended;
        if (DetailTerminal.State == TerminalState.Attached && SelectedCard is { } shown && string.Equals(shown.StartResult, Labels.CardStartOutcome("started"), StringComparison.Ordinal))
        {
            shown.StartResult = string.Empty;   // the terminal shows the agent, also a resumed one
        }

        if (!KeepsWaiting() && DetailTerminal.State == TerminalState.Gone)
        {
            EndRailTerminal();   // a session that is gone has ended: its screen stays, with Resume
            return;
        }

        Changed(nameof(DetailChatStatusText), nameof(HasDetailChatStatus), nameof(ShowReply), nameof(HasReplyHistory));
        RailChanged();
    }
}
