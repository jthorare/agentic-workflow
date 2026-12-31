namespace Aw.Sindri.Contracts.Memory.Http;

/// <summary>The memory that was made.</summary>
/// <param name="Store">The view.</param>
public sealed record CreateMemoryResponse(MemoryView Store);
