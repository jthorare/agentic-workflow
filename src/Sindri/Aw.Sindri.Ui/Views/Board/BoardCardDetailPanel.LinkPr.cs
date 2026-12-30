using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The "Link pull request" row and shared link-row focus/submit helpers (<see cref="BoardCardDetailPanel"/>, continued).</summary>
internal sealed partial class BoardCardDetailPanel
{
    private void OnLinkPr(object? sender, RoutedEventArgs e) => _ = SubmitPrLink();

    private void OnPrKeyDown(object? sender, KeyEventArgs e) => SubmitOnEnter(e, SubmitPrLink);

    private Task SubmitPrLink() => SubmitLink(static (h, ct) => h.LinkPr(ct), DetailPrSection, DetailPrBox, DetailPrOpen, static h => h.ShowLinkPr);

    private void KeepPrFocus() => KeepLinkFocus(DetailPrSection, DetailPrOpen, static c => c.ShowsPr);

    private static void SubmitOnEnter(KeyEventArgs e, Func<Task> submit)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = submit();
        }
    }

    // while the row is there the focus stays in its field, after a refusal and after a link that no read has drawn yet
    private async Task SubmitLink(Func<BoardHubViewModel, CancellationToken, Task> send, Control section, Control box, Control fallback, Func<BoardHubViewModel, bool> stillShown)
    {
        if (Hub is not { SelectedCard: { } card } hub)
        {
            return;
        }

        await send(hub, CancellationToken.None).ConfigureAwait(true);
        if (ReferenceEquals(hub.SelectedCard, card) && !IsFocusOutside(section))
        {
            _ = (stillShown(hub) ? box : fallback).Focus(NavigationMethod.Tab);
        }
    }

    // a read can draw the link long after it was sent: the row then goes with the focus in it, and the focus moves to the fallback control
    private void KeepLinkFocus(Control section, Control fallback, Func<BoardCardViewModel, bool> linked)
    {
        BoardCardViewModel? focusCard = null;
        section.GotFocus += (_, _) => focusCard = CurrentCard;
        section.LostFocus += (_, _) => focusCard = section.IsVisible ? null : focusCard;
        section.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && !section.IsVisible && focusCard is { } card)
            {
                focusCard = null;
                Dispatcher.UIThread.Post(() => FocusAfterLink(section, fallback, linked, card));
            }
        };
    }

    private void FocusAfterLink(Control section, Control fallback, Func<BoardCardViewModel, bool> linked, BoardCardViewModel card)
    {
        if (ReferenceEquals(CurrentCard, card) && linked(card) && !IsFocusOutside(section))
        {
            _ = fallback.Focus(NavigationMethod.Tab);
        }
    }

    // true when the person moved on to another control outside the given link row, so nothing takes the focus from them
    private bool IsFocusOutside(Visual section) =>
        TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Visual { IsEffectivelyVisible: true } focused and not TopLevel && !section.IsVisualAncestorOf(focused);
}
