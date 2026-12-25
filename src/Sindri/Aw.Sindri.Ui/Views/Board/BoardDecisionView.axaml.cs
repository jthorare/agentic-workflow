using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

#pragma warning disable MA0182 // why: BoardCardDetailPanel.axaml places it, which the analyzer cannot see
/// <summary>The card's open decision: its buttons call the view model.</summary>
internal sealed partial class BoardDecisionView : UserControl
{
    public BoardDecisionView()
    {
        InitializeComponent();
    }

    private CardDecisionViewModel? Decision => DataContext as CardDecisionViewModel;

    private void OnPick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: DecisionMove move })
        {
            Decision?.Pick(move);
        }
    }

    private void OnConfirm(object? sender, RoutedEventArgs e) => _ = Decision?.Confirm(CancellationToken.None);

    private void OnCancel(object? sender, RoutedEventArgs e) => Decision?.Cancel();
}
#pragma warning restore MA0182
