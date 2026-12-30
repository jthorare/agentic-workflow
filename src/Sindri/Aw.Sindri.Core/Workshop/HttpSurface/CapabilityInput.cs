namespace Aw.Sindri.Core.Workshop.HttpSurface;

/// <summary>Inputs for evaluating supported capabilities and explicit gaps of a Workshop surface.</summary>
/// <param name="Kind">Surface archetype kind.</param>
/// <param name="HasHttpRoutes">Whether the app exposes HTTP endpoints.</param>
/// <param name="HasBrowserUi">Whether the app serves an interactive browser UI.</param>
/// <param name="HasOtel">Whether local OTLP trace export is configured.</param>
public sealed record CapabilityInput(
    HttpSurfaceKind Kind,
    bool HasHttpRoutes = false,
    bool HasBrowserUi = false,
    bool HasOtel = false);
