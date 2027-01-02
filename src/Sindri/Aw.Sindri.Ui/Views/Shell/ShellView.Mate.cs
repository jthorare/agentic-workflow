using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Mate;
using Aw.Sindri.Ui.Views.Mate;

namespace Aw.Sindri.Ui.Views.Shell;

/// <summary>The shell's Centralized Mate drawer (<see cref="ShellView"/>, continued; Boards PR 8): focus goes into the drawer when it opens and back to the page when it closes.</summary>
internal sealed partial class ShellView
{
    private IInputElement? _beforeMate;
    private bool _mateEntry;

    // On the first settle after the drawer opened, focus always moves in; later, only when focus is already in the drawer or on a control that went away (a clicked page keeps it).
    private void FocusMate()
    {
        if (Built<MateDrawer>("MateDrawer") is not { } drawer)
        {
            return;
        }

        var focused = FocusManager?.GetFocusedElement();
        if (_mateEntry || drawer.HoldsFocus(focused))
        {
            drawer.FocusEntry();
        }

        _mateEntry = _mateEntry && Shell?.Mate.IsBusy == true;
    }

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
        if (sender is not MateDrawerViewModel mate)
        {
            return;
        }

        // The read that opens the drawer answers after it showed, and a Start swaps the status card for the terminal: focus goes to the card or the Start button once the state settles.
        if (string.Equals(e.PropertyName, nameof(MateDrawerViewModel.IsBusy), StringComparison.Ordinal) && !mate.IsBusy && mate.IsOpen)
        {
            Dispatcher.UIThread.Post(FocusMate, DispatcherPriority.Loaded);
            return;
        }

        if (!string.Equals(e.PropertyName, nameof(MateDrawerViewModel.IsOpen), StringComparison.Ordinal))
        {
            return;
        }

        if (mate.IsOpen)
        {
            _beforeMate = FocusManager?.GetFocusedElement();   // before Fit: a sheet that starts to cover the page disables it, and focus leaves
            _mateEntry = true;
            Fit(Bounds.Width);
            Dispatcher.UIThread.Post(FocusMate, DispatcherPriority.Loaded);
            return;
        }

        Fit(Bounds.Width);
        var back = _beforeMate as Control;
        _beforeMate = null;
        Dispatcher.UIThread.Post(() => _ = (back is { IsEffectivelyVisible: true } ? back : this.Get<Control>("Page")).Focus(), DispatcherPriority.Loaded);
    }
}
