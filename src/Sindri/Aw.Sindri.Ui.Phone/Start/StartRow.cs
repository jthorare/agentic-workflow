using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Start;

/// <summary>
/// One row of the form's card: what it asks, the answer, and the list that a tap opens under it. It lasts as long as the form and only what shows changes, so
/// that a screen reader keeps its place.
/// </summary>
/// <param name="name">What it asks.</param>
/// <param name="toggle">Opens or closes the list.</param>
internal sealed class StartRow(string name, PhoneCommand toggle) : ObservableObject
{
    private readonly ObservableCollection<StartChoice> _choices = [];

    /// <summary>Gets what it asks.</summary>
    public string Name => name;

    /// <summary>Gets what opens or closes the list.</summary>
    public PhoneCommand Toggle => toggle;

    /// <summary>Gets the answer.</summary>
    public string Value
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(Spoken));
        }
    } = string.Empty;

    /// <summary>Gets a value indicating whether the list shows.</summary>
    public bool IsOpen
    {
        get;
        private set
        {
            if (field != value)
            {
                field = value;

                // why: the name first, so that VoiceOver has it before the list comes
                OnChanged(nameof(Spoken));
                OnChanged(nameof(IsOpen));
            }
        }
    }

    /// <summary>Gets the list.</summary>
    public IReadOnlyList<StartChoice> Choices => _choices;

    /// <summary>Gets what a screen reader says.</summary>
    // why: not as a hint, which comes late and can be turned off. The open list is told by a turned arrow, which is a drawing
    public string Spoken => (Value.Length == 0 ? Name : Name + ", " + Value) + (IsOpen ? ", expanded" : ", collapsed");

    /// <summary>Shows an answer and a list.</summary>
    /// <param name="value">The answer.</param>
    /// <param name="isOpen">Whether the list shows.</param>
    /// <param name="choices">The list.</param>
    internal void Show(string value, bool isOpen, IReadOnlyList<StartChoice> choices)
    {
        // why: changed in place, because a new list makes every button of the open one anew. Once each, for a name that is listed twice
        _choices.Follow([.. choices.Distinct()], static c => c.Key);
        (Value, IsOpen) = (value, isOpen);
    }
}
