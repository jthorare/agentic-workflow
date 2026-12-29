using System.ComponentModel;

namespace Aw.Sindri.Ui.ViewModels.Home;

/// <summary>
/// When Home unfolds a group (<see cref="HomeRowsViewModel"/>, continued; home spec §7.4): Needs you and Minion open unfolded, and a new row or a tab
/// change unfolds its group. Only Moving remembers its fold, which starts folded: a read never unfolds it, and a tab change does only when it holds the tab's first row.
/// </summary>
internal sealed partial class HomeRowsViewModel
{
    private bool _movingExpanded;
    private bool _showingMoving;

    /// <summary>True when the person left Moving unfolded. Setting it shows Moving that way and raises no change.</summary>
    internal bool MovingExpanded
    {
        get => _movingExpanded;
        set
        {
            _movingExpanded = value;
            ShowMoving(value);
        }
    }

    /// <summary>Raised when the person folds or unfolds Moving.</summary>
    internal event EventHandler? MovingExpandedChanged;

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

    // The rows first, so a group that comes in is filled. On a tab that holds rows, a group with no row is not listed.
    // An empty tab keeps the Needs you head with its 0 (#3733 frame tab-messages-empty): the tab's one line sits under it.
    private void ShowGroups(List<HomeRowItem> shown)
    {
        List<HomeRowItem> first = [.. shown.Where(static r => string.Equals(r.Row.Group, "needs-you", StringComparison.Ordinal))];
        Patch.To(_needsYou.Rows, Split == HomeSplit.Minion ? [] : first, Held);
        Patch.To(_minion.Rows, Split == HomeSplit.Minion ? first : [], Held);
        Patch.To(_moving.Rows, MovingLines([.. shown.Where(static r => string.Equals(r.Row.Group, "moving", StringComparison.Ordinal))]), Held);
        HomeRowGroup[] all = [_needsYou, _minion, _moving];
        Patch.To(Groups, shown.Count == 0 ? [_needsYou] : [.. all.Where(static g => g.Rows.Count > 0)]);
    }

    // Unfolding Moving for the person's sake is not their choice, so it is not remembered.
    private void UnfoldFirstMoving()
    {
        if (_needsYou.Rows.Count == 0 && _minion.Rows.Count == 0)
        {
            ShowMoving(expanded: true);
        }
    }

    private void ShowMoving(bool expanded)
    {
        _showingMoving = true;
        _moving.IsCollapsed = !expanded;
        _showingMoving = false;
    }

    private void OnMovingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_showingMoving && string.Equals(e.PropertyName, nameof(HomeRowGroup.IsCollapsed), StringComparison.Ordinal))
        {
            _movingExpanded = !_moving.IsCollapsed;
            MovingExpandedChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
