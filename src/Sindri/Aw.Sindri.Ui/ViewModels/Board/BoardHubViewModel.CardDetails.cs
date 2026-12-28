using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Saving what a person typed in the card's detail fields (issue 5808).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>
    /// Sends the open card's unsaved fields as the app ends, where a focused field never loses focus. It waits for no
    /// UI-thread continuation, so the OS shutdown handler can block on it. A PR-only card with no stored card is left.
    /// </summary>
    internal Task SaveOpenCard() =>
        _url is { } url && SelectedCard is { IsPrOnly: false } card
            ? Task.WhenAll(new[] { card.UnsavedTitle(card.Id), card.UnsavedDetails(card.Id) }.OfType<SetBoardCardDetailsBody>().Select(body => _api.SetBoardCardDetails(url, body, CancellationToken.None)))
            : Task.CompletedTask;

    /// <summary>Sends the card's unsaved fields; nothing when there are none. A failure stays unsaved and shows on the card, but a refused title goes back.</summary>
    internal async Task SaveDetails(BoardCardViewModel card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (string.IsNullOrWhiteSpace(card.TitleText))
        {
            card.RestoreTitle();
        }

        if (card.UnsavedTitle(card.Id) is { } title)
        {
            await Send(card, title, cancellationToken).ConfigureAwait(true);
        }

        if (card.UnsavedDetails(card.Id) is { } typed)
        {
            await Send(card, typed, cancellationToken).ConfigureAwait(true);
        }
    }

    private async Task Send(BoardCardViewModel card, SetBoardCardDetailsBody typed, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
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
        if (sent.Title is not null)
        {
            card.SendingTitle = sent.Title;
        }

        var saved = await _api.SetBoardCardDetails(url, sent, cancellationToken).ConfigureAwait(true);
        // why: an older send that answers must not forget a newer title that is still on its way
        if (string.Equals(card.SendingTitle, sent.Title, StringComparison.Ordinal))
        {
            card.SendingTitle = null;
        }

        if (saved.IsError)
        {
            card.ShowProblem(Labels.BoardActionFailed("save this card", saved.Error));
            // why: a title typed since the send stays in the box
            if (saved.Error.Kind == ErrorKind.Invalid && string.Equals(card.TitleText, sent.Title, StringComparison.Ordinal))
            {
                card.RestoreTitle();
            }

            return;
        }

        card.DetailsSaved(sent);
    }
}
