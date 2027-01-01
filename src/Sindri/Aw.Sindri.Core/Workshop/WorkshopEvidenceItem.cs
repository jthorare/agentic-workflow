namespace Aw.Sindri.Core.Workshop;

/// <summary>One scrubbed Workshop evidence record (HTTP flow, OTel span, L2 trace, or spatial pin).</summary>
/// <param name="EvidenceKey">Unique evidence key.</param>
/// <param name="BoardKey">Owning board key.</param>
/// <param name="RepoKey">Owning repo key.</param>
/// <param name="Kind">Evidence kind (http, otel, trace, pin).</param>
/// <param name="TraceKey">Optional W3C trace identifier.</param>
/// <param name="Route">Normalized route path.</param>
/// <param name="Summary">Scrubbed summary text.</param>
public sealed record WorkshopEvidenceItem(
    string EvidenceKey,
    string BoardKey,
    string RepoKey,
    string Kind,
    string TraceKey,
    string Route,
    string Summary);
