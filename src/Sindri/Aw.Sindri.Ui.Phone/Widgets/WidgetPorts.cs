namespace Aw.Sindri.Ui.Phone.Widgets;

/// <summary>What the head hands the widgets' side of the app.</summary>
/// <param name="Storage">The file the widgets read.</param>
/// <param name="Reload">Asks iOS to draw the widgets again. Any thread.</param>
internal sealed record WidgetPorts(IWidgetSnapshotStorage Storage, Action Reload);
