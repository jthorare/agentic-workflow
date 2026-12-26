using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>A session that a start named and that may not be there yet (<see cref="BoardHubViewModel"/>, continued; issue 6774): the rail dials it again instead of calling it ended.</summary>
internal sealed partial class BoardHubViewModel
{
    private (string Session, DateTimeOffset Since)? _awaited;
    private bool _railStuck;

    /// <summary>How long a started session may take to appear before the rail says so.</summary>
    internal TimeSpan RailPatience { get; set; } = TimeSpan.FromSeconds(60);

    private bool Awaits =>
        _awaited is { } awaited && SelectedCard is { } card && string.Equals(_detailChatKey, $"{card.Id}|{awaited.Session}", StringComparison.Ordinal);

    private bool RailStuck => _railStuck && Awaits;

    private bool SeatEndedAwaited =>
        _awaited is { } awaited && Seat?.Agent is { } seat && string.Equals(seat.State, "ended", StringComparison.Ordinal) && string.Equals(seat.Session, awaited.Session, StringComparison.Ordinal);

    private void Await(string session)
    {
        if (!string.Equals(_awaited?.Session, session, StringComparison.Ordinal))
        {
            (_awaited, _railStuck) = ((session, _clock.GetUtcNow()), false);
        }
    }

    // true when the terminal's new state is one of waiting, so it doesn't end
    private bool KeepsWaiting()
    {
        if (!Awaits)
        {
            return false;
        }

        if (DetailTerminal.State == TerminalState.Attached)
        {
            _awaited = null;
            return false;
        }

        if (DetailTerminal.State != TerminalState.Gone || SeatEndedAwaited)
        {
            return false;
        }

        _railStuck = _awaited is { } awaited && _clock.GetUtcNow() - awaited.Since >= RailPatience;
        DetailTerminal.NotThereYet(!_railStuck);
        return true;
    }

    // the seat's read says the session the rail waits for has ended
    private void StopWaitingIfEnded()
    {
        if (Awaits && SeatEndedAwaited)
        {
            _awaited = null;
            EndRailTerminal();
        }
    }

    private void TryRailAgain()
    {
        (_awaited, _railStuck) = (_awaited is { } awaited ? (awaited.Session, _clock.GetUtcNow()) : null, false);
        DetailTerminal.RetryNow();
        RailChanged();
    }
}
