using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Linear;
using Aw.Sindri.Ui.ViewModels.Queue;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Views.Linear;

#pragma warning disable MA0182 // why: QueuePage.axaml places it, which the analyzer cannot see
/// <summary>The Work page's Linear view: its buttons call the view model, and "Show more" moves focus to the first new row.</summary>
internal sealed partial class LinearWorkView : UserControl
{
    private readonly TranslateTransform _stripOffset = new();
    private LinearWorkViewModel? _subscribed;
    private bool _retryHeld;   // Retry had the focus when it was pressed and its line has not gone yet
    private TopLevel? _top;

    public LinearWorkView()
    {
        InitializeComponent();
        LinearStripGroups.AddHandler(RequestBringIntoViewEvent, OnUpdateInView, handledEventsToo: true);
        LinearStripGroups.AddHandler(KeyDownEvent, (_, e) => _ = RowKeys.HandleVisible(LinearStripGroups, e, static c => c is Button && string.Equals(c.Name, "LinearSinceRowOpen", StringComparison.Ordinal)), RoutingStrategies.Tunnel);
        LinearGroups.AddHandler(KeyDownEvent, (_, e) => _ = RowKeys.HandleVisible(LinearGroups, e, static c => c is Border && string.Equals(c.Name, "LinearRowFrame", StringComparison.Ordinal)), RoutingStrategies.Tunnel);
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
        _subscribed?.PropertyChanged -= OnWorkChanged;
        _retryHeld = false;
        _subscribed = Work;
        _subscribed?.FocusRequested += OnFocusRequested;
        _subscribed?.FilterFocusRequested += OnFilterFocusRequested;
        _subscribed?.PropertyChanged += OnWorkChanged;
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        _top?.AddHandler(GotFocusEvent, OnFocusMoved, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _top?.RemoveHandler(GotFocusEvent, OnFocusMoved);
        (_top, _owed) = (null, null);
        base.OnDetachedFromVisualTree(e);
    }

    private void OnFocusRequested(object? sender, FocusRequestedEventArgs e) =>
        Dispatcher.UIThread.Post(() => FocusRow(e.ItemId, NavigationMethod.Tab, e.KeepPlace), DispatcherPriority.Loaded);

    // `/`: the first filter takes focus.
    private void OnFilterFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => LinearFilterBar.GetVisualDescendants().OfType<ComboBox>().FirstOrDefault()?.Focus(NavigationMethod.Tab), DispatcherPriority.Input);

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
        // When the group heading has already scrolled away, anchor the inner viewport instead.
        // Its position stays stable across sheet resizes even if a row wraps at the new width.
        if (button.DataContext is LinearSinceRowViewModel &&
            button.FindAncestorOfType<ScrollViewer>()?.TranslatePoint(default, LinearStrip) is { } viewport &&
            LinearScroll.Offset.Y + LinearStripTop.Bounds.Height >= viewport.Y)
        {
            top = viewport.Y;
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

    private void OnShowMore(object? sender, RoutedEventArgs e) => _ = ShowMore();

    private void OnRetryList(object? sender, RoutedEventArgs e)
    {
        if (Work is { } work)
        {
            _retryHeld = LinearReadRetry.IsFocused;
            _ = work.RetryStrip();
        }
    }

    // A slow read ends after the person may have gone elsewhere: focus moves only while it is still on what they pressed, or nowhere.
    private bool Stayed(Control pressed) =>
        TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not { } focused || ReferenceEquals(focused, pressed);

    // A failed "Show more" says why at the top of the page: focus on the line's Retry brings it into view (#5259).
    private async Task ShowMore()
    {
        if (Work is not { } work)
        {
            return;
        }

        var rows = Shown(work);
        await work.ShowMore(() => Stayed(LinearShowMore)).ConfigureAwait(true);
        if (work.ShowsReadProblem && Shown(work) == rows && Stayed(LinearShowMore))
        {
            Dispatcher.UIThread.Post(() => LinearReadRetry.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
        }
    }

    // A Retry that works takes its own button away, whichever read ends up doing it: its own, or a newer one that overtook it.
    private void OnWorkChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_retryHeld && string.Equals(e.PropertyName, nameof(LinearWorkViewModel.ShowsReadProblem), StringComparison.Ordinal) && Work is { ShowsReadProblem: false })
        {
            _retryHeld = false;
            Dispatcher.UIThread.Post(AfterRetry, DispatcherPriority.Loaded);
        }
    }

    // The focus Retry held goes to the first row, or to the first filter when there is no row.
    private void AfterRetry()
    {
        if (Work is not { } work || !Stayed(LinearReadRetry))
        {
            return;
        }

        if (work.Mine.Rows.Concat(work.Teams.Rows).FirstOrDefault() is { } first)
        {
            FocusRow(first.Key, NavigationMethod.Tab, keepPlace: false);
        }
        else
        {
            OnFilterFocusRequested(this, EventArgs.Empty);
        }
    }

    private static int Shown(LinearWorkViewModel work) => work.Mine.Rows.Count + work.Teams.Rows.Count;
}
#pragma warning restore MA0182
