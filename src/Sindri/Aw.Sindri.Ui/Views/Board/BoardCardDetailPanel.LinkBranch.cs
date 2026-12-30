using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The "Link branch" row (<see cref="BoardCardDetailPanel"/>, continued; issue 6830): Enter, the button, and where the keyboard focus goes.</summary>
internal sealed partial class BoardCardDetailPanel
{
    private BoardCardViewModel? _branchFocusCard;   // the card whose row holds the focus, or held it when the row went

    private void OnLinkBranch(object? sender, RoutedEventArgs e) => _ = LinkBranch();

    private void OnBranchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = LinkBranch();
        }
    }

    // while the row is there the focus stays in its field, after a refusal and after a link that no read has drawn yet
    private async Task LinkBranch()
    {
        if (Hub is not { SelectedCard: { } card } hub)
        {
            return;
        }

        await hub.LinkBranch(CancellationToken.None).ConfigureAwait(true);
        if (ReferenceEquals(hub.SelectedCard, card) && !IsFocusOutside(DetailBranchSection))
        {
            _ = (hub.ShowLinkBranch ? DetailBranchBox : (Control)DetailNotesBox).Focus(NavigationMethod.Tab);
        }
    }

    // a read can draw the branch long after the link: the row then goes with the focus in it, and the focus moves to the Notes field below
    private void KeepBranchFocus()
    {
        DetailBranchSection.GotFocus += (_, _) => _branchFocusCard = CurrentCard;
        DetailBranchSection.LostFocus += (_, _) => _branchFocusCard = DetailBranchSection.IsVisible ? null : _branchFocusCard;
        DetailBranchSection.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && !DetailBranchSection.IsVisible && _branchFocusCard is { } card)
            {
                _branchFocusCard = null;
                Dispatcher.UIThread.Post(() => FocusAfterBranch(card));
            }
        };
    }

    private void FocusAfterBranch(BoardCardViewModel card)
    {
        if (ReferenceEquals(CurrentCard, card) && card.HasLinkedBranch && !IsFocusOutside(DetailBranchSection))
        {
            _ = DetailNotesBox.Focus(NavigationMethod.Tab);
        }
    }
}
