using System.Security.Cryptography;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>
/// The live terminal of one session. It is drawn at the computer's own width and panned, so the phone opening, closing or turning keeps the place and
/// changes nothing on the computer, until a person taps "Fit to phone". A swipe past the top looks at older lines. Keys go out as they are pressed, only while the picture is live; none is kept for later.
/// </summary>
internal sealed class PhoneTerminal : IWallTerminal
{
    // why: the thin sideways scroll bar lies over the bottom 4 points of the view, and the tails of "p", "g" and "y"
    // reach 2 points below their cell. With 1 point between them, the bar never crosses the last row's letters.
    internal const double UnderLastRow = 7;
    private readonly TerminalPaneControl _pane = new() { Width = 1, Height = 1, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, TerminalFontSize = 11, Margin = new(0, 0, 0, UnderLastRow) };
    private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new(16, 0, 16, 8) };
    private readonly Button _retry = new() { Content = "Retry", Margin = new(0, 0, 16, 8), MinHeight = 44, IsVisible = false };
    private readonly ToggleButton _fit = new() { Content = "Fit to phone", Margin = new(0, 0, 16, 8), MinHeight = 44, IsEnabled = false };
    private readonly CancellationTokenSource _closed = new();
    private Action _hangUp = static () => { };
    private (int Cols, int Rows) _fitted;
    private readonly ITerminalConnector _connector;
    private readonly Func<Uri> _address;
    private readonly WallTarget _target;
    private readonly ScrollViewer _scroll;
    private TerminalGrid? _grid;
    private bool _followPosted;
    private readonly TimeProvider _clock;
    private readonly TerminalTyping _typing;
    private readonly TerminalHistory _history;
    private readonly Button _type;
    private bool _follow = true;   // the cursor's line stays in view until the person scrolls it away
    private bool _resizable = true;   // false once the computer says this session keeps its size: "Fit to phone" would do nothing

    internal PhoneTerminal(ITerminalConnector connector, Func<Uri> address, WallTarget target, TimeProvider? clock = null)
    {
        (_connector, _address, _target, _clock) = (connector, address, target, clock ?? TimeProvider.System);
        _typing = new TerminalTyping(Say, GoLive, _closed.Token);
        AutomationProperties.SetName(_fit, "Fit to phone");
        Keyboard = new TerminalKeyboard(_typing.Input.Box);
        _type = Keyboard.Button;
        _fit.Click += (_, _) => FitTapped();
        var buttons = new WrapPanel { Children = { _retry, _type, _fit } };
        var bar = new BesideOrUnder { Margin = new(0, 8, 0, 0), WrappedEnd = 8, Children = { _status, buttons } };   // as far from the top as a pane's session name; "Type" brings 8 of the 16 at the right
        DockPanel.SetDock(bar, Dock.Top);
        _typing.Input.Box.GotFocus += (_, _) => Marked(on: true);
        _typing.Input.Box.LostFocus += (_, _) => Marked(on: false);
        var layout = new DockPanel { Classes = { "terminal" } };   // the theme centers the words of every button in here
        layout.Children.Add(bar);
        DockPanel.SetDock(_typing.Input.Bar, Dock.Bottom);
        layout.Children.Add(_typing.Input.Bar);
        DockPanel.SetDock(_typing.Question, Dock.Bottom);
        layout.Children.Add(_typing.Question);
        var touched = new Panel { Background = Brushes.Transparent, Children = { _pane } };   // why: the pane feels a finger only where it draws
        _scroll = new ScrollViewer { Content = touched, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        _history = new TerminalHistory(touched, _scroll, () => _pane.CellSize.Height, _typing.Send, SayOfHistory, () => _follow = true);
        _scroll.ScrollChanged += (_, e) => Scrolled(e);
        layout.Children.Add(new Panel { Children = { _typing.Input.Box, _scroll, _history.Latest } });
        _scroll.Tapped += (_, _) => Keyboard.Open();
        View = layout;
        _pane.SizeChanged += (_, _) => Fit();   // the first layout measures a cell, which sizes the pane
        _retry.Click += (_, _) =>
        {
            _hangUp();   // a stream that waits to ask again ends, and the new one dials at once
            Streaming = Stream();
        };
        Streaming = Stream();
    }

    public Control View { get; }

    /// <summary>Gets what knows whether the keyboard is up.</summary>
    internal TerminalKeyboard Keyboard { get; }

    /// <summary>Gets the running stream; a test waits on it.</summary>
    internal Task Streaming { get; private set; }

    /// <summary>The terminals of a computer a tab is showing.</summary>
    internal static Func<WallTarget, IWallTerminal> For(PhoneTabContext context)
    {
        var connector = RemoteSindri.Terminals(context.Secrets, context.Computer.Id);
        return target => new PhoneTerminal(connector, context.Address, target, context.Clock);
    }

    // Cancelled before the dispose: the running stream holds the token, and a cancelled token stays readable after it.
    public void Dispose()
    {
        _typing.Use(link: null);   // a paste question, or a clipboard still being read, ends with the view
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
            var end = await LiveStream.Run(_connector, Open, new LiveEvents(Draw, Live, Stale, Unanswered, _clock), stream.Token).ConfigureAwait(true);
            Ended(Words(end), retry: end != LiveEnd.AccessEnded);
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
        Say(words);
        (_retry.Content, _retry.IsVisible) = ("Retry", retry);
        _type.IsVisible = _fit.IsVisible = false;   // neither can do anything now, and the message needs the width
    }

    private void GoLive() => _history.GoLive();

    private void Draw(TerminalGrid grid, int older)
    {
        _history.Drawn(grid, older);
        (_grid, _pane.Dimmed) = (grid, false);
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
        Say(link is null ? "View only. Type into this one on the computer." : null);
    }

    // The stream goes on asking by itself; the button asks now. The last picture stays.
    private void Unanswered()
    {
        Say(Words(LiveEnd.NoAnswer));
        (_retry.Content, _retry.IsVisible) = ("Try again", true);
        _type.IsVisible = _fit.IsVisible = false;   // as after an end: the words need the width
    }

    private void Off()
    {
        _typing.Use(link: null);
        _history.Reset();
        _fitted = default;
        _fit.IsChecked = _type.IsEnabled = _fit.IsEnabled = false;
    }

    private void Marked(bool on)
    {
        _pane.HasPaneFocus = on;
        _type.Classes.Set("primary", on);
    }

    private void FitTapped()
    {
        if (_fit.IsChecked == true)
        {
            Resize();
            return;
        }

        // why: no message takes a size back. The computer lets go of the window's size when the socket closes, so a new one is opened
        _hangUp();
        Streaming = Stream();
    }

    // Asks the computer for as many columns and rows as the view shows. Only a tap, and the phone folding after one, come here.
    private void Resize()
    {
        var cell = _pane.CellSize;
        if (_fit.IsChecked != true || cell.Width <= 0)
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

    private void Say(string? words) => (_status.Text, _status.IsVisible) = (words, words is not null);

    // why: these words take the place of the sentence that the terminal is view only, and that stays true
    private void SayOfHistory(string? words) => Say(words is not null && _typing.Link is null ? "View only. " + words : words);

    private void Fit()
    {
        _pane.Draw(_grid);
        if (_grid is { } grid && _pane.CellSize.Width > 0)
        {
            (_pane.Width, _pane.Height) = (grid.Width * _pane.CellSize.Width, grid.Rows * _pane.CellSize.Height);
        }
    }

    private void Scrolled(ScrollChangedEventArgs e)
    {
        if (e.ViewportDelta != default)
        {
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

    private static string Words(LiveEnd end) => end switch
    {
        LiveEnd.Gone => "This session ended.",
        LiveEnd.NoAnswer => "Your computer didn't answer in time.",
        LiveEnd.NoTerminal => "This session has no terminal to show.",
        LiveEnd.AccessEnded => "This phone's access ended. Pair it again on the computer.",
        LiveEnd.RemoteOff => "Remote access is off on the computer.",
        LiveEnd.TooMany => "The computer has too many terminals open. Close one there.",
        LiveEnd.Dropped => "The live view stopped.",
        _ => "The live view stopped.",
    };
}
