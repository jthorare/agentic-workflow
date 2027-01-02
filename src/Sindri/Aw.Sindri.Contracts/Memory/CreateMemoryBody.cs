namespace Aw.Sindri.Contracts.Memory;

/// <summary>POST /sindri/memories's body.</summary>
/// <param name="Name">The new store's name.</param>
/// <param name="Description">What it is for, or null.</param>
public sealed record CreateMemoryBody(string Name, string? Description);
