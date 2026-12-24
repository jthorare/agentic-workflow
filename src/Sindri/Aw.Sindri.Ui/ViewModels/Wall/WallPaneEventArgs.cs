namespace Aw.Sindri.Ui.ViewModels.Wall;

/// <summary>Event payload naming one pane card inside <see cref="LiveWallViewModel"/>.</summary>
internal sealed class WallPaneEventArgs(WallPaneCardViewModel pane) : EventArgs
{
    /// <summary>The target pane card.</summary>
    internal WallPaneCardViewModel Pane { get; } = pane;
}
