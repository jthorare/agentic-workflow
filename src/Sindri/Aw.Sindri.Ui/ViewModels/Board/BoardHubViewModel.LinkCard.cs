using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The send step and shared row state helpers of the link rows in the Card Detail Panel: issue, pull request and branch (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    // what is on its way: a second press of the same row on the same card sends nothing, another card or row sends its own
    private readonly HashSet<(string Card, string Kind)> _linking = [];

    /// <summary>Sends one link. The answer reaches the row only while its card is still open, so another card's text and note stay; a refusal the row can't show is told on the card.</summary>
    /// <param name="link">What to link.</param>
    /// <param name="row">The row's hooks for sending state, refusal, success and reload.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the board (and card links when needed) was asked for again, or when nothing was linked.</returns>
    private async Task SendLink(LinkBoardCardBody link, LinkRowCallbacks row, CancellationToken cancellationToken)
    {
        if (_url is not { } url || SelectedCard is not { } card || !_linking.Add((link.Card, link.Kind)))
        {
            return;
        }

        bool StillOpen() => string.Equals(SelectedCard?.Id, link.Card, StringComparison.Ordinal);
        try
        {
            card.ShowProblem(string.Empty);
            row.SendingChanged();
            var answer = await _api.LinkBoardCard(url, link, cancellationToken).ConfigureAwait(true);
            if (answer.IsError)
            {
                await TellRefusal(new SentLink(url, card, link), answer.Error, row, cancellationToken).ConfigureAwait(true);
                return;
            }

            if (StillOpen())
            {
                row.Linked();
            }

            await Refresh(url, cancellationToken).ConfigureAwait(true);
            if (row.ReloadCard)
            {
                await ReloadLinkedCard(url, card, link.Card, cancellationToken).ConfigureAwait(true);
            }
        }
        finally
        {
            _ = _linking.Remove((link.Card, link.Kind));
            row.SendingChanged();
        }
    }

    // why: a card that changed meanwhile is read again first, and that read may take the row away with somebody else's link
    private async Task TellRefusal(SentLink sent, Error error, LinkRowCallbacks row, CancellationToken cancellationToken)
    {
        var (url, card, link) = sent;
        var changed = string.Equals(error.Code, "SND-CARD-409", StringComparison.Ordinal);
        if (changed)
        {
            await Refresh(url, cancellationToken).ConfigureAwait(true);
            if (row.ReloadCard)
            {
                await ReloadLinkedCard(url, card, link.Card, cancellationToken).ConfigureAwait(true);
            }
        }

        if (row.AlreadyShown(card, link.Reference))
        {
            return;   // the card shows what was asked for: a lost answer, or somebody else linked it first
        }

        if (row.IsVisible() && string.Equals(SelectedCard?.Id, link.Card, StringComparison.Ordinal))
        {
            row.Refused(changed ? Labels.BoardDetailPrChanged(link.Reference) : BoardText.Clean(error.Message));
            return;
        }

        card.ShowProblem(changed ? Labels.BoardDetailPrChanged(link.Reference) : Labels.BoardActionFailed($"link {link.Reference}", error));
    }

    // why: if the user switched away from the linked card while a request or 409 refresh was in flight, reload that card's links directly so AlreadyShown sees them
    private async Task ReloadLinkedCard(Uri url, BoardCardViewModel card, string cardId, CancellationToken cancellationToken)
    {
        if (string.Equals(SelectedCard?.Id, cardId, StringComparison.Ordinal))
        {
            await LoadReplies(cancellationToken).ConfigureAwait(true);
            return;
        }

        var read = await _api.GetCardReplies(url, cardId, cancellationToken).ConfigureAwait(true);
        if (read.IsSuccess)
        {
            card.LinkedBranch = LinkedBranchOf(read.Value);
        }
    }

    private bool IsSendingLink(string kind) => SelectedCard is { } card && _linking.Contains((card.Id, kind));

    private void SetLinkDraft(ref string field, string value, Action clearNote, string draftProperty, string canProperty)
    {
        if (!string.Equals(field, value, StringComparison.Ordinal))
        {
            field = value;
            Changed(draftProperty);
            clearNote();
            Changed(canProperty);
        }
    }

    // a read that draws a link empties the row, so nothing old stands there when the link is removed later;
    // a refusal in the row moves to the card first, or a newer read would take it away unread
    private void RefreshLinkRow(bool visible, string showProperty, (string Note, string Refused) pending, Func<BoardCardViewModel, string, bool> shows, Action clear)
    {
        if (visible)
        {
            Changed(showProperty);
            return;
        }

        if (pending.Note.Length > 0 && pending.Refused.Length > 0 && SelectedCard is { } card && !shows(card, pending.Refused))
        {
            card.ShowProblem(pending.Note);
        }

        clear();
    }

    private void ClearLinkRow(ref string refused, Action clearText, string showProperty, string sendingProperty, string canProperty)
    {
        refused = string.Empty;
        clearText();
        Changed(showProperty, sendingProperty, canProperty);
    }

    private void RefreshLinks()
    {
        RefreshLinkPr();
        RefreshLinkBranch();
    }

    private sealed record SentLink(Uri Url, BoardCardViewModel Card, LinkBoardCardBody Link);

    private sealed record LinkRowCallbacks(
        Action SendingChanged,
        Action<string> Refused,
        Action Linked,
        Func<BoardCardViewModel, string, bool> AlreadyShown,
        Func<bool> IsVisible,
        bool ReloadCard = false);
}
