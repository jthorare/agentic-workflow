using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Features.GetWorkshopBootstrap;

/// <summary>Owner-only loopback proxy cookie bootstrap handoff for an active workshop run.</summary>
/// <param name="RunId">The workshop run's id.</param>
/// <param name="FrontDoorUrl">The loopback reverse-proxy front-door URL when active, or null.</param>
/// <param name="BootstrapUrl">The loopback proxy cookie bootstrap URL when active, or null. Owner-only; never cache or log.</param>
internal sealed record GetWorkshopBootstrapResponse(
    WorkshopRunId RunId,
    string? FrontDoorUrl,
    string? BootstrapUrl);
