using Avalonia;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Rows;

namespace Aw.Sindri.Ui.Views.Controls.Rows;

/// <summary>Keeps the row at the top of the view where it is while rows come and go above it (issue 7234): the tops come from counts, as for the sticky header.</summary>
internal sealed partial class RowList
{
    private (string Key, double Below)? _held;

    /// <summary>True when an edit keeps the first row in sight at its place; at the top of the list nothing is held, so new rows show.</summary>
    internal bool HoldsTopRow { get; set; }

    // Called before an edit reaches the run. The first edit of a burst notes the row; the place is restored once, after the burst.
    private void HoldTopRow()
    {
        if (!HoldsTopRow || _held is not null || _scroll is not { Offset.Y: > 0.5 } scroll)
        {
            return;
        }

        for (var i = 0; i < _run.Entries.Count; i++)
        {
            if (_run.Entries[i] is IRowItem row && TopOf(i) >= scroll.Offset.Y)
            {
                _held = (row.Key, TopOf(i) - scroll.Offset.Y);
                Dispatcher.UIThread.Post(RestoreTopRow, DispatcherPriority.Loaded);
                return;
            }
        }
    }

    private void RestoreTopRow()
    {
        if (_held is not { } held)
        {
            return;
        }

        var (key, below) = held;
        _held = null;
        var index = _run.Entries.ToList().FindIndex(e => e is IRowItem row && string.Equals(row.Key, key, StringComparison.Ordinal));
        if (index >= 0 && _scroll is { } scroll)
        {
            UpdateLayout();   // the extent grows first, or the offset is cut to the old one
            scroll.Offset = new Vector(scroll.Offset.X, Math.Max(0, TopOf(index) - below));
        }
    }

    // Where the entry at index starts, from the list's top.
    private double TopOf(int index)
    {
        var (headerHeight, rowHeight) = (HeightOf("Row.GroupHeader", 28), RowHeight);
        var top = ListPadding;
        var at = 0;
        foreach (var state in _run.States)
        {
            var next = at + 1 + state.Visible;
            if (index < next)
            {
                return index == at ? top : top + headerHeight + ((index - at - 1) * rowHeight);
            }

            top += headerHeight + (state.Visible * rowHeight) + GroupGap;
            at = next;
        }

        return top;
    }
}
