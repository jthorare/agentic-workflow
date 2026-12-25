using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The send step of the two link rows in the Card Detail Panel, issue and pull request (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    // what is on its way: a second press of the same row on the same card sends nothing, another card or row sends its own
    private readonly HashSet<(string Card, string Kind)> _linking = [];

    /// <summary>Sends one link. The answer reaches the row only while its card is still open, so another card's text and note stay.</summary>
    /// <param name="link">What to link.</param>
    /// <param name="refused">Shows the server's sentence at the row.</param>
    /// <param name="linked">Empties the row.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the board was asked for again, or when nothing was linked.</returns>
    private async Task SendLink(LinkBoardCardBody link, Action<string> refused, Action linked, CancellationToken cancellationToken)
    {
        if (_url is not { } url || !_linking.Add((link.Card, link.Kind)))
        {
            return;
        }

        try
        {
            var answer = await _api.LinkBoardCard(url, link, cancellationToken).ConfigureAwait(true);
            var stillOpen = string.Equals(SelectedCard?.Id, link.Card, StringComparison.Ordinal);
            if (answer.IsError)
            {
                if (stillOpen)
                {
                    refused(BoardText.Clean(answer.Error.Message));
                }

                return;
            }

            if (stillOpen)
            {
                linked();
            }
        }
        finally
        {
            _ = _linking.Remove((link.Card, link.Kind));
        }

        await Refresh(url, cancellationToken).ConfigureAwait(true);
    }
}
