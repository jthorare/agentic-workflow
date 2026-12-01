using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Views.Reviews;

/// <summary>The Reviews page: J and K move the focus to the next and previous PR row.</summary>
internal sealed partial class ReviewsPage : UserControl
{
    public ReviewsPage()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown);
        AddHandler(ReviewRowFrame.InvokedEvent, OnRowInvoked);
    }

    private ReviewsPageViewModel? Page => DataContext as ReviewsPageViewModel;

    private void OnRowInvoked(object? sender, RoutedEventArgs e)
    {
        if (e.Source is ReviewRowFrame { DataContext: ReviewRowViewModel row })
        {
            Page?.OpenRow(row);
        }
    }

    private void OnSaveLogin(object? sender, RoutedEventArgs e) => _ = Page?.SaveLogin(CancellationToken.None);

    private void OnConnect(object? sender, RoutedEventArgs e) => Page?.PressConnect();

    private void OnLoginKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Page is { CanSaveLogin: true } page)
        {
            _ = page.SaveLogin(CancellationToken.None);
            e.Handled = true;
        }
    }

    private void OnOpenLibrary(object? sender, RoutedEventArgs e) => _ = Page?.OpenLibrary(CancellationToken.None);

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

        e.Handled = MoveRow(e.Key == Key.J ? 1 : -1);
    }

    /// <summary>Moves the row focus one PR down (+1) or up (-1); from outside the rows (focus still on the nav tab) J lands on the first PR.</summary>
    /// <param name="delta">+1 for the next PR, -1 for the previous.</param>
    /// <returns>True when a row took the focus.</returns>
    internal bool MoveRow(int delta)
    {
        var rows = this.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("review-row") && b.IsEffectivelyVisible).ToList();
        if (rows.Count == 0)
        {
            return false;
        }

        var at = rows.FindIndex(r => r.IsKeyboardFocusWithin);
        var next = delta > 0 ? Math.Min(at + 1, rows.Count - 1) : Math.Max(at - 1, 0);
        return rows[next].Focus(NavigationMethod.Tab);
    }
}
