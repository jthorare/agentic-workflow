namespace Aw.Sindri.Ui.ViewModels.Home;

/// <summary>
/// When Home unfolds a group (<see cref="HomeRowsViewModel"/>, continued; home spec §7.4): Needs you and Minion open unfolded, and a new row or a tab
/// change unfolds its group. Only Moving remembers its fold: a read never unfolds it, and a tab change does only when it holds the tab's first row.
/// </summary>
internal sealed partial class HomeRowsViewModel
{
    /// <summary>True when the person left Moving unfolded. Setting it shows Moving that way and raises no change.</summary>
    internal bool MovingExpanded
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>Home came into view, or the person picked another tab.</summary>
    internal void Open()
    {
        _needsYou.IsCollapsed = false;
        _minion.IsCollapsed = false;
    }

    private static bool IsWaiting(HomeRowItem row) => string.Equals(row.Row.Group, "needs-you", StringComparison.Ordinal);

    private HashSet<string> Waiting() => new(_open.Where(IsWaiting).Select(static r => r.Key), StringComparer.Ordinal);

    // A row that is new, came back or came from Moving unfolds its group. A filter pick reads nothing, so it unfolds nothing.
    private void UnfoldNew(HashSet<string> before)
    {
        foreach (var row in _open.Where(r => IsWaiting(r) && !before.Contains(r.Key)))
        {
            (row.IsMinion ? _minion : _needsYou).IsCollapsed = false;
        }
    }

    private void UnfoldFirstMoving()
    {
        if (_needsYou.Rows.Count == 0 && _minion.Rows.Count == 0)
        {
            _moving.IsCollapsed = false;
        }
    }
}
