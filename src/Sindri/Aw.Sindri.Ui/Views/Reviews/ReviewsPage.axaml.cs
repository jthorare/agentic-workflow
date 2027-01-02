using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Reviews;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Views.Reviews;

/// <summary>The Reviews page: J and K move the focus to the next and previous PR row.</summary>
internal sealed partial class ReviewsPage : UserControl
{
    public ReviewsPage()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown);
        WatchRepoDrag();
        DataContextChanged += (_, _) => FollowPlace();
    }

    private ReviewsPageViewModel? _followed;

    private void FollowPlace()
    {
        if (_followed is { } old)
        {
            old.PlaceAsked -= OnPlaceAsked;
        }

        _followed = Page;
        if (_followed is { } page)
        {
            page.PlaceAsked += OnPlaceAsked;
        }
    }

    // Posted: the list is not visible yet when the review page closes.
    private void OnPlaceAsked(object? sender, ReviewPlaceEventArgs e) => Dispatcher.UIThread.Post(
        () =>
        {
            var row = this.GetVisualDescendants().OfType<Border>()
                .FirstOrDefault(b => b.Classes.Contains("review-row") && b.DataContext is ReviewRowViewModel r && string.Equals(r.Ref, e.Ref, StringComparison.Ordinal));
            _ = row?.Focus(NavigationMethod.Tab);
            row?.BringIntoView();
        },
        DispatcherPriority.Background);

    private ReviewsPageViewModel? Page => DataContext as ReviewsPageViewModel;

    private void OnSaveLogin(object? sender, RoutedEventArgs e) => _ = Page?.SaveLogin(CancellationToken.None);

    private void OnReconnect(object? sender, RoutedEventArgs e) => Page?.PressReconnect();

    private void OnRetry(object? sender, RoutedEventArgs e) => _ = Page?.Retry(CancellationToken.None);

    private void OnConnect(object? sender, RoutedEventArgs e) => Page?.PressConnect();

    private void OnReadRepo(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ReadPullsOffer offer })
        {
            _ = Page?.PressRead(offer, CancellationToken.None);
        }
    }

    private void OnLoginKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Page is { CanSaveLogin: true } page)
        {
            _ = page.SaveLogin(CancellationToken.None);
            e.Handled = true;
        }
    }

    private void OnOpenLibrary(object? sender, RoutedEventArgs e) => _ = Page?.OpenLibrary(CancellationToken.None);

    // Left-click or assistive-tech invoke on a PR row opens its review page, matching Enter below.
    private void OnRowClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ReviewRowViewModel row } || Page is not { } list)
        {
            return;
        }

        list.OpenRow(row);
        e.Handled = true;
    }

    // Left-button release in the row's outer padding opens the review page without firing on mouse-down or drag-off.
    private void OnRowReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (sender is not Border { DataContext: ReviewRowViewModel row } control
            || !RowRelease.Opens(control, e)
            || Page is not { } list)
        {
            return;
        }

        list.OpenRow(row);
        e.Handled = true;
    }

    // Enter on a PR row opens its review page.
    private bool OpenRowOnEnter(KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || e.Source is not Border { DataContext: ReviewRowViewModel row } || Page is not { } list)
        {
            return false;
        }

        list.OpenRow(row);
        e.Handled = true;
        return true;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (OpenRowOnEnter(e))
        {
            return;
        }

        if (e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.J or Key.K) || e.Source is TextBox)
        {
            return;
        }

        var rows = this.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("review-row") && b.IsEffectivelyVisible).ToList();
        if (rows.Count == 0)
        {
            return;
        }

        var at = rows.FindIndex(r => r.IsKeyboardFocusWithin);
        var next = e.Key == Key.J ? Math.Min(at + 1, rows.Count - 1) : Math.Max(at - 1, 0);
        _ = rows[next].Focus(NavigationMethod.Tab);
        e.Handled = true;
    }
}
