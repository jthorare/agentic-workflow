namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A reply that waits for the card's agent.</summary>
/// <param name="Id">Its reply id.</param>
/// <param name="Note">Sindri's sentence about it.</param>
/// <param name="Text">The first line of what was typed, or null when this phone no longer knows it.</param>
internal sealed record CardWaitingLine(string Id, string Note, string? Text);
