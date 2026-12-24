namespace Aw.Sindri.Core.Linear;

/// <summary>Immutable snapshot of persisted Linear triage decisions, client-id receipts, and on-call intake baseline/deduplication state (#5249).</summary>
/// <param name="OnCallBaselineAt">When on-call intake first baselined the existing backlog; null before first baseline.</param>
/// <param name="Decisions">Active local triage records keyed by Linear issue key.</param>
/// <param name="Receipts">Idempotency receipts keyed by <c language="text">LinearClientId</c>.</param>
/// <param name="SeenDeliveries">Polled Linear delivery keys already processed by on-call intake.</param>
public sealed record LinearTriageStateSnapshot(
    DateTimeOffset? OnCallBaselineAt,
    IReadOnlyDictionary<string, LinearTriageRecord> Decisions,
    IReadOnlyDictionary<string, LinearTriageReceipt> Receipts,
    IReadOnlySet<string> SeenDeliveries)
{
    /// <summary>Gets an empty triage state snapshot.</summary>
    public static LinearTriageStateSnapshot Empty { get; } = new(
        OnCallBaselineAt: null,
        new Dictionary<string, LinearTriageRecord>(StringComparer.OrdinalIgnoreCase),
        new Dictionary<string, LinearTriageReceipt>(StringComparer.Ordinal),
        new HashSet<string>(StringComparer.Ordinal));
}
