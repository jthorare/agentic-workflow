using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Start;

/// <summary>One row of the form's card: what it asks, the answer, and the list that a tap opens under it.</summary>
/// <param name="Name">What it asks.</param>
/// <param name="Value">The answer.</param>
/// <param name="IsOpen">Whether the list shows.</param>
/// <param name="Toggle">Opens or closes the list.</param>
/// <param name="Choices">The list.</param>
internal sealed record StartRow(string Name, string Value, bool IsOpen, PhoneCommand Toggle, IReadOnlyList<StartChoice> Choices)
{
    /// <summary>Gets what a screen reader says.</summary>
    // why: not as a hint, which comes late and can be turned off
    public string Spoken => Value.Length == 0 ? Name : Name + ", " + Value;
}
