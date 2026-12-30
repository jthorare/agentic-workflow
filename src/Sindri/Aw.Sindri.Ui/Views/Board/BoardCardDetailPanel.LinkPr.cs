using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The "Link pull request" row (<see cref="BoardCardDetailPanel"/>, continued): Enter, the button, and where the keyboard focus goes.</summary>
internal sealed partial class BoardCardDetailPanel
{
    private BoardCardViewModel? _prFocusCard;   // the card whose row holds the focus, or held it when the row went

    private void OnLinkPr(object? sender, RoutedEventArgs e) => _ = LinkPr();

    private void OnPrKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = LinkPr();
        }
    }

    // while the row is there the focus stays in its field, after a refusal and after a link that no read has drawn yet
    private async Task LinkPr()
    {
        if (Hub is not { SelectedCard: { } card } hub)
        {
            return;
        }

        await hub.LinkPr(CancellationToken.None).ConfigureAwait(true);
        if (ReferenceEquals(hub.SelectedCard, card) && !IsFocusOutside(DetailPrSection))
        {
            _ = (hub.ShowLinkPr ? DetailPrBox : (Control)DetailPrOpen).Focus(NavigationMethod.Tab);
        }
    }

    // a read can draw the pull request long after the link: the row then goes with the focus in it, and the focus goes to the Open button
    private void KeepPrFocus()
    {
        DetailPrSection.GotFocus += (_, _) => _prFocusCard = CurrentCard;
        DetailPrSection.LostFocus += (_, _) => _prFocusCard = DetailPrSection.IsVisible ? null : _prFocusCard;
        DetailPrSection.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && !DetailPrSection.IsVisible && _prFocusCard is { } card)
            {
                _prFocusCard = null;
                Dispatcher.UIThread.Post(() => FocusOpenPr(card));
            }
        };
    }

    private void FocusOpenPr(BoardCardViewModel card)
    {
        if (ReferenceEquals(CurrentCard, card) && card.ShowsPr && !IsFocusOutside(DetailPrSection))
        {
            _ = DetailPrOpen.Focus(NavigationMethod.Tab);
        }
    }

    // true when the person moved on to another control outside the given link row, so nothing takes the focus from them
    private bool IsFocusOutside(Visual section) =>
        TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Visual { IsEffectivelyVisible: true } focused and not TopLevel && !section.IsVisualAncestorOf(focused);
}
