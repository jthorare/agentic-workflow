namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The boards that were read last, whole, so that going back to one draws it at once. The one that wasn't shown for the longest time leaves first.</summary>
internal sealed class RecentBoards
{
    /// <summary>How many are held.</summary>
    internal const int Most = 6;

    private readonly List<RecentBoard> _boards = [];   // the newest last

    /// <summary>Finds a board and makes it the newest.</summary>
    /// <param name="id">Its id.</param>
    /// <returns>It, or null.</returns>
    internal RecentBoard? Use(string id)
    {
        if (_boards.Find(b => string.Equals(b.Id, id, StringComparison.Ordinal)) is not { } found)
        {
            return null;
        }

        _ = _boards.Remove(found);
        _boards.Add(found);
        return found;
    }

    /// <summary>Holds what a read gave, in place of the older read.</summary>
    /// <param name="board">The board.</param>
    internal void Put(RecentBoard board)
    {
        Forget(board.Id);
        _boards.Add(board);
        if (_boards.Count > Most)
        {
            _boards.RemoveAt(0);
        }
    }

    /// <summary>Lets a board go: what is held no longer holds true.</summary>
    /// <param name="id">Its id.</param>
    internal void Forget(string id) => _ = _boards.RemoveAll(b => string.Equals(b.Id, id, StringComparison.Ordinal));
}
