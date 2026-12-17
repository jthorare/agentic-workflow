using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Linear;
using Aw.Sindri.Ui.ViewModels.Queue;

namespace Aw.Sindri.Ui.Views.Linear;

#pragma warning disable MA0182 // why: QueuePage.axaml places it, which the analyzer cannot see
/// <summary>The Work page's Linear view: its buttons call the view model, and "Show more" moves focus to the first new row.</summary>
internal sealed partial class LinearWorkView : UserControl
{
    private readonly TranslateTransform _stripOffset = new();
    private LinearWorkViewModel? _subscribed;

    public LinearWorkView()
    {
        InitializeComponent();
        LinearStripGroups.AddHandler(RequestBringIntoViewEvent, OnUpdateInView, handledEventsToo: true);
        LinearStripTop.RenderTransform = _stripOffset;
        LinearStripGroups.ContainerPrepared += (_, e) => e.Container.MaxHeight = GroupHeight;
        LinearStripTop.SizeChanged += (_, _) => SizeGroups();
        LinearStrip.SizeChanged += (_, _) => PinStripTop();
        LinearScroll.PropertyChanged += (_, e) =>
        {
            if (e.Property == ScrollViewer.ViewportProperty)
            {
                SizeGroups();
            }
            else if (e.Property == ScrollViewer.OffsetProperty)
            {
                PinStripTop();
            }
        };
    }

    // The action and any refresh error share the same space above every group.
    private double GroupHeight => Math.Max(0, LinearScroll.Viewport.Height - LinearStripTop.Bounds.Height);

    private void SizeGroups()
    {
        foreach (var container in LinearStripGroups.GetRealizedContainers())
        {
            container.MaxHeight = GroupHeight;
        }

        PinStripTop();
    }

    // The card starts at the top of the page. Its header leaves with it before the issue list.
    private void PinStripTop() =>
        _stripOffset.Y = Math.Clamp(LinearScroll.Offset.Y, 0, Math.Max(0, LinearStrip.Bounds.Height - LinearStripTop.Bounds.Height));

    private LinearWorkViewModel? Work => DataContext as LinearWorkViewModel;

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != DataContextProperty)
        {
            return;
        }

        _subscribed?.FocusRequested -= OnFocusRequested;
        _subscribed?.FilterFocusRequested -= OnFilterFocusRequested;
        _subscribed = Work;
        _subscribed?.FocusRequested += OnFocusRequested;
        _subscribed?.FilterFocusRequested += OnFilterFocusRequested;
    }

    private void OnFocusRequested(object? sender, FocusRequestedEventArgs e) =>
        Dispatcher.UIThread.Post(() => FocusRow(e.ItemId), DispatcherPriority.Loaded);

    // `/`: the first filter takes focus.
    private void OnFilterFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => LinearFilterBar.GetVisualDescendants().OfType<ComboBox>().FirstOrDefault()?.Focus(NavigationMethod.Tab), DispatcherPriority.Input);

    // Focus arriving on a row (a click, Tab) selects it, as in the queue.
    private void OnRowFocused(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: LinearIssueRowViewModel row })
        {
            Work?.Select(row.Key);
        }
    }

    // The row's title button takes focus: it is the row's first control.
    private void FocusRow(string key) =>
        this.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(b => string.Equals(b.Name, "LinearRowTitle", StringComparison.Ordinal) && b.DataContext is LinearIssueRowViewModel row && string.Equals(row.Key, key, StringComparison.Ordinal))
            ?.Focus();

    // The inner scroller has already received the request. Reveal the group below the pinned header
    // without returning to the top of the card when focus moves to a later group.
    private void OnUpdateInView(object? sender, RequestBringIntoViewEventArgs e)
    {
        if (e.Source is not Button button ||
            button.GetVisualAncestors().OfType<Grid>().FirstOrDefault(g => g.Name == "LinearUpdateGroup") is not { } group ||
            group.TranslatePoint(default, LinearStrip) is not { } origin)
        {
            return;
        }

        e.Handled = true;
        var top = origin.Y;
        var bottom = top + group.Bounds.Height;
        // After a manual page scroll, preserve the position of an already visible row. Its layout
        // still uses the old inner offset, so clamp the target to the group's viewport.
        if (LinearScroll.Offset.Y >= top && button.DataContext is LinearSinceRowViewModel &&
            button.TranslatePoint(default, LinearStrip) is { } row &&
            button.FindAncestorOfType<ScrollViewer>()?.TranslatePoint(default, LinearStrip) is { } viewport)
        {
            top = Math.Clamp(row.Y, viewport.Y, Math.Max(viewport.Y, bottom - button.Bounds.Height));
        }

        top -= LinearStripTop.Bounds.Height;
        LinearStrip.BringIntoView(new Rect(0, top, LinearStrip.Bounds.Width, bottom - top));
    }

    private void OnToggleGroup(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: LinearSinceGroupViewModel group })
        {
            group.Toggle();
        }
    }

    // The fold button flips itself on a click and the view model flips with it, so the two always agree.
    private void OnToggleStrip(object? sender, RoutedEventArgs e) => _ = Work?.ToggleStrip();

    private void OnMarkAllSeen(object? sender, RoutedEventArgs e) => _ = Work?.MarkAllSeen();

    private void OnReconnect(object? sender, RoutedEventArgs e) => Work?.Reconnect();

    private void OnRetryStrip(object? sender, RoutedEventArgs e) => _ = Work?.RetryStrip();

    private void OnOpenStripRow(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: LinearSinceRowViewModel row })
        {
            Work?.RequestIssue(row.Key);
        }
    }

    private void OnOpenIssue(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: LinearIssueRowViewModel row })
        {
            Work?.RequestIssue(row.Key);
        }
    }

    private void OnConnect(object? sender, RoutedEventArgs e) => Work?.RequestConnect();

    private void OnClearFilters(object? sender, RoutedEventArgs e) => Work?.ClearFilters();

    private void OnShowMore(object? sender, RoutedEventArgs e) => _ = Work?.ShowMore();
}
#pragma warning restore MA0182
