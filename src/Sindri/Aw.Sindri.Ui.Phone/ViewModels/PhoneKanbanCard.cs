using System.ComponentModel;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A card where it stands in the columns view. It is not the card itself: a tap opens that one beside its list.</summary>
internal sealed class PhoneKanbanCard : ObservableObject
{
    /// <summary>A card of a column.</summary>
    /// <param name="card">The card.</param>
    /// <param name="open">Shows it with everything a person can do with it.</param>
    internal PhoneKanbanCard(PhoneBoardCard card, Action<PhoneBoardCard> open)
    {
        (Card, Open) = (card, new PhoneCommand(() => open(card)));
        // why: both live as long as the board's tab, so nothing has to let go
        card.PropertyChanged += OnCard;
    }

    public PhoneBoardCard Card { get; }

    public PhoneCommand Open { get; }

    /// <summary>Gets a value indicating whether it is the one that was opened last.</summary>
    public bool IsOn
    {
        get;
        internal set
        {
            Set(ref field, value);
            OnChanged(nameof(Spoken));
        }
    }

    /// <summary>Gets what VoiceOver reads: everything the card shows, in its order.</summary>
    public string Spoken => string.Join(", ",
        new[] { Card.Title, Card.Face.Status ?? string.Empty, Card.Face.RailSpoken, ((IListed)Card).Summary, IsOn ? "selected" : string.Empty }
        .Where(static t => t.Length > 0));

    private void OnCard(object? sender, PropertyChangedEventArgs e) => OnChanged(nameof(Spoken));
}
