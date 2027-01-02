using System.ComponentModel;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.NeedsYou;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Work;

namespace Aw.Sindri.Ui.Views.Shell;

/// <summary>Focus and Esc of the daily budget's sheet (<see cref="ShellView"/>, continued; issue 5696).</summary>
internal sealed partial class ShellView
{
    private IInputElement? _beforeExtraUsage;   // what had the keyboard when the sheet came: it gets it back

    private void ListenExtraUsage(ShellViewModel shell, bool on)
    {
        if (on)
        {
            shell.ExtraUsage.PropertyChanged += OnExtraUsageChanged;
            shell.ExtraUsage.FocusRequested += OnExtraUsageFocus;
            shell.ExtraUsage.Moved += OnExtraUsageMoved;
            AddHandler(WallPaneCard.QuotaRequestedEvent, OnQuotaChip);
        }
        else
        {
            shell.ExtraUsage.PropertyChanged -= OnExtraUsageChanged;
            shell.ExtraUsage.FocusRequested -= OnExtraUsageFocus;
            shell.ExtraUsage.Moved -= OnExtraUsageMoved;
            RemoveHandler(WallPaneCard.QuotaRequestedEvent, OnQuotaChip);
        }
    }

    private void OnQuotaChip(object? sender, RoutedEventArgs e)
    {
        if (e.Source is WallPaneCard { LaunchId: { } launch })
        {
            NoteFocusBeforeExtraUsage();
            Shell?.NewAgent.Close();   // both keep what was typed or shown, and the press asked for this sheet
            Shell?.CloseSheet();
            Shell?.ExtraUsage.Open(launch);
        }
    }

    private void OnExtraUsageFocus(object? sender, EventArgs e) => Dispatcher.UIThread.Post(ExtraUsageSheetView.FocusFirst, DispatcherPriority.Loaded);

    private void OnExtraUsageMoved(object? sender, EventArgs e)
    {
        if (ExtraUsageSheet.IsKeyboardFocusWithin)
        {
            ExtraUsageSheetView.FocusFirst();   // at once: a posted focus could let one more key through
        }
    }

    private void OnExtraUsageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!string.Equals(e.PropertyName, nameof(ExtraUsageSheetViewModel.IsShown), StringComparison.Ordinal) || Shell is not { } shell)
        {
            return;
        }

        if (shell.ExtraUsage.IsShown)
        {
            NoteFocusBeforeExtraUsage();
            return;
        }

        var before = _beforeExtraUsage;
        _beforeExtraUsage = null;
        Dispatcher.UIThread.Post(() => LeaveExtraUsage(before), DispatcherPriority.Loaded);
    }

    private void NoteFocusBeforeExtraUsage()
    {
        if (FocusManager?.GetFocusedElement() is { } focused && !ExtraUsageSheet.IsKeyboardFocusWithin)
        {
            _beforeExtraUsage = focused;
        }
    }

    // Only a keyboard that was in the sheet moves: one the person already put elsewhere stays there.
    private void LeaveExtraUsage(IInputElement? before)
    {
        if (FocusManager?.GetFocusedElement() is InputElement { IsEffectivelyVisible: true } elsewhere && !ExtraUsageSheet.IsVisualAncestorOf(elsewhere))
        {
            return;
        }

        if (before is not InputElement { IsEffectivelyVisible: true } control || !control.Focus(RestMethod()))
        {
            KeepFocus();
        }
    }

    private static bool EscapeExtraUsage(ShellViewModel shell)
    {
        if (!shell.ExtraUsage.IsShown)
        {
            return false;
        }

        shell.ExtraUsage.Close();
        return true;
    }
}
