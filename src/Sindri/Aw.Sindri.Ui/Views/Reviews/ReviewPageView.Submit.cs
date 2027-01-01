using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Views.Reviews;

internal sealed partial class ReviewPageView
{
    private void OnOpenReview(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string verdict } && Page is { } page)
        {
            page.Submit.Open(verdict);
            Dispatcher.UIThread.Post(() => this.FindControl<TextBox>("ReviewSubmitBody")?.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
        }
    }

    private void OnSendReview(object? sender, RoutedEventArgs e) => _ = Page?.Submit.Send(CancellationToken.None);

    private void OnCancelReview(object? sender, RoutedEventArgs e) => Page?.Submit.Close();

    private void OnSubmitKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Page?.Submit.Close();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != KeyModifiers.None)
        {
            _ = Page?.Submit.Send(CancellationToken.None);
            e.Handled = true;
        }
    }
}
