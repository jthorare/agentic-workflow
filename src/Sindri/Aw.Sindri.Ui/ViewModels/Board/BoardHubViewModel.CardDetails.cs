namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Saving what a person typed in the card's detail fields (issue 5808).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>Sends the card's unsaved fields; nothing when there are none. A failure stays unsaved and shows on the card.</summary>
    internal async Task SaveDetails(BoardCardViewModel card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (_url is not { } url || card.UnsavedDetails(card.Id) is not { } typed)
        {
            return;
        }

        var resolved = await ResolveStoredCardAsync(url, card, excludeColumn: null, cancellationToken).ConfigureAwait(true);
        if (resolved.IsError || resolved.Value.UseLocalFallback)
        {
            card.NoteText = Labels.BoardActionFailed("save this card", resolved.IsError ? resolved.Error : KernelErrors.Unavailable.With("Sindri holds no card for it"));
            return;
        }

        var sent = typed with { Card = resolved.Value.CardId };
        var saved = await _api.SetBoardCardDetails(url, sent, cancellationToken).ConfigureAwait(true);
        if (saved.IsError)
        {
            card.NoteText = Labels.BoardActionFailed("save this card", saved.Error);
            return;
        }

        card.DetailsSaved(sent);
    }
}
