namespace Aw.Sindri.Contracts.Memory;

/// <summary>POST /sindri/memories: the new store.</summary>
/// <param name="Store">The store.</param>
public sealed record MemoryCreated(MemoryView Store);
