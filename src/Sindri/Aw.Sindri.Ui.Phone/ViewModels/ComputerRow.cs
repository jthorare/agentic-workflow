namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One saved computer in the list.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Address">Where it is: the login name and the host.</param>
/// <param name="Status">How its link stands.</param>
/// <param name="Tone">The dot's colour.</param>
/// <param name="Open">What a tap does: connect, or edit while the list is being edited.</param>
internal sealed record ComputerRow(string Name, string Address, string Status, PhoneTone Tone, PhoneCommand Open)
{
    /// <summary>Gets how many questions on it wait for an answer, or null when there are none or none were read.</summary>
    public string? Waiting { get; init; }

    /// <summary>Gets a value indicating whether the phone is connected to it.</summary>
    public bool IsConnected => Tone == PhoneTone.Ok;

    /// <summary>Gets the status with the count after it.</summary>
    public string Standing => Waiting is null ? Status : $"{Status}, {Waiting} waiting on you";

    /// <summary>Gets what a screen reader says.</summary>
    public string Spoken => $"{Name}, {Address}, {Standing}";
}
