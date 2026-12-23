namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One saved computer in the list.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Line">Where it is and how it stands.</param>
/// <param name="Tone">The dot's colour.</param>
/// <param name="Open">What a tap does: connect, or edit while the list is being edited.</param>
internal sealed record ComputerRow(string Name, string Line, PhoneTone Tone, PhoneCommand Open)
{
    /// <summary>Gets what a screen reader says.</summary>
    public string Spoken => $"{Name}, {Line}";
}
