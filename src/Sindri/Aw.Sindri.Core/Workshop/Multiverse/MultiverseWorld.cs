namespace Aw.Sindri.Core.Workshop.Multiverse;

/// <summary>Immutable state snapshot of one branch world inside a <see cref="MultiverseSession"/>.</summary>
/// <param name="Id">Unique world identifier.</param>
/// <param name="Branch">Git branch name.</param>
/// <param name="Label">Human-readable pane label.</param>
/// <param name="Url">Origin URL for this branch world.</param>
/// <param name="PageZoom">Computed desktop-preserving zoom factor in [0.25, 1.0].</param>
/// <param name="Telemetry">Latest captured telemetry snapshot.</param>
/// <param name="MissingAnchor">Missing semantic anchor label when this world triggered a safe pause, or null.</param>
public sealed record MultiverseWorld(
    MultiverseWorldId Id,
    string Branch,
    string Label,
    Uri Url,
    double PageZoom,
    WorldTelemetrySnapshot Telemetry,
    string? MissingAnchor = null);
