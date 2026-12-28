using Avalonia;
using Avalonia.Controls;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Layout;

namespace Aw.Sindri.Ui.Views.Shell;

/// <summary>The run page and the window (<see cref="ShellView"/>, continued; #5368): a run that ends while the window is hidden, minimised or behind another is not seen yet.</summary>
internal sealed partial class ShellView
{
    private void ListenWorkflows(ShellViewModel shell, bool on)
    {
        if (on)
        {
            shell.SetWindowInFront(IsInFront);
        }
    }

    // A window is in front while it is shown, active and not minimised. A top level that is no window (a phone's one view) is in front while it holds the view.
    private bool IsInFront => _host is Window window ? window.IsVisible && window.IsActive && window.WindowState != WindowState.Minimized : _host is not null && !GetValue(AppFront.AwayProperty);

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == AppFront.AwayProperty)
        {
            Shell?.SetWindowMinimised(change.GetNewValue<bool>());
            Shell?.SetWindowInFront(IsInFront);
        }
    }

    private void OnWindowFront(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty || e.Property == WindowBase.IsActiveProperty || e.Property == Window.WindowStateProperty)
        {
            Shell?.SetWindowInFront(IsInFront);
        }
    }
}
