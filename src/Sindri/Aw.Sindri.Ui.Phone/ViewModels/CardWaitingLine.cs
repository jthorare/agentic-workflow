namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A reply that waits for the card's agent.</summary>
/// <param name="Id">Its reply id.</param>
/// <param name="Note">Sindri's sentence about it.</param>
/// <param name="Text">Its start as Sindri tells it, else the first line of what was typed here, or null when neither is known.</param>
/// <param name="From">Who sent it, or null when this phone did.</param>
/// <param name="CanTakeBack">Whether Sindri can take it back: every reply that waits, because the answer to a take back holds its whole text.</param>
/// <param name="TakeBack">What takes it back.</param>
internal sealed record CardWaitingLine(string Id, string Note, string? Text, string? From, bool CanTakeBack, PhoneCommand TakeBack)
{
    /// <summary>Gets what a screen reader calls the button, so that two of them are told apart.</summary>
    public string Spoken => string.IsNullOrEmpty(Text) ? "Take back" : $"Take back: {Text}";
}
