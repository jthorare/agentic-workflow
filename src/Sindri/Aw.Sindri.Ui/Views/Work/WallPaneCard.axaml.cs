#pragma warning disable MA0182 // LiveWallView hosts WallPaneCard in its compiled DataTemplates
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Wall;
using Aw.Sindri.Ui.Views.Agents;

namespace Aw.Sindri.Ui.Views.Work;

/// <summary>One live Rex/tmux pane card inside <see cref="LiveWallView"/> (boards spec PR 12).</summary>
internal sealed partial class WallPaneCard : UserControl
{
    internal static readonly RoutedEvent<RoutedEventArgs> ActivatedEvent =
        RoutedEvent.Register<WallPaneCard, RoutedEventArgs>(nameof(Activated), RoutingStrategies.Bubble);

    internal static readonly RoutedEvent<RoutedEventArgs> ZoomRequestedEvent =
        RoutedEvent.Register<WallPaneCard, RoutedEventArgs>(nameof(ZoomRequested), RoutingStrategies.Bubble);

    private WallPaneCardViewModel? _bound;

    public WallPaneCard()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Rebind();
        DetachedFromVisualTree += (_, _) => UnsubscribeFrame();
        AttachedToVisualTree += (_, _) => SubscribeFrame();
        AddHandler(PointerPressedEvent, OnCardPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnPaneKeyDown, RoutingStrategies.Tunnel);
        Embedded.FitChanged += (_, e) => _ = _bound?.Fit(e.Columns, e.Rows);
        Embedded.AttentionChanged += (_, e) => _ = _bound?.Attend(e.Attention);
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

    /// <summary>Moves keyboard focus to this card's header / container landmark.</summary>
    internal void FocusCard() => _ = PaneCardBorder.Focus(NavigationMethod.Directional);

    private void Rebind()
    {
        UnsubscribeFrame();
        _bound = DataContext as WallPaneCardViewModel;
        SubscribeFrame();
    }

    private void SubscribeFrame() => _bound?.AddFrameSink(OnFrameDrawn);

    private void UnsubscribeFrame() => _bound?.RemoveFrameSink(OnFrameDrawn);

    private void OnFrameDrawn(Aw.Sindri.Ui.Terminal.TerminalGrid grid)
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
                e.Handled = true;
                DispatchPaneKey(name, e.KeySymbol);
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

        if (string.Equals(name, "Shift+PageUp", StringComparison.Ordinal))
        {
            _ = _bound.Scroll(1);
        }
        else if (string.Equals(name, "Shift+PageDown", StringComparison.Ordinal))
        {
            _ = _bound.Scroll(-1);
        }
        else
        {
            _ = _bound.SendKey(name, symbol);
        }
    }
}
#pragma warning restore MA0182
