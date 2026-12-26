namespace Aw.Sindri.Ui.ViewModels.Tour;

/// <summary>One step of the first-run tour (#6111).</summary>
internal sealed record TourStep(int Number, string Id, string Title, string Body, string Shortcut, string ShortcutNote);
