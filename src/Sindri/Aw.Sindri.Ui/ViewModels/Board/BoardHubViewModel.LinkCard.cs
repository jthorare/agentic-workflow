using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The send step of the two link rows in the Card Detail Panel, issue and pull request (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    // what is on its way: a second press of the same row on the same card sends nothing, another card or row sends its own
    private readonly HashSet<(string Card, string Kind)> _linking = [];

    /// <summary>Sends one link. The answer reaches the row only while its card is still open, so another card's text and note stay; a refusal the row can't show is told on the card.</summary>
    /// <param name="link">What to link.</param>
    /// <param name="refused">Shows the server's sentence at the row.</param>
    /// <param name="linked">Empties the row.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the board was asked for again, or when nothing was linked.</returns>
    private async Task SendLink(LinkBoardCardBody link, Action<string> refused, Action linked, CancellationToken cancellationToken)
    {
        if (_url is not { } url || SelectedCard is not { } card || !_linking.Add((link.Card, link.Kind)))
        {
            return;
        }

        bool StillOpen() => string.Equals(SelectedCard?.Id, link.Card, StringComparison.Ordinal);
        try
        {
            card.ShowProblem(string.Empty);
            Changed(nameof(IsSendingPr), nameof(CanLinkPr));
            var answer = await _api.LinkBoardCard(url, link, cancellationToken).ConfigureAwait(true);
            if (answer.IsError)
            {
                await TellRefusal(new SentLink(url, card, link), answer.Error, refused, cancellationToken).ConfigureAwait(true);
                return;
            }

            if (StillOpen())
            {
                linked();
            }
        }
        finally
        {
            _ = _linking.Remove((link.Card, link.Kind));
            Changed(nameof(IsSendingPr), nameof(CanLinkPr));
        }

        await Refresh(url, cancellationToken).ConfigureAwait(true);
    }

    // why: a card that changed meanwhile is read again first, and that read may take the row away with somebody else's pull request
    private async Task TellRefusal(SentLink sent, Error error, Action<string> atRow, CancellationToken cancellationToken)
    {
        var (url, card, link) = sent;
        var changed = string.Equals(error.Code, "SND-CARD-409", StringComparison.Ordinal);
        if (changed)
        {
            await Refresh(url, cancellationToken).ConfigureAwait(true);
        }

        if (ShowsPullRequest(card, link.Reference))
        {
            return;   // the card shows what was asked for: a lost answer, or somebody else linked it first
        }

        var rowShows = !string.Equals(link.Kind, "pr", StringComparison.Ordinal) || ShowLinkPr;
        if (rowShows && string.Equals(SelectedCard?.Id, link.Card, StringComparison.Ordinal))
        {
            atRow(changed ? Labels.BoardDetailPrChanged(link.Reference) : BoardText.Clean(error.Message));
            return;
        }

        card.ShowProblem(changed ? Labels.BoardDetailPrChanged(link.Reference) : Labels.BoardActionFailed($"link {link.Reference}", error));
    }

    private sealed record SentLink(Uri Url, BoardCardViewModel Card, LinkBoardCardBody Link);
}
