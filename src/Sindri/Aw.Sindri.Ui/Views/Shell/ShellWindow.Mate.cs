using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Mate;
using Aw.Sindri.Ui.Views.Mate;

namespace Aw.Sindri.Ui.Views.Shell;

/// <summary>The shell window's Centralized Mate drawer (<see cref="ShellWindow"/>, continued; Boards PR 8): focus goes into the drawer when it opens and back to the page when it closes.</summary>
internal sealed partial class ShellWindow
{
    private IInputElement? _beforeMate;

    private void ListenMate(ViewModels.Shell.ShellViewModel shell, bool on)
    {
        if (on)
        {
            shell.Mate.PropertyChanged += OnMateChanged;
        }
        else
        {
            shell.Mate.PropertyChanged -= OnMateChanged;
        }
    }

    private void OnMateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!string.Equals(e.PropertyName, nameof(MateDrawerViewModel.IsOpen), StringComparison.Ordinal) || sender is not MateDrawerViewModel mate)
        {
            return;
        }

        if (mate.IsOpen)
        {
            _beforeMate = FocusManager?.GetFocusedElement();
            Dispatcher.UIThread.Post(() => Built<MateDrawer>("MateDrawer")?.FocusTerminal(), DispatcherPriority.Loaded);
            return;
        }

        var back = _beforeMate as Control;
        _beforeMate = null;
        Dispatcher.UIThread.Post(() => _ = (back is { IsEffectivelyVisible: true } ? back : this.Get<Control>("Page")).Focus(), DispatcherPriority.Loaded);
    }
}
