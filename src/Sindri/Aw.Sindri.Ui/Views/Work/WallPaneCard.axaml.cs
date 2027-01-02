#pragma warning disable MA0182 // LiveWallView hosts WallPaneCard in its compiled DataTemplates
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Wall;
using Aw.Sindri.Ui.Views.Agents;
using Aw.Sindri.Ui.Views.Terminal;

namespace Aw.Sindri.Ui.Views.Work;

/// <summary>One live Rex/tmux pane card inside <see cref="LiveWallView"/> (boards spec PR 12).</summary>
internal sealed partial class WallPaneCard : UserControl
{
    internal static readonly RoutedEvent<RoutedEventArgs> ActivatedEvent =
        RoutedEvent.Register<WallPaneCard, RoutedEventArgs>(nameof(Activated), RoutingStrategies.Bubble);

    internal static readonly RoutedEvent<RoutedEventArgs> ZoomRequestedEvent =
        RoutedEvent.Register<WallPaneCard, RoutedEventArgs>(nameof(ZoomRequested), RoutingStrategies.Bubble);

    internal static readonly RoutedEvent<RoutedEventArgs> QuotaRequestedEvent =
        RoutedEvent.Register<WallPaneCard, RoutedEventArgs>("QuotaRequested", RoutingStrategies.Bubble);

    private readonly TerminalTyping _typing;
    private WallPaneCardViewModel? _bound;
    private bool _wasVisible;

    public WallPaneCard()
    {
        InitializeComponent();
        _typing = new TerminalTyping(this, DispatchPaneKey);
        DataContextChanged += (_, _) => Rebind();
        DetachedFromVisualTree += (_, _) => UnsubscribeFrame();
        AttachedToVisualTree += (_, _) => SubscribeFrame();
        LayoutUpdated += (_, _) => ReplayOnVisible();
        AddHandler(PointerPressedEvent, OnCardPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnPaneKeyDown, RoutingStrategies.Tunnel);
        Embedded.FitChanged += (_, e) => _ = _bound?.Fit(e.Columns, e.Rows);
        Embedded.AttentionChanged += (_, e) => ForwardAttention(e.Attention);
        Embedded.WheelScrolled += (_, e) => _ = _bound?.ScrollWheel(e.Lines, e.Column, e.Row);
    }

    internal event EventHandler<RoutedEventArgs>? Activated
    {
        add => AddHandler(ActivatedEvent, value);
        remove => RemoveHandler(ActivatedEvent, value);
    }

    internal event EventHandler<RoutedEventArgs>? ZoomRequested
    {
        add => AddHandler(ZoomRequestedEvent, value);
        remove => RemoveHandler(ZoomRequestedEvent, value);
    }

    /// <summary>The Sindri launch of the card's session, or null.</summary>
    internal string? LaunchId => _bound?.LaunchId;

    /// <summary>Moves keyboard focus to this card's header / container landmark.</summary>
    internal void FocusCard() => _ = PaneCardBorder.Focus(NavigationMethod.Directional);

    /// <summary>Redraws the most recently captured terminal frame immediately (used on zoom/unzoom visibility transitions).</summary>
    internal void ReplayCachedFrame()
    {
        if (IsEffectivelyVisible && _bound?.LastGrid is { } cached)
        {
            Embedded.PaneDrawing.Draw(cached);
        }
    }

    private void Rebind()
    {
        UnsubscribeFrame();
        _bound = DataContext as WallPaneCardViewModel;
        SubscribeFrame();
    }

    private void SubscribeFrame()
    {
        if (_bound is null)
        {
            return;
        }

        _bound.AddFrameSink(OnFrameDrawn);
        if (IsEffectivelyVisible && _bound.LastGrid is { } cached)
        {
            Embedded.PaneDrawing.Draw(cached);
        }
    }

    private void UnsubscribeFrame() => _bound?.RemoveFrameSink(OnFrameDrawn);

    private void ReplayOnVisible()
    {
        var visible = IsEffectivelyVisible;
        if (visible && !_wasVisible && _bound?.LastGrid is { } cached)
        {
            Embedded.PaneDrawing.Draw(cached);
        }

        _wasVisible = visible;
    }

    // A hidden Grid card sharing the same ViewModel as WallZoomedCard must never pause the zoomed pane's live stream.
    private void ForwardAttention(Ui.Terminal.TerminalAttention attention)
    {
        if (_bound is null)
        {
            return;
        }

        if (attention == Ui.Terminal.TerminalAttention.Hidden && _bound.IsZoomed && !IsEffectivelyVisible)
        {
            return;
        }

        _ = _bound.Attend(attention);
    }

    private void OnFrameDrawn(Ui.Terminal.TerminalGrid grid)
    {
        if (IsEffectivelyVisible)
        {
            Embedded.PaneDrawing.Draw(grid);
        }
    }

    private void OnCardPressed(object? sender, PointerPressedEventArgs e) =>
        RaiseEvent(new RoutedEventArgs(ActivatedEvent, this));

    private void OnOpenInRex(object? sender, RoutedEventArgs e)
    {
        if (_bound is not null)
        {
            _ = _bound.OpenInRex(CancellationToken.None);
        }
    }

    private void OnToggleZoom(object? sender, RoutedEventArgs e) =>
        RaiseEvent(new RoutedEventArgs(ZoomRequestedEvent, this));

    private void OnQuotaAlert(object? sender, RoutedEventArgs e) =>
        RaiseEvent(new RoutedEventArgs(QuotaRequestedEvent, this));

    private void OnPaneKeyDown(object? sender, KeyEventArgs e)
    {
        if (_bound is null)
        {
            return;
        }

        var name = TerminalKeyNames.From(e.Key, e.KeyModifiers);
        if (WallKeyRouter.Route(name, OperatingSystem.IsMacOS()).Kind != WallKeyKind.None)
        {
            return;   // let LiveWallView handle collision-free Wall chords (Cmd+1..9, Cmd+Shift+[/], Cmd+Shift+Enter, Cmd+Shift+L, F6)
        }

        switch (_bound.Terminal.Route(name))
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

    private void DispatchPaneKey(string name, string? symbol)
    {
        if (_bound is null)
        {
            return;
        }

        var up = string.Equals(name, "Shift+PageUp", StringComparison.Ordinal);
        if (up || string.Equals(name, "Shift+PageDown", StringComparison.Ordinal))
        {
            _ = _bound.Scroll(up ? 1 : -1);
            return;
        }

        _ = Typed(_bound, name, symbol);
    }

    private Task Typed(WallPaneCardViewModel pane, string name, string? symbol) =>
        TerminalKeyNames.IsPaste(name) || TerminalKeyNames.IsPictureKey(name) ? AttachOrKey(pane, name, symbol) : pane.SendKey(name, symbol);

    // A picture or a file on the clipboard goes to the agent; any other clipboard sends the key on as before.
    private async Task AttachOrKey(WallPaneCardViewModel pane, string name, string? symbol)
    {
        var version = pane.Terminal.TargetVersion;
        if (!await TerminalFiles.TryAttach(pane.Terminal, TopLevel.GetTopLevel(this)?.Clipboard).ConfigureAwait(true) && pane.Terminal.TargetVersion == version)
        {
            _ = await pane.SendKey(name, symbol).ConfigureAwait(true);
        }
    }
}
#pragma warning restore MA0182
