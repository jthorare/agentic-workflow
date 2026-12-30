using Aw.Sindri.Core.Workshop.Otel;
using Aw.Sindri.Core.Workshop.Proxy;

namespace Aw.Sindri.Core.Workshop;

/// <summary>Live observability snapshot of a workshop run: proxy front-door URL, OTLP endpoint, scrubbed traffic, and X-Ray correlator.</summary>
/// <param name="FrontDoorUrl">The loopback front-door proxy URL when active, or null. Never contains the proxy auth token.</param>
/// <param name="OtelEndpoint">The loopback OTLP endpoint URL when active, or null. Never contains the bearer token.</param>
/// <param name="Traffic">Scrubbed HTTP traffic entries observed by the proxy, oldest first.</param>
/// <param name="Correlator">The OTLP X-Ray span correlator, or null when OTLP capture is inactive.</param>
public sealed record WorkshopRunTelemetry(
    string? FrontDoorUrl,
    string? OtelEndpoint,
    IReadOnlyList<WorkshopTrafficEntry> Traffic,
    IWorkshopXRayCorrelator? Correlator);
