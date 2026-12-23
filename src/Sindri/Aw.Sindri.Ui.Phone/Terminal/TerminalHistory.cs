using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.GestureRecognizers;
using Avalonia.Layout;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>
/// Looking back at older lines. The computer holds them and draws the rows this phone asks for, for this phone only: its own window stays where it is.
/// A finger pans the picture first, and past its top edge each row's worth of movement asks for one row further back.
/// </summary>
internal sealed class TerminalHistory
{
    private readonly ScrollViewer _scroll;
    private readonly Func<double> _rowHeight;
    private readonly Action<string> _send;
    private readonly Action _live;
    private int _shown;   // the rows back the picture on screen was drawn for; 0 is live
    private int _oldest;   // how many rows back there are
    private int _asked;
    private bool _answered = true;   // a picture came since the last ask
    private int _swipe;
    private int _over;   // a swipe that may still glide, but was ended by going live
    private double _rest;

    /// <summary>Initializes a new instance of the <see cref="TerminalHistory"/> class.</summary>
    /// <param name="content">What the scroll view holds; it takes the finger.</param>
    /// <param name="scroll">Pans the picture.</param>
    /// <param name="rowHeight">Gives the height of a row now.</param>
    /// <param name="send">Sends a message to the computer.</param>
    /// <param name="live">Told when the view goes back to live, so that it follows the cursor again.</param>
    internal TerminalHistory(Control content, ScrollViewer scroll, Func<double> rowHeight, Action<string> send, Action live)
    {
        (_scroll, _rowHeight, _send, _live) = (scroll, rowHeight, send, live);

        // why: the scroll view's own recognizer ignores a finger that moves down from the top edge. This one has no edges, and is asked first
        content.GestureRecognizers.Add(new ScrollGestureRecognizer { CanHorizontallyScroll = true, CanVerticallyScroll = true, IsScrollInertiaEnabled = true });
        content.AddHandler(InputElement.ScrollGestureEvent, (_, e) => Swiped(e));
        AutomationProperties.SetName(Latest, "Latest lines");
        Latest.Classes.Add("primary");
        Latest.Click += (_, _) =>
        {
            GoLive();
            _send(TerminalSocketMessages.Scroll(0));
        };
    }

    /// <summary>Gets the button that goes back to live. It shows only over older lines.</summary>
    internal Button Latest { get; } = new()
    {
        Content = "Latest",
        IsVisible = false,
        Focusable = false,   // why: taking the focus would put the keyboard away
        MinHeight = 44,
        MinWidth = 44,
        Margin = new Thickness(16),
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Bottom,
    };

    /// <summary>Gets a value indicating whether the picture on screen shows older lines.</summary>
    internal bool Away => _shown > 0;

    /// <summary>Takes in where a picture was drawn. The computer moves it along with new output, and to 0 for a key or a full-screen program.</summary>
    /// <param name="back">The rows back it was drawn for.</param>
    /// <param name="oldest">How many rows back there are.</param>
    internal void Drawn(int back, int oldest)
    {
        // why: the computer moves its place by the new rows, so what a finger still on the glass asks for next must count them
        _asked = _asked > 0 ? Math.Clamp(_asked + Math.Max(0, oldest - _oldest), 0, oldest) : 0;
        (_shown, _oldest, _answered) = (back, oldest, true);
        Latest.IsVisible = Away;
    }

    /// <summary>Goes back to live: the next picture is followed again. A key does the same on the computer by itself.</summary>
    internal void GoLive()
    {
        if (_shown == 0 && _asked == 0)
        {
            return;
        }

        (_over, _asked, _rest) = (_swipe, 0, 0);
        _live();
    }

    /// <summary>Forgets the place: the link is gone, and the next one starts live.</summary>
    internal void Reset()
    {
        GoLive();
        Drawn(back: 0, oldest: 0);
    }

    private void Swiped(ScrollGestureEventArgs e)
    {
        var row = _rowHeight();
        if (e.Id == _over || _oldest == 0 || row <= 0)
        {
            return;
        }

        if (e.Id != _swipe)
        {
            (_swipe, _rest) = (e.Id, 0);
            _asked = _answered ? _shown : _asked;
        }

        // A finger moving down has a negative delta. What isn't taken here pans the picture.
        var older = e.Delta.Y < 0 && _scroll.Offset.Y <= 0 && _asked < _oldest;
        var newer = e.Delta.Y > 0 && _asked > 0;
        if (!older && !newer)
        {
            return;
        }

        e.Handled = true;
        _scroll.Offset = _scroll.Offset.WithX(_scroll.Offset.X + e.Delta.X);
        _rest -= e.Delta.Y;
        var rows = (int)(_rest / row);
        _rest -= rows * row;
        Ask(Math.Clamp(_asked + rows, 0, _oldest));
    }

    private void Ask(int back)
    {
        if (back != _asked)
        {
            (_asked, _answered) = (back, false);
            _send(TerminalSocketMessages.Scroll(back));
        }
    }
}
