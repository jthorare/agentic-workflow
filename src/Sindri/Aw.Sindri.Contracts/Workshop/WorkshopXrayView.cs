namespace Aw.Sindri.Contracts.Workshop;

/// <summary>Correlated X-Ray snapshot for one workshop run from GET /sindri/workshop/runs/{run}/xray.</summary>
/// <param name="RunId">The workshop run's id.</param>
/// <param name="FrontDoorUrl">The loopback reverse-proxy front-door URL when active, or null.</param>
/// <param name="OtelEndpoint">The loopback OTLP endpoint URL when active, or null.</param>
/// <param name="SpanCount">Buffered OTLP spans, or the number of FrontDoor HTTP requests when the receiver is empty.</param>
/// <param name="Entries">Correlated HTTP/trace entries, newest first.</param>
public sealed record WorkshopXrayView(
    string RunId,
    string? FrontDoorUrl,
    string? OtelEndpoint,
    int SpanCount,
    IReadOnlyList<WorkshopXrayEntryView> Entries);
