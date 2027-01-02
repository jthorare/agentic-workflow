using Aw.Kernel;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Saving what a person typed in the card's detail fields (issue 5808).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>
    /// Sends the open card's unsaved fields as the app ends, where a focused field never loses focus. It waits for no
    /// UI-thread continuation, so the OS shutdown handler can block on it. A PR-only card with no stored card is left.
    /// </summary>
    internal Task SaveOpenCard() =>
        _url is { } url && SelectedCard is { IsPrOnly: false } card && card.UnsavedDetails(card.Id) is { } typed
            ? _api.SetBoardCardDetails(url, typed, CancellationToken.None)
            : Task.CompletedTask;

    /// <summary>Sends the card's unsaved fields; nothing when there are none. A failure stays unsaved and shows on the card.</summary>
    internal async Task SaveDetails(BoardCardViewModel card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (card.IsReadOnly || _url is not { } url || card.UnsavedDetails(card.Id) is not { } typed)
        {
            return;
        }

        var resolved = await ResolveStoredCardAsync(url, card, excludeColumn: null, cancellationToken).ConfigureAwait(true);
        if (resolved.IsError || resolved.Value.UseLocalFallback)
        {
            card.ShowProblem(Labels.BoardActionFailed("save this card", resolved.IsError ? resolved.Error : KernelErrors.Unavailable.With("Sindri holds no card for it")));
            return;
        }

        var sent = typed with { Card = resolved.Value.CardId };
        var saved = await _api.SetBoardCardDetails(url, sent, cancellationToken).ConfigureAwait(true);
        if (saved.IsError)
        {
            card.ShowProblem(Labels.BoardActionFailed("save this card", saved.Error));
            return;
        }

        card.DetailsSaved(sent);
    }
}
