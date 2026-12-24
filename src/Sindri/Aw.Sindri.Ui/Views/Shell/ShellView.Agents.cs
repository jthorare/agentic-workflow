using Avalonia;
using Avalonia.Controls;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Layout;

namespace Aw.Sindri.Ui.Views.Shell;

/// <summary>The Agents page and the window (<see cref="ShellView"/>, continued; U11a): a minimised window does not poll for sessions.</summary>
internal sealed partial class ShellView
{
    private IDisposable? _agentsWindowState;

    // The shell is told at once where the window stands, when it has one; a top level that is no window counts as minimised while the app is away.
    private void ListenAgents(ShellViewModel shell, bool on)
    {
        if (on)
        {
            shell.SetWindowMinimised(_host is Window { WindowState: WindowState.Minimized } || GetValue(AppFront.AwayProperty));
        }
    }

    // The window the view is in, while it is in one: its state and whether it is in front go to the shell (here and in ShellView.Workflows.cs).
    private void WatchWindow(Window? window, bool on)
    {
        _agentsWindowState?.Dispose();
        _agentsWindowState = null;
        window?.PropertyChanged -= OnWindowFront;
        if (on)
        {
            window?.PropertyChanged += OnWindowFront;
            _agentsWindowState = window?.GetObservable(Window.WindowStateProperty).Subscribe(new WindowStateObserver(this));
            Shell?.SetWindowInFront(IsInFront);
        }
    }

    private sealed class WindowStateObserver(ShellView view) : IObserver<WindowState>
    {
        public void OnNext(WindowState value) => view.Shell?.SetWindowMinimised(value == WindowState.Minimized);

        public void OnError(Exception error)
        {
            // The window state never faults.
        }

        public void OnCompleted()
        {
            // Nothing to finish: the subscription ends with the window.
        }
    }
}
