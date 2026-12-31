namespace Aw.Sindri.Contracts.Context;

/// <summary>GET /sindri/context/map/review/history.</summary>
/// <param name="Entries">Entries, as served.</param>
/// <param name="Truncated">Truncated, as served.</param>
public sealed record ReviewHistoryView(
    IReadOnlyList<ReviewHistoryEntry> Entries,
    bool Truncated);
