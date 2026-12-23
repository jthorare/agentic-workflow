using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>
/// The read-only live terminal of one session. It is drawn at the computer's own width and panned, never refitted, so the phone opening, closing or turning
/// keeps the place and changes nothing on the computer.
/// </summary>
internal sealed class PhoneTerminal : IWallTerminal
{
    private readonly TerminalPaneControl _pane = new() { Width = 1, Height = 1, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, TerminalFontSize = 11 };
    private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new(16, 0, 16, 8) };
    private readonly Button _retry = new() { Content = "Retry", Margin = new(0, 0, 16, 8), IsVisible = false };
    private readonly CancellationTokenSource _closed = new();
    private readonly ITerminalConnector _connector;
    private readonly Func<Uri> _address;
    private readonly WallTarget _target;
    private readonly ScrollViewer _scroll;
    private TerminalGrid? _grid;
    private bool _followPosted;
    private bool _follow = true;   // the cursor's line stays in view until the person scrolls it away

    internal PhoneTerminal(ITerminalConnector connector, Func<Uri> address, WallTarget target)
    {
        (_connector, _address, _target) = (connector, address, target);
        var bar = new DockPanel();
        DockPanel.SetDock(_retry, Dock.Right);
        bar.Children.Add(_retry);
        bar.Children.Add(_status);
        DockPanel.SetDock(bar, Dock.Top);
        var layout = new DockPanel();
        layout.Children.Add(bar);
        _scroll = new ScrollViewer { Content = _pane, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        _scroll.ScrollChanged += (_, e) => Scrolled(e);
        layout.Children.Add(_scroll);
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
        return target => new PhoneTerminal(connector, context.Address, target);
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
        Say("Connecting…");
        try
        {
            // why: no `size` message is ever sent, so this resizes nothing. A Rex block is drawn only as wide and as tall as asked here; tmux ignores it
            var open = new TerminalOpen(_address(), _target.Provider, _target.Id, Cols: 200, Rows: 200);
            var end = await LiveStream.Run(_connector, open, Draw, Stale, _closed.Token).ConfigureAwait(true);
            Say(Words(end));
            _retry.IsVisible = end != LiveEnd.AccessEnded;
        }
        catch (OperationCanceledException)
        {
            // the view was closed
        }
        catch (CryptographicException e)
        {
            Say("This phone couldn't read its key: " + e.Message);
            _retry.IsVisible = true;
        }
    }

    private void Draw(TerminalGrid grid)
    {
        (_grid, _pane.Dimmed) = (grid, false);
        Say(words: null);
        Fit();
        Follow();
    }

    private void Stale()
    {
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
