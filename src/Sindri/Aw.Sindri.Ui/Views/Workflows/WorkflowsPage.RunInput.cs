using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Workflows;

namespace Aw.Sindri.Ui.Views.Workflows;

/// <summary>The Workflows page's view, continued: the buttons and keys of the Run now form (issue 6397).</summary>
internal sealed partial class WorkflowsPage
{
    // the form takes the focus when it opens, so typing and Esc work at once
    private void OnRunInputShown(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty && RunInputForm.IsVisible)
        {
            Dispatcher.UIThread.Post(() => _ = (RunInputCard.IsEffectivelyVisible ? (Control)RunInputCard : RunInputJson).Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
        }
    }

    private void OnRunInputCancel(object? sender, RoutedEventArgs e) => CloseRunInput();

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnRunInputStart(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            await page.StartWithInput(CancellationToken.None).ConfigureAwait(true);
        }
    }

#pragma warning restore MA0155

    // why not async: it is added in code, and MA0147 refuses an async void delegate; the start is the button's own
    private void OnRunInputStartKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            e.Handled = true;
            OnRunInputStart(sender, e);
        }
    }

    private void OnRunInputKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseRunInput();
        }
    }

    // Cancel and Esc: the focus goes back to the button that opened the form
    private void CloseRunInput()
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            page.CloseRunInput();
            FocusLater(RunNow);
        }
    }
}
