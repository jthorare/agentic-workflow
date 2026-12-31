namespace Aw.Sindri.Contracts.Memory;

/// <summary>GET /sindri/memories.</summary>
/// <param name="Memories">The stores.</param>
public sealed record MemoryList(IReadOnlyList<MemoryView> Memories);
