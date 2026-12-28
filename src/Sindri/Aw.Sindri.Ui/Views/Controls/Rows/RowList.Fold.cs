using Aw.Sindri.Ui.ViewModels.Rows;

namespace Aw.Sindri.Ui.Views.Controls.Rows;

/// <summary>The fold keys of <see cref="RowList"/> (#2978): Left folds the cursor's group, Right unfolds it.</summary>
internal sealed partial class RowList
{
    /// <summary>True when the move keys also stop at the head of a folded group, so the keyboard can get back to it, and Enter and Space on a head toggle its fold.</summary>
    internal bool StopsOnFoldedHeads { get; set; }

    /// <inheritdoc />
    public bool IsStop(int index) =>
        IsRowIndex(index) || (StopsOnFoldedHeads && index >= 0 && index < ItemCount && Items[index] is GroupEntry { Group: IRowGroupHeading { IsCollapsed: true } });

    /// <inheritdoc />
    public bool TryToggle(int index)
    {
        if (!StopsOnFoldedHeads || index < 0 || index >= ItemCount || Items[index] is not GroupEntry { Group: IRowGroupHeading heading })
        {
            return false;
        }

        heading.IsCollapsed = !heading.IsCollapsed;
        return true;
    }

    /// <inheritdoc />
    public bool TryFold(int index, bool collapse)
    {
        var header = -1;
        foreach (var state in _run.States)
        {
            var at = _run.HeaderIndex(state);
            if (index < at || index > at + state.Visible)
            {
                continue;
            }

            header = at;
            if (state.Group is not IRowGroupHeading heading)
            {
                return false;
            }

            if (heading.IsCollapsed != collapse)
            {
                heading.IsCollapsed = collapse;
            }

            if (collapse && index != header)
            {
                RowKeys.FocusRow(this, header);   // the row left with the fold: the cursor goes to the header, where Right unfolds it
            }

            return true;
        }

        return header >= 0;
    }
}
