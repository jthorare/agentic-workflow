namespace Aw.Sindri.Ui.ViewModels.Tour;

/// <summary>One step of the first-run tour (#6111): its 1-based number, stable id, heading, short copy and optional keyboard shortcut.</summary>
/// <param name="Number">The 1-based step number (1 to 5).</param>
/// <param name="Id">The stable step id.</param>
/// <param name="Title">The short heading.</param>
/// <param name="Body">The one- or two-sentence explanation.</param>
/// <param name="Shortcut">The keyboard shortcut shown in a keycap, or empty.</param>
/// <param name="ShortcutNote">What the shortcut opens, or empty.</param>
internal sealed record TourStep(int Number, string Id, string Title, string Body, string Shortcut, string ShortcutNote);
