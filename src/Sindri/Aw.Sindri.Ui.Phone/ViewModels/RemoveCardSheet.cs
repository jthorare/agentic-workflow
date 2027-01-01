using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Takes a card off its board, after the owner said yes to that card.</summary>
internal sealed class RemoveCardSheet : BoardSheet
{
    private readonly PhoneBoardCard _card;

    internal RemoveCardSheet(PhoneBoardCard card, BoardSheetPorts ports)
        : base("Remove card", ports)
    {
        (_card, Heading) = (card, card.Title);
        Remove = new PhoneCommand(() => Busy(Send));
    }

    public string Heading { get; }

    public PhoneCommand Remove { get; }

    private async Task Send()
    {
        var version = _card.Facts.Stored?.Version is > 0 and var known ? known : default(long?);
        if (!await Confirmed(new WriteTarget(_card.Title, ShortSha: null, "Remove card")).ConfigureAwait(true))
        {
            return;
        }

        if (await Send<BoardCardChangedResult>(() => Api.SetBoardCardArchived(Address, _card.Id, archived: true, version, CancellationToken.None))
            .ConfigureAwait(true) is not null)
        {
            Leave();
        }
    }
}
