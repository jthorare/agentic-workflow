using System.Globalization;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A reply that waits for the card's agent.</summary>
/// <param name="Id">Its reply id.</param>
/// <param name="Note">Sindri's sentence about it.</param>
/// <param name="Text">Its start as Sindri tells it, else the first line of what was typed here, or null when neither is known.</param>
/// <param name="From">Who sent it, or null when this phone did.</param>
/// <param name="CanTakeBack">Whether this phone offers to take it back: only a reply of the owner or the phone (docs/teams/linux/seams.md).</param>
/// <param name="TakeBack">What takes it back.</param>
/// <param name="Since">Since when it waits, or null when Sindri didn't tell.</param>
internal sealed record CardWaitingLine(string Id, string Note, string? Text, string? From, bool CanTakeBack, PhoneCommand TakeBack, string? Since)
{
    /// <summary>Gets what a screen reader calls the button, so that two of them are told apart.</summary>
    public string Spoken => string.IsNullOrEmpty(Text) ? "Take back" + Which(", message ") : $"Take back: {Text}" + Which(", ");

    /// <summary>Gets which of several waiting replies it is, counted from one; zero for the only one of its text.</summary>
    public int Number { get; init; }

    /// <summary>Gets what a tap on its button is doing, and what came of it.</summary>
    public CardTap Tap { get; init; } = new();

    private string Which(string before) => Number > 0 ? before + Number.ToString(CultureInfo.InvariantCulture) : string.Empty;
}
