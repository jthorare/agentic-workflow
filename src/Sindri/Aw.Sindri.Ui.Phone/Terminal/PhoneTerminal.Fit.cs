using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Terminal;

// The size of the computer's window. It is this phone's as long as "Fit to phone" is on, which it is until a person turns it off.
internal sealed partial class PhoneTerminal
{
    // why: no size of the phone goes here. tmux ignores a hello's size, and a Rex block is cut off at it, with no "Fit to phone" to get the rest back
    private const int Widest = 200;
    private const int Tallest = 200;

    private (int Cols, int Rows) _fitted;
    private bool _pans;   // the person turned "Fit to phone" off: the window keeps the computer's size, and is panned

    private bool Fits => _resizable && !_pans;

    private TerminalOpen Dial() => new(_address(), _target.Provider, _target.Id, Widest, Tallest);

    private void FitTapped()
    {
        _pans = _fit.IsChecked != true;
        if (!_pans)
        {
            Fit();   // the text goes to its own size before the cells are counted
            Resize();
            return;
        }

        // why: no message takes a size back. The computer lets go of the window's size when the socket closes, so a new one is opened
        _hangUp();
        Streaming = Stream();
    }

    // Asks the computer for as many columns and rows as the view shows: when a link goes live, when the phone folds, and at a tap.
    private void Resize()
    {
        var cell = _pane.CellSize;
        if (_fit.IsChecked != true || _typing.Link is null || cell.Width <= 0 || _scroll.Viewport.Width <= 0)
        {
            return;
        }

        var size = (
            Cols: Math.Clamp((int)(_scroll.Viewport.Width / cell.Width), 20, 400),
            Rows: Math.Clamp((int)((_scroll.Viewport.Height - UnderLastRow) / cell.Height), 5, 200));

        // why: the keyboard coming up only takes rows away, and a program on the computer redraws on every size. Rows that come back are asked for
        if (size.Cols != _fitted.Cols || size.Rows > _fitted.Rows)
        {
            _fitted = size;
            _typing.Send(TerminalSocketMessages.Size(size.Cols, size.Rows));
        }
    }
}
