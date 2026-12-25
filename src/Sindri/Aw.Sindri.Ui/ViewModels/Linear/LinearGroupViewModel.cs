using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>A group of the list: Assigned to you, or Your teams.</summary>
internal sealed class LinearGroupViewModel(string heading) : ObservableObject
{
    /// <summary>The heading.</summary>
    public string Heading { get; private set => Set(ref field, value); } = heading;

    /// <summary>Updates the heading when the active scope changes.</summary>
    /// <param name="heading">The new heading.</param>
    internal void SetHeading(string heading) => Heading = heading;

    /// <summary>How many issues match, not only the loaded ones.</summary>
    public string Count { get; private set => Set(ref field, value); } = Labels.LinearGroupCount(0, shown: 0);

    /// <summary>The loaded rows.</summary>
    public ObservableCollection<LinearIssueRowViewModel> Rows { get; } = [];

    /// <summary>The rows the list draws: the loaded ones the since-you-looked card does not show.</summary>
    public ObservableCollection<LinearIssueRowViewModel> ShownRows { get; } = [];

    /// <summary>True when the card shows a loaded row of the group, so the group draws fewer than it counts.</summary>
    public bool HasAbove => Rows.Count > ShownRows.Count;

    /// <summary>Where the rows the group doesn't draw are.</summary>
    public string AboveText => IsAllAbove ? Labels.LinearAllAbove : HasAbove ? Labels.LinearSomeAbove(Rows.Count - ShownRows.Count) : string.Empty;

    /// <summary>True when the card shows every loaded row of the group: the group says where they are.</summary>
    public bool IsAllAbove => Rows.Count > 0 && ShownRows.Count == 0;

    private HashSet<string> _above = new(StringComparer.Ordinal);

    /// <summary>The line shown while the group has no row; empty when it says nothing.</summary>
    public string Empty { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when the group shows rows or a line.</summary>
    public bool IsVisible => Rows.Count > 0 || Empty.Length > 0;

    /// <summary>Shows what a read found.</summary>
    /// <param name="rows">The rows, kept in place when already shown.</param>
    /// <param name="total">How many issues match; null when unknown.</param>
    /// <param name="empty">The line to show while there is no row.</param>
    internal void Show(IReadOnlyList<LinearIssueRowViewModel> rows, int? total, string empty)
    {
        Patch.To(Rows, rows);
        (Count, Empty) = (Labels.LinearGroupCount(total, rows.Count), rows.Count == 0 ? empty : string.Empty);
        Fit();
        OnChanged(nameof(IsVisible));
    }

    /// <summary>Adds the next page after the rows shown.</summary>
    /// <param name="more">The rows read.</param>
    /// <param name="total">How many issues match; null when unknown.</param>
    internal void Append(IReadOnlyList<LinearIssueRowViewModel> more, int? total)
    {
        Patch.To(Rows, [.. Rows, .. more.Where(r => !Rows.Contains(r))]);
        Count = Labels.LinearGroupCount(total, Rows.Count);
        Fit();
        OnChanged(nameof(IsVisible));
    }

    /// <summary>Shows the group when no read has answered: the line and no count, because none is known (#5259).</summary>
    /// <param name="line">Why there is no row.</param>
    internal void Unread(string line)
    {
        Show([], total: 0, line);
        Count = string.Empty;
    }

    /// <summary>Leaves these issues out of what the list draws; they stay loaded and counted.</summary>
    /// <param name="keys">The issues the card shows.</param>
    internal void Hide(IEnumerable<string> keys)
    {
        _above = new HashSet<string>(keys, StringComparer.Ordinal);
        Fit();
    }

    /// <summary>Shows the group before its first answer: nothing, and no line.</summary>
    internal void Clear() => Show([], total: 0, empty: string.Empty);

    private void Fit()
    {
        Patch.To(ShownRows, [.. Rows.Where(r => !_above.Contains(r.Key))]);
        OnChanged(nameof(IsAllAbove));
        OnChanged(nameof(HasAbove));
        OnChanged(nameof(AboveText));
    }
}
