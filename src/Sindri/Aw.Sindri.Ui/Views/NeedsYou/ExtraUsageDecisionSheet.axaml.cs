using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Contracts.Quota;
using Aw.Sindri.Ui.ViewModels.NeedsYou;

namespace Aw.Sindri.Ui.Views.NeedsYou;

/// <summary>The sheet for an agent at the daily budget (issue 5696).</summary>
internal sealed partial class ExtraUsageDecisionSheet : UserControl
{
    public ExtraUsageDecisionSheet()
    {
        InitializeComponent();
    }

    /// <summary>Puts the keyboard on Pause, the answer that spends nothing.</summary>
    internal void FocusFirst() => _ = ExtraUsagePause.Focus(NavigationMethod.Tab);

    private void OnPause(object? sender, RoutedEventArgs e) => Answer(ExtraUsageDecisionBody.Pause);

    private void OnFallback(object? sender, RoutedEventArgs e) => Answer(ExtraUsageDecisionBody.Fallback);

    private void OnApprove(object? sender, RoutedEventArgs e) => Answer(ExtraUsageDecisionBody.Approve);

    private void Answer(string action) => _ = (DataContext as ExtraUsageSheetViewModel)?.Answer(action, CancellationToken.None);
}
