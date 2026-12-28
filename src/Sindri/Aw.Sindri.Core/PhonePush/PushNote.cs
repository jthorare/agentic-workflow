namespace Aw.Sindri.Core.PhonePush;

/// <summary>All a notification says. It has no place for a repo, a card, a computer's name or a question.</summary>
/// <param name="Waiting">How many questions wait.</param>
/// <param name="Tap">A random word the phone knows this computer by, 1 to 50 letters, digits or hyphens; a tap brings it back.</param>
public sealed record PushNote(int Waiting, string Tap);
