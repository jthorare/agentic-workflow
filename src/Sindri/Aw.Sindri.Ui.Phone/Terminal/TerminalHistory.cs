using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.GestureRecognizers;
using Avalonia.Layout;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>
/// Looking back at older lines. The computer holds them and draws the rows this phone asks for, for this phone only: its own window stays where it is.
/// A finger pans the picture first, and past its top edge each row's worth of movement asks for one row further back.
/// </summary>
internal sealed class TerminalHistory
{
    private static readonly TimeSpan _saidFor = TimeSpan.FromSeconds(4);
    private readonly ScrollViewer _scroll;
    private readonly Func<double> _rowHeight;
    private readonly Action<string> _send;
    private readonly Action _live;
    private readonly Action<string?> _say;
    private readonly TimeProvider _clock;
    private ITimer? _hush;   // takes the words away again
    private bool? _fullScreen;   // whether the program on screen fills it; null while no picture is live
    private bool _told;
    private int _shown;   // the rows back the picture on screen was drawn for; 0 is live
    private int _oldest;   // how many rows back there are
    private int _asked;
    private bool _answered = true;   // the picture for the last ask came; one for an earlier ask doesn't count
    private int _swipe;
    private int _over;   // a swipe that may still glide, but was ended by going live
    private double _rest;

    /// <summary>Initializes a new instance of the <see cref="TerminalHistory"/> class.</summary>
    /// <param name="content">What the scroll view holds; it takes the finger.</param>
    /// <param name="scroll">Pans the picture.</param>
    /// <param name="rowHeight">Gives the height of a row now.</param>
    /// <param name="send">Sends a message to the computer.</param>
    /// <param name="say">Puts a sentence above the terminal, or takes it away with null.</param>
    /// <param name="live">Told when the view goes back to live, so that it follows the cursor again.</param>
    /// <param name="clock">Times how long a sentence stays.</param>
    internal TerminalHistory(Control content, ScrollViewer scroll, Func<double> rowHeight, Action<string> send, Action<string?> say, Action live, TimeProvider clock)
    {
        (_scroll, _rowHeight, _send, _say, _live, _clock) = (scroll, rowHeight, send, say, live, clock);

        // why: the scroll view's own recognizer ignores a finger that moves down from the top edge. This one has no edges, and is asked first
        content.GestureRecognizers.Add(new ScrollGestureRecognizer { CanHorizontallyScroll = true, CanVerticallyScroll = true, IsScrollInertiaEnabled = true });
        content.AddHandler(InputElement.ScrollGestureEvent, (_, e) => Swiped(e));
        // why: the lines it asks for move no offset. A positive speed goes to newer lines
        // A swipe that going live ended moves no line any more
        CoastGuard.Reads(content, speed => _swipe != _over && (speed < 0 ? _asked < _oldest : _asked > 0));
        AutomationProperties.SetName(Latest, "Latest lines");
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
    /// <param name="grid">The picture.</param>
    /// <param name="oldest">How many rows back there are.</param>
    internal void Drawn(TerminalGrid grid, int oldest)
    {
        if (oldest > 0 || grid.AlternateScreen != _fullScreen)
        {
            Hush();
        }

        _fullScreen = grid.AlternateScreen;
        Place(grid.Back, oldest);
    }

    private void Place(int back, int oldest)
    {
        // why: the computer moves its place by the new rows, so what a finger still on the glass asks for next must count them
        _asked = _asked > 0 ? Math.Clamp(_asked + Math.Max(0, oldest - _oldest), 0, oldest) : 0;
        (_shown, _oldest, _answered) = (back, oldest, _answered || back == _asked);
        Latest.IsVisible = Away;
    }

    /// <summary>Goes back to live: the next picture is followed again. A key does the same on the computer by itself.</summary>
    internal void GoLive()
    {
        _over = _swipe;   // also a swipe that only pans yet: it could still glide past the top
        if (_shown == 0 && _asked == 0)
        {
            return;
        }

        (_asked, _answered, _rest) = (0, false, 0);
        _live();
    }

    /// <summary>Forgets the place: the link is gone, and the next one starts live.</summary>
    internal void Reset()
    {
        GoLive();
        Place(back: 0, oldest: 0);
        Forget();
        _fullScreen = null;
    }

    /// <summary>Takes away what a swipe was answered with, if it still shows: it lies over the terminal's first lines.</summary>
    internal void Hush()
    {
        if (_told)
        {
            Forget();
            _say(null);
        }
    }

    /// <summary>Stops timing the sentence, which something else took over, or nobody sees.</summary>
    internal void Forget()
    {
        _hush?.Dispose();
        (_hush, _told) = (null, false);
    }

    private void Swiped(ScrollGestureEventArgs e)
    {
        var row = _rowHeight();
        if (e.Id == _over || row <= 0)
        {
            return;
        }

        if (_oldest == 0)
        {
            SayNone(e);
            return;
        }

        if (e.Id != _swipe)
        {
            (_swipe, _rest) = (e.Id, 0);
            _asked = _answered ? _shown : _asked;
        }

        if (Moves(e.Delta.Y))
        {
            Move(e, row);
        }
    }

    // A finger moving down has a negative delta. What isn't taken here pans the picture.
    private bool Moves(double down) => down < 0 ? _scroll.Offset.Y <= 0 && _asked < _oldest : down > 0 && _asked > 0;

    private void Move(ScrollGestureEventArgs e, double row)
    {
        e.Handled = true;
        _scroll.Offset = _scroll.Offset.WithX(_scroll.Offset.X + e.Delta.X);
        _rest -= e.Delta.Y;
        var rows = (int)(_rest / row);
        _rest -= rows * row;
        Ask(Math.Clamp(_asked + rows, 0, _oldest));
    }

    // why: a swipe that does nothing looks broken. A Rex block never has older lines. For a full-screen program the computer would turn a swipe into arrow keys
    // when the program takes no mouse, and a picture doesn't say whether it does
    private void SayNone(ScrollGestureEventArgs e)
    {
        if (!_told && _fullScreen is { } full && e.Delta.Y < 0 && Math.Abs(e.Delta.Y) > Math.Abs(e.Delta.X) && _scroll.Offset.Y <= 0)
        {
            _told = true;
            // why: the timer fires on another thread, maybe after this screen's UI thread ended. Asking for "the" UI thread there finds the next one, or makes one (#7069)
            _hush = _clock.CreateTimer(_ => _scroll.Dispatcher.Post(Hush), state: null, _saidFor, Timeout.InfiniteTimeSpan);
            _say(full ? "This program fills the screen. Scroll it on the computer." : "No older lines here.");
        }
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
