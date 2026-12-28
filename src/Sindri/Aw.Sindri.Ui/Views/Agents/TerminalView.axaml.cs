#pragma warning disable MA0182 // the Agents page hosts the view in the U1 page PR
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.Views.Terminal;

namespace Aw.Sindri.Ui.Views.Agents;

/// <summary>
/// The terminal view (agents spec §15.3): the list on the left, the live pane on the right, a header and a footer. Its key handler runs on the tunnel, so
/// F6 and the second chord reach Sindri before the pane sees a key. Under 1100 px of width the list is a 56 px column.
/// </summary>
internal sealed partial class TerminalView : UserControl
{
    private const double NarrowBelow = 1100;

    private readonly TerminalTyping _typing;
    private TerminalViewViewModel? _asking;

    public TerminalView()
    {
        InitializeComponent();
        _typing = new TerminalTyping(this, PaneKey);
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        DataContextChanged += (_, _) => FollowStopAsk();
        Embedded.FitChanged += (_, e) => PaneFitChanged?.Invoke(this, e);
        Embedded.AttentionChanged += (_, e) => PaneAttentionChanged?.Invoke(this, e);
        Embedded.WheelScrolled += (_, e) => PaneWheelScrolled?.Invoke(this, e);
    }

    /// <summary>Raised when the pane gets or loses the keys, shows or hides: the page sends it to the socket, and Serve captures the pane at that rate (boards spec PR 4).</summary>
    internal event EventHandler<TerminalAttentionEventArgs>? PaneAttentionChanged;

    /// <summary>Raised for a key that goes to the agent (the pane has focus and the key is not a chord).</summary>
    internal event EventHandler<TerminalKeyEventArgs>? PaneKeyPressed;

    /// <summary>Raised when the person pastes into the pane and the clipboard holds text.</summary>
    internal event EventHandler<TerminalPasteEventArgs>? PanePasted;

    /// <summary>Reads the clipboard's text; the window's clipboard unless a test swaps it.</summary>
    internal Func<Task<string?>> ReadClipboard
    {
        get => field ??= ReadWindowClipboard;
        set;
    }

    /// <summary>Raised by Shift+PageUp (1) and Shift+PageDown (-1): the page asks Serve for the screen further back or towards live (#3730).</summary>
    internal event EventHandler<TerminalScrollEventArgs>? PaneScrollRequested;

    /// <summary>Raised on mouse wheel or trackpad vertical scroll over the live pane.</summary>
    internal event EventHandler<TerminalWheelEventArgs>? PaneWheelScrolled;

    /// <summary>Raised when the drawing area changes the columns and rows it fits.</summary>
    internal event EventHandler<TerminalSizeEventArgs>? PaneFitChanged;

    /// <summary>Raised by the Transcript button.</summary>
    internal event EventHandler? TranscriptRequested;

    /// <summary>The pane the socket's frames are drawn into.</summary>
    internal ITerminalPane PaneDrawing => Embedded.PaneDrawing;

    /// <summary>The list column's content (the page's row list).</summary>
    internal object? ListContent
    {
        get => ListHost.Content;
        set => ListHost.Content = value;
    }

    /// <summary>False when the page keeps the list beside this view: the view then draws only the pane, its header and its footer.</summary>
    internal bool ShowsList
    {
        get;
        set
        {
            field = value;
            ListFrame.IsVisible = value;
            Body.ColumnDefinitions[0].Width = value ? new GridLength(Bounds.Width < NarrowBelow ? 56 : 360) : new GridLength(0);
        }
    } = true;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Body.ColumnDefinitions[0].Width = ShowsList ? new GridLength(e.NewSize.Width < NarrowBelow ? 56 : 360) : new GridLength(0);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not TerminalViewViewModel vm)
        {
            return;
        }

        var name = TerminalKeyNames.From(e.Key, e.KeyModifiers);
        switch (vm.Route(name))
        {
            case TerminalKeyRoute.Handled:
                e.Handled = true;
                break;
            case TerminalKeyRoute.Pane:
                _typing.Take(e, name);
                break;
            case TerminalKeyRoute.Page:
            default:
                break;
        }
    }

    // A key in the pane: Shift+PageUp and Shift+PageDown ask for one screen of tmux history further back or towards live and send no key; a paste
    // sends the clipboard's text as one paste; any other key goes to the agent (Serve puts the pane back on live for it).
    private void PaneKey(string name, string? symbol)
    {
        if (DataContext is not TerminalViewViewModel vm)
        {
            return;
        }

        if (string.Equals(name, "Shift+PageUp", StringComparison.Ordinal))
        {
            PaneScrollRequested?.Invoke(this, new TerminalScrollEventArgs(1));
        }
        else if (string.Equals(name, "Shift+PageDown", StringComparison.Ordinal))
        {
            PaneScrollRequested?.Invoke(this, new TerminalScrollEventArgs(-1));
        }
        else if (TerminalKeyNames.IsPaste(name))
        {
            _ = PasteClipboard(vm);
        }
        else if (TerminalKeyNames.IsPictureKey(name))
        {
            _ = AttachOrKey(vm, name, symbol);
        }
        else
        {
            PaneKeyPressed?.Invoke(this, new TerminalKeyEventArgs(name, symbol));
        }
    }

    // Ctrl+V is the agent's own key: only a picture or a file on the clipboard takes it, any other clipboard sends the key on as before.
    private async Task AttachOrKey(TerminalViewViewModel vm, string name, string? symbol)
    {
        var version = vm.TargetVersion;
        if (!await TerminalFiles.TryAttach(vm, TopLevel.GetTopLevel(this)?.Clipboard).ConfigureAwait(true) && IsSamePasteTarget(vm, version))
        {
            PaneKeyPressed?.Invoke(this, new TerminalKeyEventArgs(name, symbol));
        }
    }

    private bool IsSamePasteTarget(TerminalViewViewModel vm, long version) =>
        IsEffectivelyVisible && ReferenceEquals(DataContext, vm) && vm.TargetVersion == version && vm.Side == TerminalSide.Pane;

    private async Task PasteClipboard(TerminalViewViewModel vm)
    {
        var target = vm.Target?.Key;
        var version = vm.TargetVersion;
        if (await TerminalFiles.TryAttach(vm, TopLevel.GetTopLevel(this)?.Clipboard).ConfigureAwait(true))
        {
            return;
        }

        string? text;
        try
        {
            text = await ReadClipboard().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is TimeoutException or System.Runtime.InteropServices.ExternalException or IOException or InvalidOperationException or ObjectDisposedException or OperationCanceledException)
        {
            // clipboard unavailable, locked, or window closed mid-read: drop cleanly rather than faulting a discarded task
            return;
        }

        if (!string.IsNullOrEmpty(text) && IsSamePasteTarget(vm, version))
        {
            PanePasted?.Invoke(this, new TerminalPasteEventArgs(text, target));
        }
    }

    private async Task<string?> ReadWindowClipboard() =>
        TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard ? await clipboard.TryGetTextAsync().ConfigureAwait(true) : null;

    private void OnClose(object? sender, RoutedEventArgs e) => (DataContext as TerminalViewViewModel)?.Close();

    private void OnTranscript(object? sender, RoutedEventArgs e) => TranscriptRequested?.Invoke(this, EventArgs.Empty);

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnStop(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TerminalViewViewModel vm)
        {
            try
            {
                _ = await vm.PressStop(CancellationToken.None).ConfigureAwait(true);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or OperationCanceledException)
            {
                // the stop failed after the stopper's own handling: the view model's line says so; an async void must not throw on the UI thread
            }
        }
    }

    private async void OnInterrupt(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TerminalViewViewModel vm)
        {
            try
            {
                _ = await vm.PressInterrupt(CancellationToken.None).ConfigureAwait(true);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or OperationCanceledException)
            {
                // the interrupt failed (a socket that went away): an async void must not throw on the UI thread
            }
        }
    }
#pragma warning restore MA0155

    // The first Stop press asks for some seconds; the view ticks the view model once the window is over so the label goes back.
    private void FollowStopAsk()
    {
        _asking?.StopArmed -= OnStopArmed;
        _asking = DataContext as TerminalViewViewModel;
        _asking?.StopArmed += OnStopArmed;
    }

    private void OnStopArmed(object? sender, EventArgs e) =>
        DispatcherTimer.RunOnce(() => (DataContext as TerminalViewViewModel)?.Tick(), (_asking?.StopWaits ?? TerminalViewViewModel.StopWindow) + TimeSpan.FromMilliseconds(100));
}
