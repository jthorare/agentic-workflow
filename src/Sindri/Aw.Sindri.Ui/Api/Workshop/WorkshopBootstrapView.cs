namespace Aw.Sindri.Ui.Api.Workshop;

/// <summary>Owner-only loopback proxy cookie bootstrap handoff from GET /sindri/workshop/runs/{run}/bootstrap.</summary>
/// <param name="RunId">The workshop run's id.</param>
/// <param name="FrontDoorUrl">The loopback reverse-proxy front-door URL when active, or null.</param>
/// <param name="BootstrapUrl">The loopback proxy cookie bootstrap URL when active, or null.</param>
internal sealed record WorkshopBootstrapView(
    string RunId,
    string? FrontDoorUrl,
    string? BootstrapUrl);
