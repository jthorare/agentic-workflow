using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>
/// The live terminal of one session. It is drawn at the computer's own width and panned, so the phone opening, closing or turning keeps the place and
/// changes nothing on the computer, until a person taps "Fit to phone". Keys go out as they are pressed, only while the picture is live; none is kept for later.
/// </summary>
internal sealed class PhoneTerminal : IWallTerminal
{
    private readonly TerminalPaneControl _pane = new() { Width = 1, Height = 1, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, TerminalFontSize = 11 };
    private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new(16, 0, 16, 8) };
    private readonly Button _retry = new() { Content = "Retry", Margin = new(0, 0, 16, 8), IsVisible = false };
    private readonly ToggleButton _fit = new() { Content = "Fit to phone", Margin = new(0, 0, 16, 8), MinHeight = 44, IsEnabled = false };
    private readonly Button _type = new() { Content = "Type", Margin = new(0, 0, 8, 8), MinHeight = 44, IsEnabled = false };
    private readonly CancellationTokenSource _closed = new();
    private readonly TerminalInput _input;
    private readonly CancellationToken _whileOpen;
    private Action _hangUp = static () => { };
    private ITerminalLink? _link;
    private Task _sending = Task.CompletedTask;
    private (int Cols, int Rows) _fitted;
    private readonly ITerminalConnector _connector;
    private readonly Func<Uri> _address;
    private readonly WallTarget _target;
    private readonly ScrollViewer _scroll;
    private TerminalGrid? _grid;
    private bool _followPosted;
    private readonly TimeProvider _clock;
    private readonly TextBlock _question = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new(16, 0, 8, 0) };
    private readonly DockPanel _ask = new() { IsVisible = false, Margin = new(0, 0, 0, 4) };
    private (ITerminalLink Link, string Text)? _asked;
    private bool _follow = true;   // the cursor's line stays in view until the person scrolls it away

    internal PhoneTerminal(ITerminalConnector connector, Func<Uri> address, WallTarget target, TimeProvider? clock = null)
    {
        (_connector, _address, _target, _whileOpen, _clock) = (connector, address, target, _closed.Token, clock ?? TimeProvider.System);
        _input = new TerminalInput(Send, () => _ = Paste()) { Enabled = false };
        AutomationProperties.SetName(_fit, "Fit to phone");
        AutomationProperties.SetName(_type, "Type");
        _type.Click += (_, _) => _input.Box.Focus();
        _fit.Click += (_, _) => FitTapped();
        var bar = new DockPanel();
        foreach (var button in new Control[] { _fit, _type, _retry })
        {
            DockPanel.SetDock(button, Dock.Right);
            bar.Children.Add(button);
        }

        bar.Children.Add(_status);
        DockPanel.SetDock(bar, Dock.Top);
        _input.Box.GotFocus += (_, _) => Marked(on: true);
        _input.Box.LostFocus += (_, _) => Marked(on: false);
        BuildQuestion();
        var layout = new DockPanel();
        layout.Children.Add(bar);
        DockPanel.SetDock(_input.Bar, Dock.Bottom);
        layout.Children.Add(_input.Bar);
        DockPanel.SetDock(_ask, Dock.Bottom);
        layout.Children.Add(_ask);
        _scroll = new ScrollViewer { Content = _pane, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        _scroll.ScrollChanged += (_, e) => Scrolled(e);
        layout.Children.Add(new Panel { Children = { _input.Box, _scroll } });
        _scroll.Tapped += (_, _) => _input.Box.Focus();
        View = layout;
        _pane.SizeChanged += (_, _) => Fit();   // the first layout measures a cell, which sizes the pane
        _retry.Click += (_, _) => Streaming = Stream();
        Streaming = Stream();
    }

    public Control View { get; }

    /// <summary>Gets the running stream; a test waits on it.</summary>
    internal Task Streaming { get; private set; }

    /// <summary>The terminals of a computer a tab is showing.</summary>
    internal static Func<WallTarget, IWallTerminal> For(PhoneTabContext context)
    {
        var connector = RemoteSindri.Terminals(context.Secrets, context.Computer.Id);
        return target => new PhoneTerminal(connector, context.Address, target, context.Clock);
    }

    // Cancelled first: the running stream holds the token, and a cancelled token stays readable after the dispose.
    public void Dispose()
    {
        _closed.Cancel();
        _closed.Dispose();
    }

    private async Task Stream()
    {
        (_retry.IsVisible, _pane.Dimmed) = (false, true);
        Off();
        Say("Connecting…");
        using var stream = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
        _hangUp = stream.Cancel;
        try
        {
            // why: a hello resizes nothing. A Rex block is drawn only as wide and as tall as asked here; tmux ignores it
            var open = new TerminalOpen(_address(), _target.Provider, _target.Id, Cols: 200, Rows: 200);
            var end = await LiveStream.Run(_connector, open, new LiveEvents(Draw, Live, Stale, _clock), stream.Token).ConfigureAwait(true);
            _hangUp = static () => { };   // its source is disposed when this method returns
            Off();
            Say(Words(end));
            _retry.IsVisible = end != LiveEnd.AccessEnded;
        }
        catch (OperationCanceledException)
        {
            // the view was closed
        }
    }

    private void Draw(TerminalGrid grid)
    {
        (_grid, _pane.Dimmed) = (grid, false);
        Fit();
        Follow();
    }

    private void Live(ITerminalLink? link)
    {
        if (link is not null && ReferenceEquals(link, _link))
        {
            return;   // another picture of the same link: what is said stays
        }

        _link = link;
        _input.Enabled = _type.IsEnabled = _fit.IsEnabled = link is not null;
        Say(link is null ? "View only. Type into this one on the computer." : null);
    }

    private void Off()
    {
        (_link, _fitted) = (null, default);
        _input.Enabled = _type.IsEnabled = _fit.IsEnabled = false;
        _fit.IsChecked = false;
        Ask(null);
    }

    // why: a link that drops takes its keys with it, so what is typed here can't reach the next one
    private void Send(string message)
    {
        if (_link is { } link)
        {
            Say(words: null);   // what was said about the last key or paste is over
            _sending = After(_sending, link, message);
        }
    }

    private async Task After(Task before, ITerminalLink link, string message)
    {
        // why: one send that failed must not stop every key after it
        await before.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        try
        {
            _ = await link.Send(message, _whileOpen).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // the view was closed
        }
    }

    private async Task Paste()
    {
        var link = _link;
        if (link is null || TopLevel.GetTopLevel(View)?.Clipboard is not { } clipboard)
        {
            return;
        }

        var text = await clipboard.TryGetTextAsync().ConfigureAwait(true);

        // why: iOS may ask first, and the link can drop meanwhile
        if (text is not { Length: > 0 } || !ReferenceEquals(link, _link))
        {
            return;
        }

        if (System.Text.Encoding.UTF8.GetByteCount(text) > TerminalSocketMessages.MaxPasteBytes)
        {
            Say("That is too long to paste.");
            return;
        }

        // why: the key shows nothing of what it sends, and a shell without bracketed paste runs every line. A lone line goes in without its end
        var lines = text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n').Length;
        if (lines == 1)
        {
            Send(TerminalSocketMessages.Paste(text.TrimEnd('\r', '\n')));
            return;
        }

        _asked = (link, text);
        Ask(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Paste {lines} lines?"));
    }

    private void BuildQuestion()
    {
        var yes = new Button { Content = "Paste", MinHeight = 44, Margin = new(0, 0, 8, 0) };
        var no = new Button { Content = "Cancel", MinHeight = 44, Margin = new(0, 0, 16, 0) };
        AutomationProperties.SetName(yes, "Paste the lines");
        AutomationProperties.SetName(no, "Cancel the paste");
        (yes.Focusable, no.Focusable) = (false, false);
        yes.Click += (_, _) =>
        {
            if (_asked is { } asked && ReferenceEquals(asked.Link, _link))
            {
                Send(TerminalSocketMessages.Paste(asked.Text));
            }

            Ask(null);
        };
        no.Click += (_, _) => Ask(null);
        foreach (var button in new[] { no, yes })
        {
            DockPanel.SetDock(button, Dock.Right);
            _ask.Children.Add(button);
        }

        _ask.Children.Add(_question);
    }

    private void Ask(string? question)
    {
        (_question.Text, _ask.IsVisible) = (question, question is not null);
        _asked = question is null ? null : _asked;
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

        // why: closing the socket is what gives the computer its old size back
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

        var size = (Cols: Math.Clamp((int)(_scroll.Viewport.Width / cell.Width), 20, 400), Rows: Math.Clamp((int)(_scroll.Viewport.Height / cell.Height), 5, 200));

        // why: the keyboard coming up only takes rows away, and a program on the computer redraws on every size. Rows that come back are asked for
        if (size.Cols != _fitted.Cols || size.Rows > _fitted.Rows)
        {
            _fitted = size;
            Send(TerminalSocketMessages.Size(size.Cols, size.Rows));
        }
    }

    private void Stale()
    {
        Off();
        _pane.Dimmed = true;
        Say("Connecting…");
    }

    private void Say(string? words) => (_status.Text, _status.IsVisible) = (words, words is not null);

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
                if (_follow)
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
        return Math.Max(0, Math.Max(Math.Min(_scroll.Offset.Y, bottom - _pane.CellSize.Height), bottom - _scroll.Viewport.Height));   // Math.Clamp throws while the view has no height yet
    }

    private static string Words(LiveEnd end) => end switch
    {
        LiveEnd.Gone => "This session ended.",
        LiveEnd.NoTerminal => "This session has no terminal to show.",
        LiveEnd.AccessEnded => "This phone's access ended. Pair it again on the computer.",
        LiveEnd.RemoteOff => "Remote access is off on the computer.",
        LiveEnd.TooMany => "The computer has too many terminals open. Close one there.",
        LiveEnd.Dropped => "The live view stopped.",
        _ => "The live view stopped.",
    };
}
