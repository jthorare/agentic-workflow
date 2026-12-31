using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

internal sealed partial class BoardHubViewModel
{
    /// <summary>Reads what Merge would merge, and has the card ask about exactly that.</summary>
    internal async Task AskMerge(BoardCardViewModel card, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return;
        }

        var read = await _api.GetCardMerge(url, card.Id, cancellationToken).ConfigureAwait(true);
        if (read.IsError)
        {
            card.EndMerge(read.Error.Message);
            return;
        }

        card.AskMerge(read.Value);
    }

    /// <summary>Merges the head the card asked about.</summary>
    internal async Task Merge(BoardCardViewModel card, CancellationToken cancellationToken)
    {
        if (_url is not { } url || card.TakeMerge() is not { } asked)
        {
            return;
        }

        var body = new CardMergeBody(card.Id, asked.Head, Guid.NewGuid().ToString("D"), asked.Pull, asked.Base, string.Equals(asked.Review, "none", StringComparison.Ordinal) || string.Equals(asked.Review, "older", StringComparison.Ordinal));
        var merged = await _api.MergeBoardCard(url, body, cancellationToken).ConfigureAwait(true);
        if (merged.IsError)
        {
            card.EndMerge(merged.Error.Message);
            return;
        }

        card.Merged(merged.Value.Pull, merged.Value.AlreadyMerged);
        await Refresh(url, cancellationToken).ConfigureAwait(true);
    }
}
