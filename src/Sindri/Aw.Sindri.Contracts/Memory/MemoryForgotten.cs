namespace Aw.Sindri.Contracts.Memory;

/// <summary>DELETE /sindri/memories/{name}/facts.</summary>
/// <param name="Deleted">How many facts were deleted.</param>
public sealed record MemoryForgotten(int Deleted);
