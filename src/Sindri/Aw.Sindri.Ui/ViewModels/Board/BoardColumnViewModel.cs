using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One column of the board: its name, its accent (by what the column is for) and the cards it shows under the radar filter.</summary>
internal sealed class BoardColumnViewModel : ObservableObject
{
    private static readonly string[] _done = ["Done", "Merged", "Shipped", "Closed"];

    private readonly List<BoardCardViewModel> _all = [];

    /// <summary>A column.</summary>
    /// <param name="name">Its name, as served.</param>
    internal BoardColumnViewModel(string name)
    {
        Key = name;
        Name = BoardText.Clean(name) is { Length: > 0 } clean ? clean : Labels.BoardColumnUnnamed;
    }

    /// <summary>The column's name as served: what a card's column is matched against.</summary>
    internal string Key { get; }

    /// <summary>The column's name, cleaned.</summary>
    public string Name { get; }

    /// <summary>True for the column open PRs wait for review in (the blue accent bar).</summary>
    public bool IsReview => string.Equals(Key, "In Review", StringComparison.OrdinalIgnoreCase);

    /// <summary>True for the drafts column (the dashed grey accent bar).</summary>
    public bool IsDrafts => string.Equals(Key, "Drafts", StringComparison.OrdinalIgnoreCase);

    /// <summary>True for a column of finished work (the green accent bar).</summary>
    public bool IsDone => _done.Contains(Key, StringComparer.OrdinalIgnoreCase);

    /// <summary>The cards shown, PR-only cards after the stored ones.</summary>
    public ObservableCollection<BoardCardViewModel> Cards { get; } = [];

    /// <summary>How many cards the column shows, as text.</summary>
    public string CountText { get; private set => Set(ref field, value); } = "0";

    /// <summary>True when the column shows no card.</summary>
    public bool IsEmpty { get; private set => Set(ref field, value); } = true;

    /// <summary>The column's accessible name: "In Review, 3 cards".</summary>
    public string AccessibleName { get; private set => Set(ref field, value); } = string.Empty;

#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    /// <summary>The line of a column with no card.</summary>
    public string EmptyText => Labels.BoardColumnEmpty;
#pragma warning restore CA1822, MA0041

    /// <summary>Every card of the column, whatever the filter.</summary>
    internal IReadOnlyList<BoardCardViewModel> All => _all;

    /// <summary>Replaces the column's cards and shows the ones the filter lets through.</summary>
    /// <param name="cards">The column's cards.</param>
    /// <param name="leftBehindOnly">True while the radar filter is on.</param>
    internal void Show(IEnumerable<BoardCardViewModel> cards, bool leftBehindOnly)
    {
        _all.Clear();
        _all.AddRange(cards);
        Filter(leftBehindOnly);
    }

    /// <summary>Shows the cards the filter lets through; a card that was shown and still is keeps its controls.</summary>
    /// <param name="leftBehindOnly">True while the radar filter is on: only the PRs left behind show.</param>
    internal void Filter(bool leftBehindOnly)
    {
        Patch.To(Cards, [.. _all.Where(c => !leftBehindOnly || c.IsLeftBehind)]);
        IsEmpty = Cards.Count == 0;
        CountText = Cards.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        AccessibleName = Labels.BoardColumnName(Name, Cards.Count);
    }
}
