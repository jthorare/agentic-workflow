using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Linear;
using Aw.Sindri.Ui.ViewModels.Queue;

namespace Aw.Sindri.Ui.Views.Linear;

#pragma warning disable MA0182 // why: QueuePage.axaml places it, which the analyzer cannot see
/// <summary>The Work page's Linear view: its buttons call the view model, and "Show more" moves focus to the first new row.</summary>
internal sealed partial class LinearWorkView : UserControl
{
    private LinearWorkViewModel? _subscribed;

    public LinearWorkView()
    {
        InitializeComponent();
        LinearStripGroups.AddHandler(RequestBringIntoViewEvent, OnUpdateInView, handledEventsToo: true);
        LinearStripGroups.ContainerPrepared += (_, e) => SizeGroup(e.Container, e.Index);
        LinearStripGroups.ContainerIndexChanged += (_, e) => SizeGroup(e.Container, e.NewIndex);
        LinearStripHeader.SizeChanged += (_, _) => SizeGroup(LinearStripGroups.ContainerFromIndex(0), 0);
        LinearScroll.PropertyChanged += (_, e) =>
        {
            if (e.Property == ScrollViewer.ViewportProperty)
            {
                SizeGroup(LinearStripGroups.ContainerFromIndex(0), 0);
            }
        };
    }

    // Only the first group sits directly below Mark all seen. DesiredSize includes the header margins.
    private void SizeGroup(Control? container, int index)
    {
        if (container is not null)
        {
            var header = LinearStrip.BorderThickness.Top + LinearStrip.Padding.Top + LinearStripHeader.DesiredSize.Height;
            container.MaxHeight = index == 0 ? Math.Max(0, LinearScroll.Viewport.Height - header) : double.PositiveInfinity;
        }
    }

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

    // The group scroller has already received the request. Forward the group's visible bounds to the page:
    // the row still has its old offset until layout, which can otherwise scroll both headings off the page.
    private void OnUpdateInView(object? sender, RequestBringIntoViewEventArgs e)
    {
        if (e.Source is not Button { DataContext: LinearSinceRowViewModel } row ||
            row.FindAncestorOfType<ScrollViewer>() is not { Parent: Grid group } updates ||
            group.TranslatePoint(default, LinearStrip) is not { } origin)
        {
            return;
        }

        e.Handled = true;
        // Opening an already visible issue must preserve the page position for the return from its sheet.
        if (LinearScroll.Offset.Y > 0 && Fits(row, updates) && Fits(row, LinearScroll))
        {
            return;
        }

        var bottom = origin.Y + group.Bounds.Height;
        var top = bottom > LinearScroll.Viewport.Height ? origin.Y : 0;
        LinearStrip.BringIntoView(new Rect(0, top, LinearStrip.Bounds.Width, bottom - top));
    }

    private static bool Fits(Control row, ScrollViewer viewport) =>
        row.TranslatePoint(default, viewport) is { Y: >= 0 } point && point.Y + row.Bounds.Height <= viewport.Viewport.Height;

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
