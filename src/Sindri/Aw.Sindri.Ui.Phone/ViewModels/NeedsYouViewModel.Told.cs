using Aw.Sindri.Contracts;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>What others are told about the cards, and the line that says where a card comes from.</content>
internal sealed partial class NeedsYouViewModel
{
    private IReadOnlyList<NeedsYouCard> _told = [];

    // why: a card on a board shows its question too, and the badge stays the same when one question takes another's place
    private void TellCards()
    {
        if (!_told.SequenceEqual(Cards, ReferenceEqualityComparer.Instance))
        {
            _told = [.. Cards];
            OnChanged(nameof(Cards));
        }
    }

    // why: with its day, as the card can stay on the screen past midnight
    private string Context(NeedsYouRowView row, string? workflow = null) => string.Join(
        " · ", new[] { workflow, row.Repo, "since " + PhoneTime.Of(_clock).Dated(row.Since) }.Where(static part => !string.IsNullOrWhiteSpace(part)));
}
