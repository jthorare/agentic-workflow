using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Views.Reviews;

/// <summary>The search field and the saved searches (<see cref="ReviewsPage"/>, continued; issue 2980): "/" goes to the field, Enter opens a pasted link, Esc clears.</summary>
internal sealed partial class ReviewsPage
{
    private bool GoToSearch(KeyEventArgs e)
    {
        if (e.Key is not (Key.Oem2 or Key.Divide) || e.KeyModifiers != KeyModifiers.None || e.Source is TextBox || this.FindControl<TextBox>("ReviewsSearch") is not { IsEffectivelyVisible: true } box)
        {
            return false;
        }

        _ = box.Focus(NavigationMethod.Tab);
        e.Handled = true;
        return true;
    }

    private void OnSearchKey(object? sender, KeyEventArgs e)
    {
        if (Page is not { } page)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = page.SubmitSearch();
        }
        else if (e.Key == Key.Escape && page.SearchText.Length > 0)
        {
            page.SearchText = string.Empty;
            e.Handled = true;
        }
    }

    private void OnSaveSearch(object? sender, RoutedEventArgs e) => _ = Page?.SaveSearch();

    private void OnSearchEntry(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ReviewSearchViewModel search } && Page is { } page)
        {
            page.SearchText = search.Query;
        }
    }

    private void OnRemoveSearch(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ReviewSearchViewModel search } && Page is { } page)
        {
            _ = page.RemoveSearch(search);
        }
    }
}
