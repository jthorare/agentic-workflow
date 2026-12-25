using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>
/// Shared Avalonia drop-down filter state: preserves selection across <see cref="Patch"/> updates by caching one <see cref="FilterChoice"/> per value,
/// ignores the null selection Avalonia emits while choices change under a ComboBox, and supports silent <see cref="Reset"/> so clearing multiple filters fires once.
/// </summary>
internal abstract class ChoiceFilter : ObservableObject
{
    private readonly Dictionary<string, FilterChoice> _byValue;
    private bool _quiet;

    /// <summary>Initializes a new instance of the <see cref="ChoiceFilter"/> class.</summary>
    /// <param name="any">The words of the choice that leaves the filter off.</param>
    /// <param name="comparer">How values compare in the choice cache.</param>
    protected ChoiceFilter(string any, StringComparer comparer)
    {
        ArgumentNullException.ThrowIfNull(comparer);
        _byValue = new(comparer);
        Selected = Off = new FilterChoice(Value: null, any);
        Choices = [Off];
    }

    /// <summary>The choices; the first leaves the filter off.</summary>
    public ObservableCollection<FilterChoice> Choices { get; }

    /// <summary>The choice picked.</summary>
    public FilterChoice Selected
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
            OnSelectedChanged();
            if (!_quiet)
            {
                Picked?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>The picked choice's value; null while the filter is off.</summary>
    public string? Value => Selected.Value;

    /// <summary>The choice that leaves the filter off.</summary>
    protected FilterChoice Off { get; }

    /// <summary>Every cached value choice.</summary>
    protected IReadOnlyCollection<FilterChoice> KnownChoices => _byValue.Values;

    /// <summary>Raised when the pick changed outside <see cref="Reset"/>.</summary>
    internal event EventHandler? Picked;

    /// <summary>Turns the filter off without raising <see cref="Picked"/>, so clearing several filters updates once.</summary>
    internal void Reset() => SelectQuiet(Off);

    /// <summary>Selects <paramref name="choice"/> without raising <see cref="Picked"/>.</summary>
    /// <param name="choice">The choice to select.</param>
    protected void SelectQuiet(FilterChoice choice)
    {
        _quiet = true;
        Selected = choice;
        _quiet = false;
    }

    /// <summary>Called when <see cref="Selected"/> changed, before <see cref="Picked"/> fires.</summary>
    protected virtual void OnSelectedChanged()
    {
    }

    /// <summary>Returns the cached choice for <paramref name="value"/>, creating it once so the drop-down keeps its selection by reference.</summary>
    /// <param name="value">The choice value.</param>
    /// <param name="textOf">Produces the display text when <paramref name="value"/> is new.</param>
    /// <returns>The cached choice.</returns>
    protected FilterChoice GetOrAddChoice(string value, Func<string, string> textOf)
    {
        if (!_byValue.TryGetValue(value, out var choice))
        {
            _byValue[value] = choice = new FilterChoice(value, textOf(value));
        }

        return choice;
    }

    /// <summary>Adds <paramref name="value"/> to the cache when it is not already known.</summary>
    /// <param name="value">The choice value.</param>
    /// <param name="text">The display text.</param>
    /// <returns>True when the choice was already known.</returns>
    protected bool TryAddChoice(string value, string text)
    {
        if (_byValue.ContainsKey(value))
        {
            return true;
        }

        _byValue[value] = new FilterChoice(value, text);
        return false;
    }

    /// <summary>Looks up a cached choice by value.</summary>
    /// <param name="value">The value.</param>
    /// <param name="choice">The cached choice when found.</param>
    /// <returns>True when found.</returns>
    protected bool TryGetChoice(string value, [NotNullWhen(true)] out FilterChoice? choice) => _byValue.TryGetValue(value, out choice);
}
