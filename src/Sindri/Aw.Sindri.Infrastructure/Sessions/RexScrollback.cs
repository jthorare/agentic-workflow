using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// The rows of one open Rex pane and the part of them the view shows. Rex has no scroll position for Sindri to set, so the captured rows are kept here and a scroll cuts another
/// part out of them, without asking Rex. The offset follows the rule of a tmux pane (<see cref="IOpenTerminalPane.Scroll"/>): 0 is the live screen, it is clamped to the history,
/// and it moves with new output so a scrolled view stays on its lines. The frame pump and the typing calls use it at the same time.
/// </summary>
/// <param name="cols">The view's columns.</param>
/// <param name="rows">The view's rows.</param>
internal sealed class RexScrollback(int cols, int rows)
{
    /// <summary>The rows a view can scroll back; older ones are not kept.</summary>
    internal const int MaxHistory = 10_000;

    private const int TallestView = 200;
    private readonly Lock _gate = new();
    private RexScreen? _screen;
    private string[] _lines = [];
    private int _total;   // the rows of the capture, also those not kept
    private int _cols = cols;
    private int _rows = Math.Clamp(rows, 1, TallestView);   // the first size comes from the client unchecked
    private int _back;
    private long _seq;
    private bool _changed;

    private int Height => Math.Min(_rows, _lines.Length);

    private int History => _screen is { Alternate: false } ? Math.Min(_lines.Length - Height, MaxHistory) : 0;

    /// <summary>True while the view shows older rows.</summary>
    internal bool IsScrolled
    {
        get
        {
            lock (_gate)
            {
                return _back > 0;
            }
        }
    }

    /// <summary>What the program in the block does with a wheel: whether it has the alternate screen, whether it asked for the mouse, and the rows of it above the view.</summary>
    internal (bool Alternate, bool Mouse, int Above) Program
    {
        get
        {
            lock (_gate)
            {
                return (_screen is { Alternate: true }, _screen is { Mouse: true }, _lines.Length - Height);
            }
        }
    }

    /// <summary>Takes a new capture.</summary>
    /// <param name="screen">The capture.</param>
    internal void Take(RexScreen screen)
    {
        lock (_gate)
        {
            if (screen == _screen)
            {
                return;
            }

            var text = screen.Text.AsSpan().TrimEnd("\r\n");
            var total = text.Count('\n') + 1;
            if (_back > 0 && _screen is { } before && before.From == screen.From)
            {
                _back += total - _total;
            }

            (_screen, _total, _lines, _changed) = (screen, total, Newest(text, MaxHistory + TallestView), true);
            _back = Math.Clamp(_back, 0, History);
        }
    }

    /// <summary>Sets the view's size.</summary>
    /// <param name="size">The size.</param>
    internal void Resize(HostSize size)
    {
        lock (_gate)
        {
            _changed |= (size.Cols, size.Rows) != (_cols, _rows);
            (_cols, _rows) = (size.Cols, size.Rows);
            _back = Math.Clamp(_back, 0, History);
        }
    }

    /// <summary>Shows the rows <paramref name="back"/> above the live screen, clamped to the history.</summary>
    /// <param name="back">The offset; 0 is live.</param>
    internal void ScrollTo(int back)
    {
        lock (_gate)
        {
            Move(back);
        }
    }

    /// <summary>Moves the view by <paramref name="delta"/> rows.</summary>
    /// <param name="delta">Positive goes back, negative towards live.</param>
    /// <returns>False when there is no history to move through.</returns>
    internal bool ScrollBy(int delta)
    {
        lock (_gate)
        {
            if (History == 0)
            {
                return false;
            }

            Move(_back + delta);
            return true;
        }
    }

    /// <summary>Makes the next <see cref="Next"/> give a frame also when nothing changed: a new reader gets the current screen.</summary>
    internal void StartOver()
    {
        lock (_gate)
        {
            _changed = true;
        }
    }

    /// <summary>The frame to send, or null when the last one still stands.</summary>
    internal TerminalFrame? Next()
    {
        lock (_gate)
        {
            if (!_changed || _screen is null)
            {
                return null;
            }

            _changed = false;
            var shown = _lines[(_lines.Length - Height - _back)..(_lines.Length - _back)];
            return new TerminalFrame(++_seq, shown, CursorX: 0, CursorY: shown.Length - 1, _cols, shown.Length, _screen.Alternate, InMode: false, Dead: false) { Back = _back, Hist = History };
        }
    }

    private void Move(int back)
    {
        var to = Math.Clamp(back, 0, History);
        _changed |= to != _back;
        _back = to;
    }

    private static string[] Newest(ReadOnlySpan<char> text, int most)
    {
        var start = text.Length;
        for (var kept = 0; kept < most && start >= 0; kept++)
        {
            start = text[..start].LastIndexOf('\n');
        }

        return text[(start + 1)..].ToString().Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
    }
}
