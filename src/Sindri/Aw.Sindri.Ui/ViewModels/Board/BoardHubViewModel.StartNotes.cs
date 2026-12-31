using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What a press of Start says afterwards (<see cref="BoardHubViewModel"/>, continued): "started" only once an agent runs, and no note hides the failure of its own press.</summary>
internal sealed partial class BoardHubViewModel
{
    private sealed record SeatMark(long Generation, string State, string? Session, CardSeatRefusalView? Failed);

    // the note of a press: the seat it was written over, and the older failure it may hide
    private sealed record PressNote(SeatMark? At, CardSeatRefusalView? Hides);

    // a start that Sindri took and whose agent nothing has shown yet: the line to say then, and the failure that was there before
    private sealed record Taken(string Line, CardSeatRefusalView? Before);

    private readonly Dictionary<string, PressNote> _pressNotes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Taken> _taken = new(StringComparer.Ordinal);

    private static SeatMark MarkOf(CardAgentSeatView seat) => new(seat.Generation, seat.State, seat.Session, seat.LastFailure);

    private void NotePressNote(BoardCardViewModel card, RailPress press, bool overNext = false) => _pressNotes[card.Id] = new PressNote(overNext ? null : press.Seen, press.Seen?.Failed);

    // why: compared by the launch the failure names, never by a clock: a failure that was not there at the press is this press's or a later one
    private bool NoteHides(BoardCardViewModel card, CardSeatRefusalView failure) =>
        card.HasNote && (!_pressNotes.TryGetValue(card.Id, out var note) || failure == note.Hides);

    private void SayTaken(BoardCardViewModel card, RailPress press, string outcome, string line)
    {
        if (string.Equals(outcome, "started", StringComparison.Ordinal) || string.Equals(outcome, "resumed", StringComparison.Ordinal))
        {
            _taken[card.Id] = new Taken(line, press.Seen?.Failed);
            card.StartResult = Labels.BoardStartingAgent;
        }
        else
        {
            card.StartResult = line;
        }
    }

    // why: a text sent with a start is listed under the terminal while it waits and leaves that list when the agent takes it; said here too, it would stay
    private static string StartLineFor(CardWakeBody body, CardWakeResult woke)
    {
        var listed = body.Text.Length > 0;
        var outcome = listed && string.Equals(woke.Outcome, "queued", StringComparison.Ordinal) ? string.Empty : Labels.CardStartOutcome(woke.Outcome);
        var note = BoardText.Clean(woke.Note);
        if (listed)
        {
            note = note.Replace(Labels.CardWaitingSentence, string.Empty, StringComparison.Ordinal).Trim();
        }

        return string.Join(' ', new[] { outcome, note, BoardText.Clean(woke.Warning) }.Where(static t => t.Length > 0));
    }

    private void SayAgentRuns(BoardCardViewModel card)
    {
        if (_taken.Remove(card.Id, out var taken))
        {
            var shown = (DetailTerminal.State == TerminalState.Attached || Awaits) && string.Equals(taken.Line, Labels.CardStartOutcome("started"), StringComparison.Ordinal);
            card.StartResult = shown ? string.Empty : taken.Line;
        }
    }

    // the terminal shows the agent, or the rail says that it starts: the card's line about that goes
    private void FollowTerminal()
    {
        if (SelectedCard is not { } card)
        {
            return;
        }

        var attached = DetailTerminal.State == TerminalState.Attached;
        if (attached)
        {
            SayAgentRuns(card);
        }

        if ((attached || Awaits)
            && (string.Equals(card.StartResult, Labels.CardStartOutcome("started"), StringComparison.Ordinal) || string.Equals(card.StartResult, Labels.BoardStartingAgent, StringComparison.Ordinal)))
        {
            card.StartResult = string.Empty;
        }
    }

    // each read of the seat: the note goes when the seat changes, and a taken start ends as running or as failed
    private void FollowStart()
    {
        if (SelectedCard is not { } card || Seat?.Agent is not { } seat)
        {
            return;
        }

        FollowNote(card, MarkOf(seat));
        if (!_taken.TryGetValue(card.Id, out var taken))
        {
            return;
        }

        if (!IsFree(seat.State))
        {
            if (!string.Equals(seat.State, "starting", StringComparison.Ordinal))
            {
                SayAgentRuns(card);
            }
        }
        else if (seat.LastFailure is { } failure && failure != taken.Before)
        {
            _ = _taken.Remove(card.Id);
            card.StartResult = string.Empty;
        }
    }

    private void FollowNote(BoardCardViewModel card, SeatMark now)
    {
        if (!_pressNotes.TryGetValue(card.Id, out var note))
        {
            return;
        }

        if (note.At is null)
        {
            _pressNotes[card.Id] = note with { At = now };
        }
        else if (note.At != now)
        {
            _ = _pressNotes.Remove(card.Id);
            card.DropStartNote();
        }
    }

    private void ForgetStart(BoardCardViewModel card)
    {
        _ = _pressNotes.Remove(card.Id);
        _ = _taken.Remove(card.Id);
        card.DropStartNote();
    }

    // why: what the opened card refuses, its column refuses too (issue 6887)
    private void TellRefusal(BoardCardViewModel card)
    {
        if (card.AgentEnded && string.Equals(Seat?.Agent?.State, "ended", StringComparison.Ordinal))
        {
            card.ResumeRefusal = Refused;
        }
    }
}
