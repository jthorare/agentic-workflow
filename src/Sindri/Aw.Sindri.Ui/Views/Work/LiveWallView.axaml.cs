#pragma warning disable MA0182 // QueuePage hosts LiveWallView in compiled XAML
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Wall;
using Aw.Sindri.Ui.Views.Agents;

namespace Aw.Sindri.Ui.Views.Work;

/// <summary>
/// Work -&gt; Wall multi-pane live Rex/tmux view (boards spec PR 12):
/// supports `Grid (2x4)` and `Columns` modes, collision-free Wall chords on tunnel, `BringIntoView()` on slot jumps,
/// and focus restoration on unzoom and PTY escape.
/// </summary>
internal sealed partial class LiveWallView : UserControl
{
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private LiveWallViewModel? _vm;

    public LiveWallView()
    {
        InitializeComponent();
        _tick.Tick += (_, _) => _vm?.TickTerminals();
        AttachedToVisualTree += (_, _) => _tick.Start();
        DetachedFromVisualTree += (_, _) => _tick.Stop();
        DataContextChanged += (_, _) => Bind();
        SizeChanged += (_, e) => _vm?.UpdateViewportWidth(e.NewSize.Width);
        WallGridScroll.SizeChanged += (_, e) => _vm?.UpdateViewportHeight(e.NewSize.Height);
        AddHandler(KeyDownEvent, OnWallKeyDown, RoutingStrategies.Tunnel);
        AddHandler(WallPaneCard.ActivatedEvent, OnCardActivated);
        AddHandler(WallPaneCard.ZoomRequestedEvent, OnCardZoomRequested);
    }

    /// <summary>Handles a collision-free Wall chord routed from the shell window or tunnel.</summary>
    internal bool HandleChord(KeyEventArgs e)
    {
        if (e.Handled || _vm is null)
        {
            return false;
        }

        if (e.Source is TextBox && e.Key == Key.Z)
        {
            return false;   // never intercept TextBox Undo/Redo (Cmd+Shift+Z)
        }

        if (e.Key == Key.F6 && (e.Source is not Avalonia.Visual visual || visual.FindAncestorOfType<WallPaneCard>(includeSelf: true) is null))
        {
            return false;   // only escape PTY focus with F6/Shift+F6 when focus is inside a pane card; keep shell region cycling working outside
        }

        var name = TerminalKeyNames.From(e.Key, e.KeyModifiers);
        if (!_vm.HandleChord(name))
        {
            return false;
        }

        e.Handled = true;
        return true;
    }

    private void Bind()
    {
        if (_vm is not null)
        {
            _vm.BringIntoViewRequested -= OnBringIntoView;
            _vm.EscapeFocusRequested -= OnEscapeFocus;
            _vm.RestoreFocusRequested -= OnRestoreFocus;
            _vm.ZoomedFocusRequested -= OnZoomedFocus;
        }

        _vm = DataContext as LiveWallViewModel;
        if (_vm is not null)
        {
            _vm.BringIntoViewRequested += OnBringIntoView;
            _vm.EscapeFocusRequested += OnEscapeFocus;
            _vm.RestoreFocusRequested += OnRestoreFocus;
            _vm.ZoomedFocusRequested += OnZoomedFocus;
            if (Bounds.Width > 0)
            {
                _vm.UpdateViewportWidth(Bounds.Width);
            }

            if (WallGridScroll.Bounds.Height > 0)
            {
                _vm.UpdateViewportHeight(WallGridScroll.Bounds.Height);
            }
        }
    }

    private void OnWallKeyDown(object? sender, KeyEventArgs e) => _ = HandleChord(e);

    private void OnGridMode(object? sender, RoutedEventArgs e) => _vm?.SetLayoutMode(grid: true);

    private void OnColumnsMode(object? sender, RoutedEventArgs e) => _vm?.SetLayoutMode(grid: false);

    private void OnShrinkPanes(object? sender, RoutedEventArgs e) => _vm?.AdjustPaneSize(larger: false);

    private void OnGrowPanes(object? sender, RoutedEventArgs e) => _vm?.AdjustPaneSize(larger: true);

    private void OnSortNow(object? sender, RoutedEventArgs e) => _vm?.SortNow();

    private void OnClearFilter(object? sender, RoutedEventArgs e) => _vm?.ClearFilters();

    private void OnUnzoom(object? sender, RoutedEventArgs e) => _ = _vm?.ToggleZoom();

    private void OnSyncRex(object? sender, RoutedEventArgs e) => _ = _vm?.SyncToRex();

    private void OnCardActivated(object? sender, RoutedEventArgs e)
    {
        if (e.Source is WallPaneCard { DataContext: WallPaneCardViewModel card })
        {
            _vm?.Activate(card, bringIntoView: false);
        }
    }

    private void OnCardZoomRequested(object? sender, RoutedEventArgs e)
    {
        if (e.Source is WallPaneCard { DataContext: WallPaneCardViewModel card } && _vm is not null)
        {
            _vm.Activate(card, bringIntoView: false);
            _ = _vm.ToggleZoom();
        }
    }

    private void OnBringIntoView(object? sender, WallPaneEventArgs e)
    {
        var control = FindCard(e.Pane);
        control?.BringIntoView();
        control?.FocusCard();
    }

    private void OnZoomedFocus(object? sender, WallPaneEventArgs e) =>
        Dispatcher.UIThread.Post(WallZoomedCard.FocusCard, DispatcherPriority.Loaded);

    private void OnRestoreFocus(object? sender, WallPaneEventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            foreach (var card in WallGridItems.GetVisualDescendants().OfType<WallPaneCard>())
            {
                card.ReplayCachedFrame();
            }

            FindCard(e.Pane)?.FocusCard();
        }, DispatcherPriority.Loaded);

    private void OnEscapeFocus(object? sender, EventArgs e) =>
        _ = WallGridModeButton.Focus(NavigationMethod.Tab);

    private WallPaneCard? FindCard(WallPaneCardViewModel card) =>
        this.GetVisualDescendants().OfType<WallPaneCard>().FirstOrDefault(c => c.IsEffectivelyVisible && ReferenceEquals(c.DataContext, card))
        ?? this.GetVisualDescendants().OfType<WallPaneCard>().FirstOrDefault(c => ReferenceEquals(c.DataContext, card));
}
#pragma warning restore MA0182
