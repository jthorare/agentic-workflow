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
    private Control? _held;   // the row that last took the focus
    private string? _heldKey;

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

    // why: a row goes when its issue moves between the list and the card, or a read replaces it; the keyboard focus it held then goes to the issue's row where it is drawn now
    private void Hold(Control row, string key)
    {
        _held?.DetachedFromVisualTree -= OnHeldRowGone;
        (_held, _heldKey) = (row, key);
        row.DetachedFromVisualTree += OnHeldRowGone;
    }

    private void OnHeldRowGone(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is Control gone && _heldKey is { } key)
        {
            Dispatcher.UIThread.Post(() => Refocus(gone, key), DispatcherPriority.Loaded);
        }
    }

    // someone who moved on to another control keeps their place
    private void Refocus(Control gone, string key)
    {
        var now = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        var lost = now is null or TopLevel || (now is Visual visual && TopLevel.GetTopLevel(visual) is null);
        if (lost && ReferenceEquals(_held, gone))
        {
            FocusRow(key);
        }
    }

    // Focus arriving on a row (a click, Tab) selects it, as in the queue.
    private void OnRowFocused(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: { } row } control && KeyOf(row) is { } key)
        {
            Work?.Select(key);
            Hold(control, key);
        }
    }

    private static string? KeyOf(object row) => row switch
    {
        LinearIssueRowViewModel listed => listed.Key,
        LinearSinceRowViewModel changed => changed.Key,
        _ => null,
    };

    // A list row's title button, or the card's row, takes focus as a key press would, so its ring shows.
    private void FocusRow(string key) =>
        this.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(b => b.IsEffectivelyVisible && IsRowButton(b) && b.DataContext is { } row && string.Equals(KeyOf(row), key, StringComparison.Ordinal))
            ?.Focus(NavigationMethod.Tab);

    private static bool IsRowButton(Button button) =>
        string.Equals(button.Name, "LinearRowTitle", StringComparison.Ordinal) || string.Equals(button.Name, "LinearSinceRowOpen", StringComparison.Ordinal);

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

    private void OnShowMore(object? sender, RoutedEventArgs e) => _ = Work?.ShowMore();
}
#pragma warning restore MA0182
