using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Start;

/// <summary>One repo or one agent in an open list.</summary>
/// <param name="Label">Its name.</param>
/// <param name="Reason">Why it can't be started, or null.</param>
/// <param name="IsOn">True for the picked one.</param>
/// <param name="Open">Picks it.</param>
internal sealed record StartChoice(string Label, string? Reason, bool IsOn, PhoneCommand Open)
{
    /// <summary>Gets what a screen reader says.</summary>
    // why: the picked one is told by a check mark, which is a drawing
    public string Spoken => (Reason is null ? Label : Label + ", " + Reason) + (IsOn ? ", selected" : string.Empty);
}
