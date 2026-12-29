using Avalonia;
using Avalonia.Input;
using Avalonia.Threading;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Views.Terminal;

/// <summary>
/// The live pane (continued): the wheel and the trackpad. The first tick goes out at once; the ticks of the next 16 ms are summed into one more
/// <see cref="WheelScrolled"/>, and so on until a window passes with none, so a flick sends at most one scroll per screen refresh and one at its start (#5742).
/// </summary>
internal sealed partial class EmbeddedTerminalPane
{
    private const double LinesPerWheelNotch = 3.0;

    // why: at the default priority (Background) a burst of input would hold the timer back until the finger stops
    private readonly DispatcherTimer _wheelWindow = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
    private double _wheelRemainder;
    private int _wheelLines;
    private (int Col, int Row) _wheelCell;
    private long _wheelTarget;   // the session the waiting lines were meant for

    private void OnPaneWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (WheelScrolled is null || _followed is { HasCard: true })
        {
            return;
        }

        var deltaY = e.Delta.Y;
        if (deltaY == 0)
        {
            return;   // leave pure horizontal swipes to outer scrollers (board / wall columns)
        }

        e.Handled = true;
        var lines = AccumulateWheelLines(deltaY);
        if (lines == 0)
        {
            return;
        }

        var shown = _followed?.TargetVersion ?? 0;
        _wheelLines = shown == _wheelTarget ? _wheelLines + lines : lines;
        _wheelTarget = shown;
        _wheelCell = CellAt(e.GetPosition(Pane));
        if (!_wheelWindow.IsEnabled)
        {
            FlushWheel();
        }
    }

    // Sends the summed lines and opens the next window; a window in which nothing came (or the ticks cancelled out) ends the run.
    private void FlushWheel()
    {
        var lines = _wheelLines;
        _wheelLines = 0;
        if (lines == 0 || _followed is { HasCard: true } || (_followed?.TargetVersion ?? 0) != _wheelTarget)
        {
            _wheelWindow.Stop();
            return;
        }

        _wheelWindow.Start();
        WheelScrolled?.Invoke(this, new TerminalWheelEventArgs(lines, _wheelCell.Col, _wheelCell.Row));
    }

    // Another session, or the pane left the window: the lines that wait were meant for the screen before.
    private void ForgetWheel()
    {
        _wheelWindow.Stop();
        (_wheelRemainder, _wheelLines) = (0, 0);
    }

    private int AccumulateWheelLines(double deltaY)
    {
        if ((_wheelRemainder > 0 && deltaY < 0) || (_wheelRemainder < 0 && deltaY > 0))
        {
            _wheelRemainder = 0;   // direction reversed: drop leftover sub-line fraction immediately
        }

        _wheelRemainder += deltaY * LinesPerWheelNotch;
        var lines = (int)Math.Truncate(_wheelRemainder);
        _wheelRemainder -= lines;
        return lines;
    }

    private (int Col, int Row) CellAt(Point position)
    {
        var cell = Pane.CellSize;
        if (cell.Width <= 0 || cell.Height <= 0)
        {
            return (0, 0);
        }

        var col = Math.Max(1, (int)(position.X / cell.Width) + 1);
        var row = Math.Max(1, (int)(position.Y / cell.Height) + 1);
        return (col, row);
    }
}
