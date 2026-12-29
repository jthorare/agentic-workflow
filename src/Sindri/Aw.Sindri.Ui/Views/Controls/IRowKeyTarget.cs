namespace Aw.Sindri.Ui.Views.Controls;

/// <summary>An items control that also takes the list keys of <see cref="RowKeys"/> (j, k, Space, Enter, Esc) and holds entries that are not rows, such as group headers.</summary>
internal interface IRowKeyTarget
{
    /// <summary>True when the entry at <paramref name="index"/> is a row the cursor can stand on.</summary>
    /// <param name="index">The index in the list's items.</param>
    /// <returns>True for a row, false for a header.</returns>
    public bool IsRowIndex(int index);

    /// <summary>True when J, K, the arrows, Home and End stop at <paramref name="index"/>.</summary>
    /// <param name="index">The index in the list's items.</param>
    /// <returns>True for a row, and for a header the list lets the cursor stop at.</returns>
    public bool IsStop(int index) => IsRowIndex(index);

    /// <summary>Folds an open group or unfolds a folded one when <paramref name="index"/> is its header. Enter and Space ask it.</summary>
    /// <param name="index">The index in the list's items.</param>
    /// <returns>True when the entry is a header this list toggles, so the key is used.</returns>
    public bool TryToggle(int index) => false;

    /// <summary>Scrolls the row at <paramref name="index"/> into view, clear of any sticky header the list draws over its top edge.</summary>
    /// <param name="index">The index in the list's items.</param>
    public void RevealRow(int index);

    /// <summary>Folds or unfolds the group of the entry at <paramref name="index"/> (a header or one of its rows). Left folds, Right unfolds.</summary>
    /// <param name="index">The index in the list's items.</param>
    /// <param name="collapse">True to fold, false to unfold.</param>
    /// <returns>True when the entry belongs to a group that can fold, so the key is used.</returns>
    public bool TryFold(int index, bool collapse);
}
