using Avalonia.Controls;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Terminal;

// What shows of the picture: how big its text is and which part of it is in view.
internal sealed partial class PhoneTerminal
{
    // why: the size "Fit to phone" asks for, so that it gets the most columns and rows the phone can read
    private const double SmallestText = 11;
    private const double LargestText = 17;

    private void Fit()
    {
        _pane.Draw(_grid);
        if (_grid is not { } grid || _pane.CellSize.Width <= 0)
        {
            return;
        }

        var height = _pane.CellSize.Height;
        _pane.TerminalFontSize = TextSize(grid.Width);
        (_pane.Width, _pane.Height) = (grid.Width * _pane.CellSize.Width, grid.Rows * _pane.CellSize.Height);
        Keep(_pane.CellSize.Height / height);
    }

    // The size at which the columns fill the view. It changes only what is drawn: nothing here is told to the computer.
    private double TextSize(int columns)
    {
        var room = _scroll.Viewport.Width;
        if (_fit.IsChecked == true || room <= 0 || columns <= 0)
        {
            return SmallestText;
        }

        var cellPerPoint = _pane.CellSize.Width / _pane.TerminalFontSize;
        return Math.Clamp(Math.Floor(room / columns / cellPerPoint * 4) / 4, SmallestText, LargestText);
    }

    // why: rows of another height would leave other lines where the person was reading
    private void Keep(double grown)
    {
        if (Math.Abs(grown - 1) > 0.001 && !_follow)
        {
            var at = _scroll.Offset.Y * grown;
            Dispatcher.UIThread.Post(() => _scroll.Offset = _scroll.Offset.WithY(at), DispatcherPriority.Background);
        }
    }

    private void Scrolled(ScrollChangedEventArgs e)
    {
        if (e.ViewportDelta != default)
        {
            Fit();
            Resize();
            Follow();
        }
        else if (e.OffsetDelta.Y != 0 && e.ExtentDelta == default)
        {
            _follow = CursorOffset() == _scroll.Offset.Y;
        }
    }

    // why: posted, never done here: this is called while a layout pass reports a scroll, and laying out again from there never returns
    private void Follow()
    {
        if (_followPosted)
        {
            return;
        }

        _followPosted = true;
        Dispatcher.UIThread.Post(
            () =>
            {
                _followPosted = false;
                if (_follow && !_history.Away)
                {
                    _scroll.Offset = _scroll.Offset.WithY(CursorOffset());
                }
            },
            DispatcherPriority.Background);   // after the layout the new size or picture asked for
    }

    // The offset nearest to the present one that shows the whole cursor line.
    private double CursorOffset()
    {
        if (_grid is not { } grid)
        {
            return _scroll.Offset.Y;
        }

        var bottom = (grid.History + grid.CursorY + 1) * _pane.CellSize.Height;
        return Math.Max(0, Math.Max(Math.Min(_scroll.Offset.Y, bottom - _pane.CellSize.Height), bottom + UnderLastRow - _scroll.Viewport.Height));   // Math.Clamp throws while the view has no height yet
    }
}
