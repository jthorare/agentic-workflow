using Aw.Sindri.Contracts.Boards;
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

    // why: longer than a launch can take (5 min in the queue, 60 s to be taken up, 120 s for its worktree, 30 s for its session and 20 s to stop one that was cut), so a slow start is not called stuck before its result is in
    internal static readonly TimeSpan DefaultRailPatience = TimeSpan.FromSeconds(540);

    /// <summary>How long a started session may take to appear before the rail says so.</summary>
    internal TimeSpan RailPatience { get; set; } = DefaultRailPatience;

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

    private string? SessionOf(BoardCardViewModel card)
    {
        if (Stays(card) is { } shown)
        {
            return shown;   // and nothing is remembered: once that agent ends, the card's list counts again
        }

        var listed = card.HasLiveChatSession && !string.Equals(card.PrimarySessionId, _neverRan.GetValueOrDefault(card.Id), StringComparison.Ordinal) ? card.PrimarySessionId : null;
        if (!_woken.TryGetValue(card.Id, out var woken))
        {
            return listed;
        }

        if (string.Equals(card.PrimarySessionId, woken.Before, StringComparison.Ordinal))
        {
            return woken.Session;
        }

        _ = _woken.Remove(card.Id);
        return listed;
    }

    // the session the rail's terminal is open on, for this card
    private string? ShownSession(BoardCardViewModel card) =>
        _detailChatKey?.StartsWith(card.Id + "|", StringComparison.Ordinal) == true ? _detailChatKey[(card.Id.Length + 1)..] : null;

    // why: a board first lists a launch under Sindri's name and later under the agent's own, while the seat keeps the first: the rail
    // stays on what it shows, and only a seat that names another session moves it
    private string? Stays(BoardCardViewModel card) =>
        ShownSession(card) is { } shown && (DetailTerminal.State == TerminalState.Attached || SeatRuns(shown)) ? shown : null;

    private bool SeatRuns(string session) => Seat?.Agent is { } seat && !IsFree(seat.State) && string.Equals(seat.Session, session, StringComparison.Ordinal);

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
        if (Waited is not { } awaited || SelectedCard is not { } card || Seat?.Agent is not { } seat || !IsFree(seat.State) || !NeverComes(awaited, seat))
        {
            return;
        }

        _neverRan[card.Id] = awaited.Session;
        _ = _awaited.Remove(card.Id);
        _ = _woken.Remove(card.Id);
        _ = _railSessions.Remove(card.Id);
        _ = _taken.Remove(card.Id);
        card.StartResult = string.Empty;
        DetachDetail();
        DetailChatChanged();
    }

    // why: a failure that names the awaited launch is proof at once. Else Sindri reads `starting` with the new session from the press
    // until the agent runs, and `ended` only after a failure; the app still waits for the first new dial before it believes `ended`
    private bool NeverComes(Awaited awaited, CardAgentSeatView seat) =>
        string.Equals(seat.LastFailure?.Session, awaited.Session, StringComparison.Ordinal)
        || (_replyDetailRead > awaited.ReadsBefore
            && (!string.Equals(seat.State, "ended", StringComparison.Ordinal) || awaited.Stuck || _replyDetailRead > awaited.ReadsAtRetry));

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
        FollowTerminal();

        if (!KeepsWaiting() && DetailTerminal.State == TerminalState.Gone)
        {
            EndRailTerminal();   // a session that is gone has ended: its screen stays, with Resume
            return;
        }

        Changed(nameof(DetailChatStatusText), nameof(HasDetailChatStatus), nameof(ShowReply), nameof(HasReplyHistory), nameof(ShowReleaseRow));
        RailChanged();
    }
}
