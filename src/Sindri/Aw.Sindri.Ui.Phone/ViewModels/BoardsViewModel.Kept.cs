using Aw.Sindri.Ui.Phone.Snapshots;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>The board that this phone kept of an earlier read: to look at, until Sindri is read again.</content>
internal sealed partial class BoardsViewModel
{
    private readonly ComputerSnapshots _snapshots;

    /// <summary>Gets from when the cards are while they are the ones that this phone kept, else null. Nothing can be changed from those.</summary>
    public string? Kept
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(CanChange));
        }
    }

    /// <summary>Gets a value indicating whether the board was read in this run of the app, so that it can be changed.</summary>
    public bool CanChange => Kept is null;

    private void ShowKept()
    {
        if (_snapshots.Read<BoardsSnapshot>() is { } kept)
        {
            (_all, _read, _boardId) = (kept.Boards, new RecentBoard(kept.Board, kept.At), kept.Board.Board.Id);
            Kept = PhoneLabels.Kept(PhoneTime.Of(_clock).Past(kept.At));
            Redraw();
        }
    }

    private void KeepBoard(int turn)
    {
        if (_read is not null)
        {
            _snapshots.Keep(BoardsSnapshot.Of(_read.At, _all, _read.Board), turn);
        }
    }

    private void TellCards()
    {
        foreach (var card in _known.Values)
        {
            card.ShowKept(Kept is not null);
        }
    }
}
