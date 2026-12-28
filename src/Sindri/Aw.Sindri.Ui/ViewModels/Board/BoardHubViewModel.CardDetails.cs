using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Saving what a person typed in the card's detail fields (issue 5808).</summary>
internal sealed partial class BoardHubViewModel
{
    // how long a quit waits for the save on its way: less than AppLifetime.SettleWithin, so what waits is still sent
    private static readonly TimeSpan _olderSaveWait = TimeSpan.FromMilliseconds(700);

    // the cards with a save on its way
    private readonly HashSet<BoardCardViewModel> _saving = [];

    /// <summary>
    /// Sends what is typed on the open card, and what waits behind a save, as the app ends, where a focused field never loses focus. It waits for no
    /// UI-thread continuation, so the OS shutdown handler can block on it. A PR-only card with no stored card is left. What waits goes after the save
    /// on its way has answered, or after <see cref="_olderSaveWait"/>, so it is not lost with the app.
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

        // why: they are taken now, so a save that is answered later does not send them again
        return Task.WhenAll(_saving.Append(SelectedCard).OfType<BoardCardViewModel>().Where(static c => !c.IsPrOnly).Distinct()
            .Select(c => SendAfter(url, c.OnItsWay, new[] { c.TakeTitle(), c.TakeDetails() }.OfType<SetBoardCardDetailsBody>().ToList())));
    }

    // why: an older save that landed after these would undo them
    private async Task SendAfter(Uri url, Task older, IReadOnlyList<SetBoardCardDetailsBody> bodies)
    {
        if (bodies.Count == 0)
        {
            return;
        }

        _ = await Task.WhenAny(older, Task.Delay(_olderSaveWait, _clock, CancellationToken.None)).ConfigureAwait(false);
        await Task.WhenAll(bodies.Select(body => _api.SetBoardCardDetails(url, body, CancellationToken.None))).ConfigureAwait(false);
    }

    /// <summary>
    /// Sends the card's unsaved fields, one save at a time: while one is on its way the newest values wait for its answer. A failure stays unsaved and
    /// shows on the card, but a refused title goes back.
    /// </summary>
    internal async Task SaveDetails(BoardCardViewModel card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        // why: the priority picker asks for a save in the middle of a redraw, while the other boxes still hold the old values
        if (card.IsDrawing)
        {
            return;
        }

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
        var request = _api.SetBoardCardDetails(url, sent, cancellationToken);
        card.OnItsWay = request;
        var saved = await request.ConfigureAwait(true);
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
