using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Home;

/// <summary>One drop-down of Home's filters (issue 5250): it offers only values the open rows have, and the picked value stays a choice when its last row leaves, so a refresh never drops a filter by itself.</summary>
internal sealed class HomeRowFilter : ObservableObject
{
    private readonly Dictionary<string, HomeFilterChoice> _byValue = new(StringComparer.OrdinalIgnoreCase);
    private readonly HomeFilterChoice _off;
    private readonly string _noun;
    private readonly Func<HomeRowItem, string?> _valueOf;
    private readonly Func<string, HomeFilterChoice> _choiceOf;
    private readonly List<string> _order;
    private bool _quiet;

    /// <summary>Initializes a new instance of the <see cref="HomeRowFilter"/> class.</summary>
    /// <param name="any">The words of the choice that leaves the filter off.</param>
    /// <param name="noun">What it narrows by ("repo"), for its accessible name.</param>
    /// <param name="valueOf">A row's value, or null when it has none.</param>
    /// <param name="textOf">The words of a value.</param>
    /// <param name="order">Values that come first, in this order; the rest follow by their words.</param>
    internal HomeRowFilter(string any, string noun, Func<HomeRowItem, string?> valueOf, Func<string, string> textOf, IReadOnlyList<string>? order = null)
    {
        (_noun, _valueOf, _order) = (noun, valueOf, [.. order ?? []]);
        _choiceOf = value => new HomeFilterChoice(value, textOf(value));
        Selected = _off = new HomeFilterChoice(Value: null, any);
        Choices = [_off];
    }

    /// <summary>The choices; the first leaves the filter off.</summary>
    public ObservableCollection<HomeFilterChoice> Choices { get; }

    /// <summary>True while the filter could hide a row, or is on: a drop-down every row would pass is left out.</summary>
    public bool IsOffered
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>The choice picked.</summary>
    public HomeFilterChoice Selected
    {
        get;
        set
        {
            if (value is null || ReferenceEquals(field, value))
            {
                return;   // the drop-down clears its selection while the choices change under it
            }

            field = value;
            OnChanged(nameof(Selected));
            OnChanged(nameof(Name));
            if (!_quiet)
            {
                Picked?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>What a screen reader says: the shown choice, then what it filters by.</summary>
    public string Name => NameFor(Selected.Text);

    /// <summary>The picked value; null while the filter is off.</summary>
    internal string? Value => Selected.Value;

    /// <summary>Raised when the owner picked another choice.</summary>
    internal event EventHandler? Picked;

    /// <summary>Whether a row passes: always while the filter is off; a row with no value never passes one that is on.</summary>
    /// <param name="row">The row.</param>
    /// <returns>True when it passes.</returns>
    internal bool Passes(HomeRowItem row) => Value is null || string.Equals(_valueOf(row), Value, StringComparison.OrdinalIgnoreCase);

    /// <summary>Turns the filter off without raising <see cref="Picked"/>, so clearing three filters fills the list once.</summary>
    internal void Reset()
    {
        _quiet = true;
        Selected = _off;
        _quiet = false;
    }

    /// <summary>Picks the choice with this value; a value that is not offered picks nothing.</summary>
    /// <param name="value">The value.</param>
    internal void Pick(string value) => Selected = Choices.FirstOrDefault(c => string.Equals(c.Value, value, StringComparison.OrdinalIgnoreCase)) ?? Selected;

    /// <summary>Offers the values of these rows.</summary>
    /// <param name="rows">Every open row, whatever the tab and the filters.</param>
    internal void Offer(IReadOnlyList<HomeRowItem> rows)
    {
        var values = rows.Select(_valueOf).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var offered = values.Append(Value).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Select(Choice).OrderBy(c => Rank(c.Value)).ThenBy(c => c.Text, StringComparer.OrdinalIgnoreCase);
        Patch.To(Choices, [_off, .. offered]);
        IsOffered = Value is not null || values.Count > 1;
    }

    private int Rank(string? value) => value is not null && _order.IndexOf(value) is var at and >= 0 ? at : int.MaxValue;

    private string NameFor(string text) => Labels.FilterName(text, _noun);

    // One object per value for the filter's life: the drop-down keeps its selection by reference.
    private HomeFilterChoice Choice(string value)
    {
        if (!_byValue.TryGetValue(value, out var choice))
        {
            _byValue[value] = choice = _choiceOf(value);
        }

        return choice;
    }
}
