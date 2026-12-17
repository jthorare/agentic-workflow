using Avalonia;
using Avalonia.Controls;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Views.Shell;

/// <summary>The run page and the window (<see cref="ShellWindow"/>, continued; #5368): a run that ends while the window is hidden, minimised or behind another is not seen yet.</summary>
internal sealed partial class ShellWindow
{
    private void ListenWorkflows(ShellViewModel shell, bool on)
    {
        PropertyChanged -= OnWindowFront;
        if (on)
        {
            PropertyChanged += OnWindowFront;
            shell.SetWindowInFront(IsInFront);
        }
    }

    private bool IsInFront => IsVisible && IsActive && WindowState != WindowState.Minimized;

    private void OnWindowFront(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty || e.Property == IsActiveProperty || e.Property == WindowStateProperty)
        {
            (DataContext as ShellViewModel)?.SetWindowInFront(IsInFront);
        }
    }
}
