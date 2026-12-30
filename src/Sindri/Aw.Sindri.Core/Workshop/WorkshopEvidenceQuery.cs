namespace Aw.Sindri.Core.Workshop;

/// <summary>Filter inputs for reading scrubbed evidence via 'workshop_evidence'.</summary>
/// <param name="BoardKey">Optional board override.</param>
/// <param name="EvidenceKey">Optional specific evidence key.</param>
/// <param name="TraceKey">Optional W3C trace filter.</param>
/// <param name="Limit">Optional result limit (1..50, default 20).</param>
public sealed record WorkshopEvidenceQuery(
    string? BoardKey = null,
    string? EvidenceKey = null,
    string? TraceKey = null,
    int? Limit = null);
