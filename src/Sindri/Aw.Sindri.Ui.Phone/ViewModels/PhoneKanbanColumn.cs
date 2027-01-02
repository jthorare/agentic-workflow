using System.Collections.ObjectModel;
using System.Globalization;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One column of the columns view.</summary>
/// <param name="name">Its name on the board.</param>
internal sealed class PhoneKanbanColumn(string name) : ObservableObject
{
    private readonly ObservableCollection<PhoneKanbanCard> _cards = [];

    public string Name { get; } = name;

    /// <summary>Gets how many cards it shows.</summary>
    public string Count { get; private set => Set(ref field, value); } = "0";

    public string Spoken => $"{Name}, {Count} {(string.Equals(Count, "1", StringComparison.Ordinal) ? "card" : "cards")}";

    /// <summary>Gets what runs when a card enters or leaves it.</summary>
    public IReadOnlyList<string> Rules { get; private set => Set(ref field, value); } = [];

    public IReadOnlyList<PhoneKanbanCard> Cards => _cards;

    /// <summary>Gets what stands where its cards would, or null.</summary>
    public string? Empty { get; private set => Set(ref field, value); }

    internal void Show(IReadOnlyList<PhoneKanbanCard> cards, string empty)
    {
        _cards.Follow(cards, static c => c.Card.Id);
        Count = cards.Count.ToString(CultureInfo.InvariantCulture);
        Empty = cards.Count == 0 ? empty : null;
        OnChanged(nameof(Spoken));
    }

    internal void ShowRules(IReadOnlyList<string> rules)
    {
        if (!rules.SequenceEqual(Rules, StringComparer.Ordinal))
        {
            Rules = rules;
        }
    }
}
