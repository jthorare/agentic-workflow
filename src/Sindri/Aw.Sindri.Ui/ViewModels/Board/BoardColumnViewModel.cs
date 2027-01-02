using System.Collections.ObjectModel;
using System.Globalization;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One column of the board: its name, its Clawban 5-role color accent, collapse toggle, inline quick-add, and filtered cards.</summary>
internal sealed partial class BoardColumnViewModel : ObservableObject
{
    private static readonly string[] _done = ["Done", "Merged", "Shipped", "Closed"];
    private static readonly string[] _todo = ["To Do", "Todo"];
    private static readonly string[] _progress = ["In Progress", "Doing", "Active"];

    private readonly List<BoardCardViewModel> _all = [];

    /// <summary>A column.</summary>
    /// <param name="name">Its name, as served.</param>
    internal BoardColumnViewModel(string name)
    {
        Key = name;
        Name = BoardText.Clean(name) is { Length: > 0 } clean ? clean : Labels.BoardColumnUnnamed;
        Skill = new ColumnSkillViewModel(this);
    }

    /// <summary>The column's name as served: what a card's column is matched against.</summary>
    internal string Key { get; }

    /// <summary>The column's name, cleaned.</summary>
    public string Name { get; }

    /// <summary>The column's skill.</summary>
    public ColumnSkillViewModel Skill { get; }

    /// <summary>Accessible name and tooltip of the column's skill button, naming the column.</summary>
    public string SkillTip => $"Skill for {Name}";

    /// <summary>True for the To Do column (blue accent bar and dot).</summary>
    public bool IsTodo => _todo.Contains(Key, StringComparer.OrdinalIgnoreCase);

    /// <summary>True for the In Progress column (amber accent bar and dot).</summary>
    public bool IsInProgress => _progress.Contains(Key, StringComparer.OrdinalIgnoreCase);

    /// <summary>True for the In Review column (violet accent bar and dot).</summary>
    public bool IsReview => string.Equals(Key, "In Review", StringComparison.OrdinalIgnoreCase);

    /// <summary>True for the drafts column (dashed/strong hairline accent bar).</summary>
    public bool IsDrafts => string.Equals(Key, "Drafts", StringComparison.OrdinalIgnoreCase);

    /// <summary>True for a column of finished work (green accent bar and dot).</summary>
    public bool IsDone => IsDoneName(Key);

    /// <summary>True when a column name represents finished work.</summary>
    /// <param name="column">The column name.</param>
    /// <returns>True for Done / Merged / Shipped / Closed.</returns>
    internal static bool IsDoneName(string? column) => column is not null && _done.Contains(column, StringComparer.OrdinalIgnoreCase);

    /// <summary>True when this column is collapsed to a narrow strip.</summary>
    public bool IsCollapsed
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(IsExpanded));
            OnChanged(nameof(CollapseGlyph));
            OnChanged(nameof(CollapseTip));
        }
    }

    /// <summary>Inverse of <see cref="IsCollapsed"/> for view visibility.</summary>
    public bool IsExpanded => !IsCollapsed;

    /// <summary>The collapse/expand header toggle glyph.</summary>
    public string CollapseGlyph => IsCollapsed ? "↔" : "→|←";

    /// <summary>Accessible name and tooltip for the column collapse button, naming the column.</summary>
    public string CollapseTip => IsCollapsed ? $"{Labels.BoardExpandColumn}: {Name}" : $"{Labels.BoardCollapseColumn}: {Name}";

    /// <summary>Compact column badge shown inside the narrow collapsed strip (no trailing spaces or collisions).</summary>
    public string ShortLabel => Abbreviate(Name);

    private static string Abbreviate(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length switch
        {
            0 => string.Empty,
            1 => name.Length <= 4 ? name : name[..3],
            _ when name.Replace(" ", string.Empty, StringComparison.Ordinal).Length <= 4 => name.Replace(" ", string.Empty, StringComparison.Ordinal),
            _ => string.Concat(words[0][..Math.Min(2, words[0].Length)], words[1][..1]),
        };
    }

    /// <summary>True while the inline "+ Add card" box at the bottom of this column is open.</summary>
    public bool IsAddingCard
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(ShowsAddButton));
        }
    }

    /// <summary>True when the "+ Add card" button should show.</summary>
    public bool ShowsAddButton => !IsAddingCard;

    /// <summary>The draft title typed into the inline "+ Add card" box.</summary>
    public string NewCardTitle { get; set => Set(ref field, value); } = string.Empty;

    /// <summary>The cards shown, PR-only cards after the stored ones.</summary>
    public ObservableCollection<BoardCardViewModel> Cards { get; } = [];

    /// <summary>The board's finished cards, on the one column that lists them; null elsewhere.</summary>
    public BoardFinishedViewModel? Finished
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(HasFinished));
        }
    }

    /// <summary>True when this column lists finished cards.</summary>
    public bool HasFinished => Finished is not null;

    /// <summary>Active workflow binding badges attached to this column (issue 5524).</summary>
    public ObservableCollection<BoardColumnBindingBadge> WorkflowBadges { get; } = [];

    /// <summary>True when at least one active workflow binding is attached to this column.</summary>
    public bool HasWorkflowBadges => WorkflowBadges.Count > 0;

    /// <summary>How many cards the column shows, as text.</summary>
    public string CountText { get; private set => Set(ref field, value); } = "0";

    /// <summary>True when the column shows no card.</summary>
    public bool IsEmpty { get; private set => Set(ref field, value); } = true;

    /// <summary>The column's accessible name: "In Review, 3 cards".</summary>
    public string AccessibleName { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The line of a column with no card.</summary>
    public string EmptyText { get; private set => Set(ref field, value); } = Labels.BoardColumnEmpty;

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>The "+ Add card" button text.</summary>
    public string AddCardText => Labels.BoardAddCard;

    /// <summary>Placeholder for the inline quick-add input.</summary>
    public string AddCardPrompt => Labels.BoardAddCardPrompt;

    /// <summary>The button under the input that also starts the card's agent.</summary>
    public string AddAndStartText => Labels.BoardAddAndStart;
#pragma warning restore CA1822, MA0041

    /// <summary>Every card of the column, whatever the filter.</summary>
    internal IReadOnlyList<BoardCardViewModel> All => _all;

    /// <summary>Toggles the collapsed state of this column.</summary>
    internal void ToggleCollapsed() => IsCollapsed = !IsCollapsed;

    /// <summary>Opens the inline quick-add input.</summary>
    internal void BeginAddCard()
    {
        IsCollapsed = false;
        AddProblem = string.Empty;
        IsAddingCard = true;
    }

    /// <summary>The card an add stored while the box kept its message; the next press goes on with it.</summary>
    internal (string Board, string Title, BoardCardRowView Card, bool Existing)? Unfinished { get; set; }

    /// <summary>What the last add could not do; a board read leaves it, the next press clears it.</summary>
    public string AddProblem
    {
        get;
        set => Set(ref field, value);
    } = string.Empty;

    /// <summary>Cancels inline quick-add and clears draft text.</summary>
    internal void CancelAddCard()
    {
        Unfinished = null;
        AddProblem = string.Empty;
        NewCardTitle = string.Empty;
        IsAddingCard = false;
        PickAgent(agent: null);
    }

    /// <summary>Updates the column header's active workflow binding badges (issue 5524).</summary>
    /// <param name="bindings">Every binding on the board; only active (not paused, not disabled) bindings matching this column are shown.</param>
    internal void SetWorkflowBadges(IEnumerable<BoardBindingRowView> bindings)
    {
        var badges = bindings
            .Where(b => !b.Disabled && !b.Paused && string.Equals(b.Column, Key, StringComparison.OrdinalIgnoreCase))
            .Select(static b =>
            {
                var slug = BoardText.Clean(b.Workflow);
                var label = string.Equals(b.Event, "exit", StringComparison.OrdinalIgnoreCase)
                    ? $"⚡ {slug} (exit)"
                    : $"⚡ {slug}";
                var trigger = string.Equals(b.Event, "exit", StringComparison.OrdinalIgnoreCase)
                    ? Labels.BoardTriggerExit
                    : string.Equals(b.Event, "enter", StringComparison.OrdinalIgnoreCase)
                        ? Labels.BoardTriggerEnter
                        : b.Event;
                var tip = b.OutcomeDestination is { Length: > 0 } dest
                    ? $"{trigger} → {slug} (moves to {BoardText.Clean(dest)} on success)"
                    : $"{trigger} → {slug}";
                return new BoardColumnBindingBadge(label, tip);
            })
            .ToList();
        Patch.To(WorkflowBadges, badges);
        OnChanged(nameof(HasWorkflowBadges));
    }

    /// <summary>Replaces the column's cards and shows the ones the filters let through.</summary>
    /// <param name="cards">The column's cards.</param>
    /// <param name="leftBehindOnly">True while the radar filter is on.</param>
    /// <param name="searchQuery">Optional live filter text.</param>
    internal void Show(IEnumerable<BoardCardViewModel> cards, bool leftBehindOnly, string? searchQuery = null)
    {
        _all.Clear();
        _all.AddRange(cards);
        Filter(leftBehindOnly, searchQuery);
    }

    /// <summary>Shows the cards the radar and text filters let through; a card that was shown and still is keeps its controls.</summary>
    /// <param name="leftBehindOnly">True while the radar filter is on: only the PRs left behind show.</param>
    /// <param name="searchQuery">Optional live filter text.</param>
    internal void Filter(bool leftBehindOnly, string? searchQuery = null)
    {
        Patch.To(Cards, [.. _all.Where(c => (!leftBehindOnly || c.IsLeftBehind) && c.MatchesFilter(searchQuery))]);
        IsEmpty = Cards.Count == 0;
        var filtered = !string.IsNullOrWhiteSpace(searchQuery) && Cards.Count < _all.Count;
        CountText = filtered
            ? Labels.BoardColumnFilteredCount(Cards.Count, _all.Count)
            : Cards.Count.ToString(CultureInfo.InvariantCulture);
        AccessibleName = filtered
            ? Labels.BoardColumnFilteredName(Name, Cards.Count, _all.Count)
            : Labels.BoardColumnName(Name, Cards.Count);
        EmptyText = filtered && IsEmpty ? Labels.BoardColumnNoMatch : Labels.BoardColumnEmpty;
    }
}
