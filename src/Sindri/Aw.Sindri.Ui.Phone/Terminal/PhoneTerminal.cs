using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>
/// The live terminal of one session. It is drawn at the computer's own width and panned, so the phone opening, closing or turning keeps the place and
/// changes nothing on the computer, until a person taps "Fit to phone". A swipe past the top looks at older lines. Keys go out as they are pressed, only while the picture is live; none is kept for later.
/// </summary>
internal sealed partial class PhoneTerminal : IWallTerminal
{
    // why: the thin sideways scroll bar lies over the bottom 4 points of the view, and the tails of "p", "g" and "y"
    // reach 2 points below their cell. With 1 point between them, the bar never crosses the last row's letters.
    internal const double UnderLastRow = 7;
    private const string ViewOnly = "View only. Type into this one on the computer.";
    private readonly TerminalPaneControl _pane = new() { Width = 1, Height = 1, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, TerminalFontSize = 11, Margin = new(0, 0, 0, UnderLastRow) };
    private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new(16, 0, 16, 8) };
    private readonly Button _retry = new() { Content = "Try again", Margin = new(0, 0, 16, 8), MinHeight = 44, IsVisible = false };
    private readonly CancellationTokenSource _closed = new();
    private Action _hangUp = static () => { };
    private (int Cols, int Rows) _fitted;
    private readonly ITerminalConnector _connector;
    private readonly Func<Uri> _address;
    private readonly WallTarget _target;
    private readonly ScrollViewer _scroll;
    private readonly (FitChoices Choices, string Computer) _remembered = (new(), string.Empty);
    private TerminalGrid? _grid;
    private bool _followPosted;
    private readonly TimeProvider _clock;
    private readonly TerminalTyping _typing;
    private readonly TerminalHistory _history;
    private readonly KeyTimes _times;
    private readonly Button _type;
    private readonly NamedToggle _fit = new() { Content = "Fit to phone", Says = "Fit to phone", Margin = new(0, 0, 16, 8), MinHeight = 44, MinWidth = 44, IsEnabled = false };
    private readonly WrapPanel _buttons;
    private readonly Panel _said = new() { VerticalAlignment = VerticalAlignment.Top };
    private readonly Panel _keys = new();
    private bool _follow = true;   // the cursor's line stays in view until the person scrolls it away
    private bool _resizable = true;   // false once the computer says this session keeps its size: "Fit to phone" would do nothing

    internal PhoneTerminal(ITerminalConnector connector, Func<Uri> address, WallTarget target, TimeProvider? clock = null, KeyTimes? times = null)
    {
        (_connector, _address, _target, _clock, _times) = (connector, address, target, clock ?? TimeProvider.System, times ?? KeyTimes.App());
        _typing = new TerminalTyping(Say, Typed, _closed.Token);
        Keyboard = new TerminalKeyboard(_typing.Input.Box);
        _type = Keyboard.Button;
        _fit.Click += (_, _) => FitTapped();
        // why: the two buttons lie here until a screen takes them to the row of the session's name, which leaves the terminal this room
        _buttons = new WrapPanel { Children = { _type, _fit } };
        (_buttons.Margin, _buttons.HorizontalAlignment) = (new(0, 8, 8, 0), HorizontalAlignment.Right);   // why: 8 at the right for buttons that wrap
        DockPanel.SetDock(_buttons, Dock.Top);
        LaySaid();
        _typing.Input.Box.GotFocus += (_, _) => Marked(on: true);
        _typing.Input.Box.LostFocus += (_, _) => Marked(on: false);
        var layout = new DockPanel { Classes = { "terminal" } };   // the theme centers the words of every button in here
        layout.Children.Add(_buttons);
        _keys.Children.Add(_typing.Input.Bar);
        DockPanel.SetDock(_keys, Dock.Bottom);
        layout.Children.Add(_keys);
        DockPanel.SetDock(_typing.Question, Dock.Bottom);
        layout.Children.Add(_typing.Question);
        var touched = new Panel { Background = Brushes.Transparent, Children = { _pane } };   // why: the pane feels a finger only where it draws
        _scroll = new ScrollViewer { Content = touched, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        _history = new TerminalHistory(touched, _scroll, () => _pane.CellSize.Height, _typing.Send, SayOfHistory, () => _follow = true, _clock);
        _scroll.ScrollChanged += (_, e) => Scrolled(e);
        // why: what is said lies over the terminal's first lines, so that no button and no line of it moves when the words come or go
        var screen = new Panel { Children = { _typing.Input.Box, _scroll, _history.Latest } };
        DarkGround(screen);
        Grid.SetRow(screen, 1);
        Grid.SetRowSpan(_said, 2);
        layout.Children.Add(new Grid { RowDefinitions = new("Auto,*"), Children = { screen, _said } });
        _scroll.Tapped += (_, _) => Keyboard.Open();
        _scroll.AddHandler(InputElement.PointerPressedEvent, (_, _) => _history.Hush(), RoutingStrategies.Tunnel, handledEventsToo: true);   // why: the next tap or swipe takes the words away
        View = layout;
        FitWhenItChanges();
        _retry.Click += (_, _) => Redial();
        Streaming = Stream();
    }

    // why: a stream that waits to ask again ends, and the new one dials at once
    private void Redial()
    {
        _hangUp();
        Streaming = Stream();
    }

    public Control View { get; }

    /// <summary>Gets what keeps "Fit to phone" for the next terminal of this session, and the id of its computer.</summary>
    internal (FitChoices Choices, string Computer) Remembered
    {
        get => _remembered;

        // why: the size itself is asked for at the first picture, as after a break of the link
        init => (_remembered, _fit.IsChecked) = (value, value.Choices.IsOn(value.Computer, _target));
    }

    /// <inheritdoc />
    public Control TakeTools()
    {
        _ = _buttons.Children.Remove(_type);
        _ = _buttons.Children.Remove(_fit);
        Bar();
        return new TerminalTools(Keyboard, _fit);
    }

    /// <inheritdoc />
    public Control TakeKeys()
    {
        _ = _keys.Children.Remove(_typing.Input.Bar);
        return _typing.Input.Bar;
    }

    /// <summary>Gets what knows whether the keyboard is up.</summary>
    internal TerminalKeyboard Keyboard { get; }

    /// <summary>Gets the running stream; a test waits on it.</summary>
    internal Task Streaming { get; private set; }

    /// <summary>The terminals of a computer a tab is showing.</summary>
    internal static Func<WallTarget, IWallTerminal> For(PhoneTabContext context)
    {
        var connector = RemoteSindri.Terminals(context.Secrets, context.Computer.Id);
        return target => new PhoneTerminal(connector, context.Address, target, context.Clock) { Remembered = (context.Fits, context.Computer.Id.Value) };
    }

    // Cancelled before the dispose: the running stream holds the token, and a cancelled token stays readable after it.
    public void Dispose()
    {
        _typing.Use(link: null);   // a paste question, or a clipboard still being read, ends with the view
        _history.Forget();
        _retry.Opacity = 0;   // a picture that stays offers no retry of its own; not IsVisible, which would move the terminal
        _closed.Cancel();
        _closed.Dispose();
    }

    private async Task Stream()
    {
        (_retry.IsVisible, _type.IsVisible, _fit.IsVisible, _pane.Dimmed) = (false, true, _resizable, true);
        Off();
        Say("Connecting…");
        using var stream = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
        _hangUp = stream.Cancel;
        try
        {
            // why: a hello resizes nothing. A Rex block is drawn only as wide and as tall as asked here; tmux ignores it
            TerminalOpen Open() => new(_address(), _target.Provider, _target.Id, Cols: 200, Rows: 200);
            var end = await LiveStream.Run(_connector, Open, new LiveEvents(Draw, Live, Stale, Waiting, _clock), drawnBefore: _grid is not null, stream.Token).ConfigureAwait(true);
            if (end == LiveEnd.Gone)
            {
                Remember(on: false);   // why: no later session starts with what this one was left with
            }

            Ended(end.Words(), retry: end != LiveEnd.AccessEnded);
        }
        catch (OperationCanceledException)
        {
            // the view was closed
        }
        catch (CryptographicException e)
        {
            Ended("This phone couldn't read its key: " + e.Message, retry: true);
        }
    }

    private void Ended(string words, bool retry)
    {
        _hangUp = static () => { };   // the stream's source is disposed when the stream returns
        Off();
        _retry.IsVisible = retry;
        _type.IsVisible = _fit.IsVisible = false;   // neither can do anything now
        Say(words);
    }

    // A key, a text or a paste is about to go out.
    private void Typed()
    {
        _times.Typed();
        _history.GoLive();
    }

    private void Draw(TerminalGrid grid, int older)
    {
        _times.Drawn(grid);
        _history.Drawn(grid, older);
        (_grid, _pane.Dimmed) = (grid, false);
        Room();
        Fit();
        Follow();
    }

    private void Live(ITerminalLink? link, bool resizable)
    {
        if (link is not null && ReferenceEquals(link, _typing.Link))
        {
            return;   // another picture of the same link: what is said stays
        }

        _typing.Use(link);
        (_retry.IsVisible, _fit.IsVisible, _resizable) = (false, resizable, resizable);
        _type.IsEnabled = _fit.IsEnabled = link is not null;
        _type.IsVisible = link is not null;   // view only: there is no keyboard to open, and the words need the width
        Grid.SetRowSpan(_said, link is null ? 1 : 2);   // why: that one stays, so it takes a line and hides none
        Say(link is null ? ViewOnly : null);
        FitAgain(possible: link is not null && resizable);
    }

    // The stream goes on asking by itself; the button asks now. The last picture stays.
    private void Waiting(string words)
    {
        _retry.IsVisible = true;
        _type.IsVisible = _fit.IsVisible = false;   // as after an end
        Say(words);
    }

    private void Off()
    {
        _typing.Use(link: null);
        _times.Forget();
        _history.Reset();
        _fitted = default;
        _type.IsEnabled = _fit.IsEnabled = false;   // "Fit to phone" stays on: only a tap takes it back
        Grid.SetRowSpan(_said, 2);
    }

    private void Marked(bool on)
    {
        _pane.HasPaneFocus = on;
        _type.Classes.Set("primary", on);
    }

    private void FitTapped()
    {
        Remember(_fit.IsChecked == true);
        if (_fit.IsChecked == true)
        {
            Fit();   // the text goes to 11 before the cells are counted
            Resize();
            return;
        }

        // why: no message takes a size back. The computer lets go of the window's size when the socket closes, so a new one is opened
        _hangUp();
        Streaming = Stream();
    }

    // Asks the computer for as many columns and rows as the view shows, after a tap on "Fit to phone": then, when the view grows, and on each new link.
    private void Resize()
    {
        var cell = _pane.CellSize;
        // why: a new terminal can draw before it is laid out, and would ask for the smallest size there is
        if (_fit.IsChecked != true || cell.Width <= 0 || _scroll.Viewport.Width <= 0 || _typing.Link is null)
        {
            return;
        }

        var size = (Cols: Math.Clamp((int)(_scroll.Viewport.Width / cell.Width), 20, 400), Rows: Math.Clamp((int)((_scroll.Viewport.Height - UnderLastRow) / cell.Height), 5, 200));

        // why: the keyboard coming up only takes rows away, and a program on the computer redraws on every size. Rows that come back are asked for
        if (size.Cols != _fitted.Cols || size.Rows > _fitted.Rows)
        {
            _fitted = size;
            _typing.Send(TerminalSocketMessages.Size(size.Cols, size.Rows));
        }
    }

    private void Stale()
    {
        Off();
        _pane.Dimmed = true;
        Say("Connecting…");
    }

    private void Say(string? words)
    {
        (_status.Text, _status.IsVisible) = (words, words is not null);
        Bar();
    }

    // why: a row or a strip with nothing in it would still keep its distance from the top
    private void Bar()
    {
        _buttons.IsVisible = _buttons.Children.Contains(_type) && _type.IsVisible;
        _said.IsVisible = _status.IsVisible || _retry.IsVisible;
        Room();
    }

    // why: these words take the place of the sentence that the terminal is view only, and that stays true
    private void SayOfHistory(string? words) => Say(_typing.Link is not null ? words : words is null ? ViewOnly : "View only. " + words);
}
