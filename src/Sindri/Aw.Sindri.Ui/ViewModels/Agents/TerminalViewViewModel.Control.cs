#pragma warning disable MA0182 // see TerminalViewViewModel.cs
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The terminal view (continued): Stop and Interrupt in the pane header, for a session Sindri started only (#3023, #3334).</summary>
internal sealed partial class TerminalViewViewModel
{
    private DateTimeOffset? _armedUntil;
    private bool _asksCommands;       // the first press waits to hear what a stop would end
    private string _endsToo = string.Empty;   // the line that names it, while Stop asks

    /// <summary>Raised on the first Stop press: the view calls <see cref="Tick"/> after the window so the label goes back.</summary>
    internal event EventHandler? StopArmed;

    /// <summary>How long the first Stop press waits for the second (#3023).</summary>
    internal static TimeSpan StopWindow { get; } = TimeSpan.FromSeconds(2);

    /// <summary>How long it waits when there is a line to read first (issue 7150).</summary>
    internal static TimeSpan StopReadWindow { get; } = TimeSpan.FromSeconds(8);

    /// <summary>How long the press just made waits for the second.</summary>
    internal TimeSpan StopWaits { get; private set; } = StopWindow;

    /// <summary>True from the second press until Sindri says what became of the agent.</summary>
    public bool IsStopping { get; private set; }

    /// <summary>False while a stop runs: the button takes no press.</summary>
    public bool TakesStop => !IsStopping;

    /// <summary>True when the header shows Stop: Sindri started the session and the state rule of <see cref="ShowStop"/> holds.</summary>
    public bool CanStop => ShowStop && Target is { StartedBySindri: true };

    /// <summary>True when the header shows Interrupt: Sindri started the session and the pane is live.</summary>
    public bool CanInterrupt => Target is { StartedBySindri: true } && State is TerminalState.Attached or TerminalState.Starting;

    /// <summary>True after the first Stop press, for <see cref="StopWaits"/>.</summary>
    public bool IsStopArmed => _armedUntil is { } until && Clock.GetUtcNow() < until;

    /// <summary>"Stop…", "Stop? Press again" after the first press, "Stopping…" after the second.</summary>
    public string StopLabel => IsStopping ? Labels.TerminalStopping : IsStopArmed ? Labels.TerminalStopAgain : Labels.TerminalStop;

    /// <summary>The Stop button's automation id: TerminalStop, or TerminalStopConfirm while it asks.</summary>
    public string StopAutomationId => IsStopArmed ? "TerminalStopConfirm" : "TerminalStop";

    /// <summary>The Interrupt button's label.</summary>
    public static string InterruptLabel => Labels.TerminalInterrupt;

    /// <summary>The line under the header: what a stop would end too, what became of a stop, or why an interrupt was refused; empty otherwise.</summary>
    public string ControlLine { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Says what became of a paste in the line under the header: a paste that was too big has words; one that goes out clears them.</summary>
    /// <param name="fate">What became of it.</param>
    internal void NoteFate(TerminalKeyFate fate)
    {
        if (fate == TerminalKeyFate.TooBig)
        {
            ControlLine = Labels.TerminalPasteTooBig;
        }
        else if (fate is TerminalKeyFate.Sent or TerminalKeyFate.Queued && string.Equals(ControlLine, Labels.TerminalPasteTooBig, StringComparison.Ordinal))
        {
            ControlLine = string.Empty;
        }
    }

    /// <summary>The first press names what a stop would end too and arms Stop; the second, in time, stops the session.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>True when the session runs no more.</returns>
    public async Task<bool> PressStop(CancellationToken cancellationToken)
    {
        if (!CanStop || IsStopping || _asksCommands || Target is not { } target)
        {
            return false;
        }

        if (IsStopArmed)
        {
            return await EndIt(target, cancellationToken).ConfigureAwait(true);
        }

        await Arm(target, cancellationToken).ConfigureAwait(true);
        return false;
    }

    private async Task Arm(TerminalTarget target, CancellationToken cancellationToken)
    {
        var version = TargetVersion;
        _asksCommands = true;
        try
        {
            var running = _control is null ? null : await _control.Commands(target.Key, cancellationToken).ConfigureAwait(true);
            if (version != TargetVersion)
            {
                return;
            }

            _endsToo = running is null ? Labels.TerminalStopUnchecked : running.Commands.Count > 0 ? Labels.TerminalStopEnds(running) : string.Empty;
        }
        finally
        {
            _asksCommands = false;
        }

        ControlLine = _endsToo;
        StopWaits = _endsToo.Length > 0 ? StopReadWindow : StopWindow;
        _armedUntil = Clock.GetUtcNow() + StopWaits;
        Refresh();
        Raise(StopArmed);
    }

    private async Task<bool> EndIt(TerminalTarget target, CancellationToken cancellationToken)
    {
        var version = TargetVersion;
        (_armedUntil, ControlLine, IsStopping) = (null, string.Empty, true);
        Refresh();
        var answer = SessionStopAnswer.Failed(string.Empty);
        try
        {
            answer = _control is null ? answer : await _control.Stop(target.Key, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            // why: another session may stand here by now, with a stop of its own
            if (version == TargetVersion)
            {
                (IsStopping, ControlLine) = (false, Labels.TerminalStopAnswer(answer));
                Refresh();
            }
        }

        return answer.Stopped;
    }

    // the question ran out: what it would have ended is no news any more
    private void ForgetStopAsk()
    {
        if (_armedUntil is { } until && until <= Clock.GetUtcNow())
        {
            (_armedUntil, ControlLine) = (null, string.Equals(ControlLine, _endsToo, StringComparison.Ordinal) ? string.Empty : ControlLine);
        }
    }

    /// <summary>Sends Ctrl-C to the pane.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>True when Serve took it.</returns>
    public async Task<bool> PressInterrupt(CancellationToken cancellationToken)
    {
        if (!CanInterrupt || Target is not { } target)
        {
            return false;
        }

        var sent = _control is not null && await _control.Interrupt(target.Key, cancellationToken).ConfigureAwait(false);
        ControlLine = sent ? string.Empty : Labels.TerminalInterruptFailed;
        Refresh();
        return sent;
    }
}
