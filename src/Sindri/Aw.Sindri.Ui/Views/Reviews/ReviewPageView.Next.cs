using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Aw.Sindri.Ui.Views.Reviews;

/// <summary>"Next pull request" and its key "]" (<see cref="ReviewPageView"/>, continued; issue 2980).</summary>
internal sealed partial class ReviewPageView
{
    private bool PressNextKey(KeyEventArgs e)
    {
        if (e.Key != Key.OemCloseBrackets || e.KeyModifiers != KeyModifiers.None || e.Source is TextBox)
        {
            return false;
        }

        e.Handled = GoToNext();
        return true;
    }

    private void OnNext(object? sender, RoutedEventArgs e) => _ = GoToNext();

    // The title takes the focus, so the next "]" still reaches the page while it loads.
    private bool GoToNext()
    {
        if (Page is not { } page || !page.PressNext())
        {
            return false;
        }

        _ = this.FindControl<Control>("ReviewTitle")?.Focus(NavigationMethod.Tab);
        return true;
    }
}
