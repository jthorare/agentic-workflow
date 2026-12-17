using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>
/// One fixed group of the since-you-looked card: a heading and its rows, newest first. The card shows the first five; Show all expands the group.
/// A re-read keeps the group and its row containers (<see cref="Update"/>), so a tabbed-to button or row keeps keyboard focus (UI spec §3.3).
/// </summary>
/// <param name="heading">"Assigned to you", "Moved" or "Other".</param>
internal sealed class LinearSinceGroupViewModel(string heading) : ObservableObject
{
    /// <summary>How many rows a group shows before Show all.</summary>
    internal const int Cap = 5;

    /// <summary>The group's heading.</summary>
    public string Heading { get; } = heading;

    /// <summary>How many issues the group holds, as the heading's count.</summary>
    public string Count { get; private set => Set(ref field, value); } = "0";

    /// <summary>The rows, newest first.</summary>
    public IReadOnlyList<LinearSinceRowViewModel> Rows { get; private set; } = [];

    /// <summary>True once Show all expanded the group.</summary>
    public bool IsExpanded { get; private set; }

    /// <summary>The rows the card shows: the first five, or all of them once expanded. Patched in place, so kept rows keep their containers.</summary>
    public ObservableCollection<LinearSinceRowViewModel> ShownRows { get; } = [];

    /// <summary>True when the group holds more rows than the card shows at first.</summary>
    public bool HasMore => Rows.Count > Cap;

    /// <summary>"Show all", or "Show fewer" once expanded.</summary>
    public string ToggleText => IsExpanded ? Labels.LinearShowFewer : Labels.LinearShowAll;

    /// <summary>"of 361": how many issues the whole card holds, beside the group's own count; empty when the group is the whole card.</summary>
    public string Of { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The count for a screen reader: "320 of 361 items".</summary>
    public string CountName { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>"Mark all seen covers all 361": what the card's one action takes, shown on the header while it stays at the top of a long group.</summary>
    public string Covers { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Takes the rows of a new read, keeping the group's open state.</summary>
    /// <param name="rows">The group's rows, newest change first.</param>
    /// <param name="total">How many issues the whole card holds: what Mark all seen covers.</param>
    internal void Update(IReadOnlyList<LinearSinceRowViewModel> rows, int total)
    {
        Rows = rows;
        Count = rows.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Of = Labels.LinearSinceOf(rows.Count, total);
        CountName = Labels.LinearSinceCountName(rows.Count, total);
        Covers = Labels.LinearMarkAllSeenCovers(total);
        OnChanged(nameof(Rows));
        OnChanged(nameof(HasMore));
        Fit();
    }

    /// <summary>Expands the group, or folds it back to five rows.</summary>
    internal void Toggle()
    {
        IsExpanded = !IsExpanded;
        OnChanged(nameof(IsExpanded));
        Fit();
    }

    /// <summary>
    /// Gives every shown row the group's one answer on which optional columns show (#5228): a column no shown row fills gives its room back.
    /// Called when the shown rows change and when the issue list brings their chips; it reads the rows' own values, nothing is measured.
    /// </summary>
    internal void FitColumns()
    {
        var columns = LinearSinceColumns.Of(ShownRows);
        foreach (var row in ShownRows)
        {
            row.Columns = columns;
        }
    }

    private void Fit()
    {
        Patch.To(ShownRows, IsExpanded ? Rows : [.. Rows.Take(Cap)]);
        FitColumns();
        OnChanged(nameof(ToggleText));
    }
}
