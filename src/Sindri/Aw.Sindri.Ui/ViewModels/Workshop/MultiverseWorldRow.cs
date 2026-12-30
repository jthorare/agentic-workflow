namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>One scaled branch world pane displayed inside Multiverse compare view.</summary>
/// <param name="Id">World identifier.</param>
/// <param name="Branch">Git branch name.</param>
/// <param name="Label">Pane title.</param>
/// <param name="IsMaster">True when this world is the active Master Driver.</param>
/// <param name="PageZoom">Computed desktop-preserving zoom factor in [0.25, 1.0].</param>
/// <param name="MissingAnchor">Missing semantic anchor label when this world paused replay, or null.</param>
#pragma warning disable MA0182 // why: used by MultiverseViewModel (wired by the stage shell PR)
internal sealed record MultiverseWorldRow(
    string Id,
    string Branch,
    string Label,
    bool IsMaster,
    double PageZoom,
    string? MissingAnchor = null);
#pragma warning restore MA0182
