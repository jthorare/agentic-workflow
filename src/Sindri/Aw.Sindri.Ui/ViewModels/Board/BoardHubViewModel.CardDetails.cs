using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Saving what a person typed in the card's detail fields (issue 5808).</summary>
internal sealed partial class BoardHubViewModel
{
    // the cards with a save on its way
    private readonly HashSet<BoardCardViewModel> _saving = [];

    /// <summary>
    /// Sends what is typed on the open card, and what waits behind a save, as the app ends, where a focused field never loses focus. It waits for no
    /// UI-thread continuation, so the OS shutdown handler can block on it. A PR-only card with no stored card is left.
    /// </summary>
    internal Task SaveOpenCard()
    {
        if (_url is not { } url)
        {
            return Task.CompletedTask;
        }

        if (SelectedCard is { IsPrOnly: false } open)
        {
            open.LineUp(open.Id);
        }

        var bodies = _saving.Append(SelectedCard).OfType<BoardCardViewModel>().Where(static c => !c.IsPrOnly).Distinct()
            .SelectMany(static c => new[] { c.TakeTitle(), c.TakeDetails() }).OfType<SetBoardCardDetailsBody>().ToList();
        return Task.WhenAll(bodies.Select(body => _api.SetBoardCardDetails(url, body, CancellationToken.None)));
    }

    /// <summary>
    /// Sends the card's unsaved fields, one save at a time: while one is on its way the newest values wait for its answer. A failure stays unsaved and
    /// shows on the card, but a refused title goes back.
    /// </summary>
    internal async Task SaveDetails(BoardCardViewModel card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (string.IsNullOrWhiteSpace(card.TitleText))
        {
            card.RestoreTitle();
        }

        card.LineUp(card.Id);
        if (!_saving.Add(card))
        {
            return;
        }

        try
        {
            while ((card.TakeTitle() ?? card.TakeDetails()) is { } next)
            {
                card.Sending = next;
                await Send(card, next, cancellationToken).ConfigureAwait(true);
                card.Sending = null;
            }
        }
        finally
        {
            card.Sending = null;
            _ = _saving.Remove(card);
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
        var saved = await _api.SetBoardCardDetails(url, sent, cancellationToken).ConfigureAwait(true);
        card.Sending = null;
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
