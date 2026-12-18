#pragma warning disable MA0182 // QueuePage hosts LiveWallView in compiled XAML
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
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
    private LiveWallViewModel? _vm;

    public LiveWallView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Bind();
        SizeChanged += (_, e) => _vm?.UpdateViewportWidth(e.NewSize.Width);
        AddHandler(KeyDownEvent, OnWallKeyDown, RoutingStrategies.Tunnel);
        AddHandler(WallPaneCard.ActivatedEvent, OnCardActivated);
        AddHandler(WallPaneCard.ZoomRequestedEvent, OnCardZoomRequested);
    }

    /// <summary>Handles a collision-free Wall chord routed from the shell window or tunnel.</summary>
    internal bool HandleChord(KeyEventArgs e)
    {
        if (_vm is null)
        {
            return false;
        }

        if (e.Source is TextBox && e.Key == Key.Z)
        {
            return false;   // never intercept TextBox Undo/Redo (Cmd+Shift+Z)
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
        }

        _vm = DataContext as LiveWallViewModel;
        if (_vm is not null)
        {
            _vm.BringIntoViewRequested += OnBringIntoView;
            _vm.EscapeFocusRequested += OnEscapeFocus;
            _vm.RestoreFocusRequested += OnRestoreFocus;
            if (Bounds.Width > 0)
            {
                _vm.UpdateViewportWidth(Bounds.Width);
            }
        }
    }

    private void OnWallKeyDown(object? sender, KeyEventArgs e) => _ = HandleChord(e);

    private void OnGridMode(object? sender, RoutedEventArgs e) => _vm?.SetLayoutMode(grid: true);

    private void OnColumnsMode(object? sender, RoutedEventArgs e) => _vm?.SetLayoutMode(grid: false);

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

    private void OnRestoreFocus(object? sender, WallPaneEventArgs e) =>
        FindCard(e.Pane)?.FocusCard();

    private void OnEscapeFocus(object? sender, EventArgs e) =>
        _ = WallGridModeButton.Focus(NavigationMethod.Tab);

    private WallPaneCard? FindCard(WallPaneCardViewModel card) =>
        this.GetVisualDescendants().OfType<WallPaneCard>().FirstOrDefault(c => ReferenceEquals(c.DataContext, card));
}
#pragma warning restore MA0182
