namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>One drop-down of the filter bar: its choices only grow (what the rows and the lookups offer), and a pick tells the view model to read again.</summary>
internal sealed class LinearFilterViewModel : ChoiceFilter
{
    private readonly Dictionary<string, int> _rank = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _served = new(StringComparer.Ordinal);   // the name as served: the choices sort by it, and draw it plain

    internal LinearFilterViewModel(string key)
        : this(key, Labels.LinearFilterLabel(key), Labels.LinearFilterAny(key))
    {
    }

    internal LinearFilterViewModel(string key, string label, string any)
        : base(any, StringComparer.Ordinal)
    {
        Key = key;
        Label = label;
    }

    /// <summary>team, project, cycle, state, assignee, priority or label.</summary>
    public string Key { get; }

    /// <summary>The drop-down's accessible name.</summary>
    public string Label { get; }

    /// <summary>Picks the choice with this value; an unknown value picks nothing.</summary>
    /// <param name="value">The value; null turns the filter off.</param>
    internal void Pick(string? value)
    {
        if (value is null)
        {
            Selected = Off;
        }
        else if (TryGetChoice(value, out var choice))
        {
            Selected = choice;
        }
    }

    /// <summary>Picks the choice with this value without raising <see cref="ChoiceFilter.Picked"/>.</summary>
    /// <param name="value">The value; null turns the filter off.</param>
    internal void PickQuiet(string? value)
    {
        if (value is null)
        {
            Reset();
        }
        else if (TryGetChoice(value, out var choice))
        {
            SelectQuiet(choice);
        }
    }

    /// <summary>Adds a choice unless one with the value exists; choices with a rank come first, in rank order, then the rest by name (A to Z).</summary>
    /// <param name="value">The value.</param>
    /// <param name="text">The words.</param>
    /// <param name="rank">Where the source puts it (a state's board position, a priority's order); null when it has none.</param>
    internal void Offer(string value, string text, int? rank = null)
    {
        _ = _served.TryAdd(value, text);
        var known = TryAddChoice(value, UntrustedText.Line(text));   // a name is Linear's text
        if (rank is { } r && !_rank.ContainsKey(value))
        {
            _rank[value] = r;
        }
        else if (known)
        {
            return;
        }

        Patch.To(Choices, [Off, .. KnownChoices.OrderBy(c => _rank.GetValueOrDefault(c.Value ?? string.Empty, int.MaxValue)).ThenBy(c => _served.GetValueOrDefault(c.Value ?? string.Empty, c.Text), StringComparer.OrdinalIgnoreCase)]);
    }

    /// <inheritdoc />
    protected override void OnSelectedChanged() => OnChanged(nameof(Value));
}
