using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Features.GetWorkshopXray;

/// <summary>
/// Correlated X-Ray trace view for a workshop run.
/// Ported from Clawban, blood/workshop/xray.blood and blood/screens/workshop/screen.blood at 5abd7ff898fedcd195e856a6b92bd5ffcd26a1a0. See NOTICE.md.
/// </summary>
/// <param name="RunId">The workshop run's id.</param>
/// <param name="FrontDoorUrl">The loopback reverse-proxy front-door URL when active, or null. Never contains the proxy auth token.</param>
/// <param name="OtelEndpoint">The loopback OTLP endpoint URL when active, or null. Never contains the bearer token.</param>
/// <param name="SpanCount">Buffered OTLP spans, or the number of FrontDoor HTTP requests when the receiver is empty.</param>
/// <param name="Entries">Correlated HTTP/trace entries, newest first.</param>
internal sealed record GetWorkshopXrayResponse(
    WorkshopRunId RunId,
    string? FrontDoorUrl,
    string? OtelEndpoint,
    int SpanCount,
    IReadOnlyList<WorkshopXrayEntry> Entries);
