using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.ViewModels.Queue;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Views.Shell;

/// <summary>The workflow runs in Home's Running panel (<see cref="HomePage"/>, continued; #6180): a click anywhere on a row, Enter or Space opens the run.</summary>
internal sealed partial class HomePage
{
    private void OnOpenRun(object? sender, RoutedEventArgs e) => OpenRun(sender);

    private void OnRunRowKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            OpenRun(sender);
        }
    }

    private void OnRunRowReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (sender is Control row && RowRelease.Opens(row, e))
        {
            e.Handled = true;
            OpenRun(sender);
        }
    }

    private void OpenRun(object? sender)
    {
        if (sender is Control { DataContext: HomeRunViewModel run } && DataContext is ShellViewModel shell && DeepLink.TryParse("workflow-run/" + run.Run, out var link))
        {
            shell.Navigate(link);
        }
    }
}
