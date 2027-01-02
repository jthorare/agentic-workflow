using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The proof of a card's repair, in its panel (issue 7049): its outcomes with the file behind each, the steps and the pictures.</summary>
internal sealed partial class BoardCardProofSection : UserControl
{
    public BoardCardProofSection()
    {
        InitializeComponent();
    }

    private BoardHubViewModel? Hub => this.FindAncestorOfType<BoardCardDetailPanel>()?.DataContext as BoardHubViewModel;

    /// <summary>Scrolls the proof into view and gives it the focus.</summary>
    /// <returns>False when the card has no proof to show.</returns>
    internal bool FocusProof()
    {
        if (!IsEffectivelyVisible)
        {
            return false;
        }

        this.BringIntoView();
        return ProofRoot.Focus(NavigationMethod.Tab);
    }

    private void OnRetryProof(object? sender, RoutedEventArgs e) => _ = Hub?.LoadProof(CancellationToken.None);

    private void OnOpenEvidence(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: BoardProofOutcome outcome })
        {
            _ = Hub?.OpenEvidence(outcome, CancellationToken.None);
        }
    }
}
