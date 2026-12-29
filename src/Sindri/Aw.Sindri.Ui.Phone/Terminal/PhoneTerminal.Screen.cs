using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Layout;

namespace Aw.Sindri.Ui.Phone.Terminal;

// What shows of the picture: how big its text is and which part of it is in view.
internal sealed partial class PhoneTerminal
{
    // why: the size "Fit to phone" asks for, so that it gets the most columns and rows the phone can read
    private const double SmallestText = 11;
    private const double LargestText = 17;

    // why: a picture that is no longer live stays under the words that say why, so it gets room above its first line to be scrolled out from under
    // them. The lines in view stay where they are, unless the person looks at the top
    private void Room()
    {
        var room = _pane.Dimmed && _grid is not null && _said.IsVisible ? _said.Bounds.Height : 0;
        var more = room - _pane.Margin.Top;
        if (Math.Abs(more) < 0.5)
        {
            return;
        }

        _pane.Margin = new(0, room, 0, UnderLastRow);
        if (_scroll.Offset.Y > 0)
        {
            var at = _scroll.Offset.Y + more;
            Dispatcher.UIThread.Post(() => _scroll.Offset = _scroll.Offset.WithY(Math.Max(0, at)), DispatcherPriority.Background);
        }
    }

    // why: an agent prints for a dark screen, so what is round the picture stays dark in both looks, as the desktop's pane does
    private static void DarkGround(Panel screen) => _ = screen.Bind(Panel.BackgroundProperty, screen.GetResourceObservable("Brush.Terminal.Canvas"));

    // why: what is said, and "Try again", over the terminal's first lines
    private void LaySaid()
    {
        // why: a finger on the words goes through to the terminal under them; only "Try again" takes it
        _status.IsHitTestVisible = false;
        var ground = new Border { IsHitTestVisible = false };
        _ = ground.Bind(Border.BackgroundProperty, ground.GetResourceObservable("Brush.Canvas"));
        _said.Children.Add(ground);
        _said.Children.Add(new BesideOrUnder { Margin = new(0, 8, 0, 0), WrappedEnd = 8, Children = { _status, _retry } });
        _said.SizeChanged += (_, _) => Room();
    }

    private void FitWhenItChanges()
    {
        _pane.SizeChanged += (_, _) => Fit();   // the first layout measures a cell, which sizes the pane
        _pane.ResourcesChanged += (_, _) =>   // why: the person can choose another text size while the terminal shows
        {
            Fit();
            Follow();
        };
    }

    // why: the computer let the size go with the old socket. A view-only session, or one that keeps its size, takes none
    private void FitAgain(bool possible)
    {
        if (possible)
        {
            Dispatcher.UIThread.Post(Resize, DispatcherPriority.Background);   // after the layout the buttons that come back ask for
        }
        else if (_fit.IsChecked == true)
        {
            _fit.IsChecked = false;
            Fit();
        }

        Remember(_fit.IsChecked == true);
    }

    private void Remember(bool on) => _remembered.Choices.Set(_remembered.Computer, _target, on);

    private void Fit()
    {
        _pane.Draw(_grid);
        if (_grid is not { } grid || _pane.CellSize.Width <= 0)
        {
            return;
        }

        var cell = _pane.CellSize;
        _pane.TerminalFontSize = TextSize(grid.Width);
        (_pane.Width, _pane.Height) = (grid.Width * _pane.CellSize.Width, grid.Rows * _pane.CellSize.Height);
        Keep(new Vector(_pane.CellSize.Width / cell.Width, _pane.CellSize.Height / cell.Height));
    }

    // The size at which the columns fill the view, not under the size for the phone's text. It changes only what is drawn: nothing here is told to
    // the computer. "Fit to phone" wins over the text size: the person asked for the most columns and rows.
    private double TextSize(int columns)
    {
        if (_fit.IsChecked == true)
        {
            return SmallestText;
        }

        var least = _pane.TryFindResource("Phone.Size.Terminal", out var size) && size is double chosen ? Math.Min(chosen, LargestText) : SmallestText;
        var room = _scroll.Viewport.Width;
        if (room <= 0 || columns <= 0)
        {
            return least;
        }

        var cellPerPoint = _pane.CellSize.Width / _pane.TerminalFontSize;
        return Math.Clamp(Math.Floor(room / columns / cellPerPoint * 4) / 4, least, LargestText);
    }

    // why: cells of another size would leave other lines and columns where the person was reading
    private void Keep(Vector grown)
    {
        if (Math.Abs(grown.X - 1) <= 0.001 && Math.Abs(grown.Y - 1) <= 0.001)
        {
            return;
        }

        var (left, top) = (_scroll.Offset.X * grown.X, _scroll.Offset.Y * grown.Y);

        // why: while the cursor's line is followed, following sets the line itself
        Dispatcher.UIThread.Post(() => _scroll.Offset = new(left, _follow ? _scroll.Offset.Y : top), DispatcherPriority.Background);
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

        var bottom = _pane.Margin.Top + ((grid.History + grid.CursorY + 1) * _pane.CellSize.Height);
        return Math.Max(0, Math.Max(Math.Min(_scroll.Offset.Y, bottom - _pane.CellSize.Height), bottom + UnderLastRow - _scroll.Viewport.Height));   // Math.Clamp throws while the view has no height yet
    }
}
